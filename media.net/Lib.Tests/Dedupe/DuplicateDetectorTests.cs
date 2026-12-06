using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DrMedia.Lib.Video;
using DrMedia.Lib.Video.Audio;
using DrMedia.Lib.Video.Imaging;
using Xunit;
using DrMedia.Lib.Dedupe;

namespace DrMedia.Lib.Tests.Dedupe
{
    // Tests of the decision logic, with fake media services.
    public class DuplicateDetectorTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "drmedia-detector-" + Guid.NewGuid().ToString("N"));
        private readonly string _file1;
        private readonly string _file2;
        private readonly FakeProber _prober = new FakeProber();
        private readonly FakeExtractor _extractor = new FakeExtractor();
        private readonly FakeFingerprinter _fingerprinter = new FakeFingerprinter();
        private readonly FakeLevelMeter _levelMeter = new FakeLevelMeter();
        private readonly DedupeSettings _settings = new DedupeSettings();

        public DuplicateDetectorTests()
        {
            Directory.CreateDirectory(_directory);
            _file1 = Path.Combine(_directory, "movie1.mp4");
            _file2 = Path.Combine(_directory, "movie2.mp4");
            File.WriteAllText(_file1, "");
            File.WriteAllText(_file2, "");

            _prober.Files[_file1] = Media(_file1);
            _prober.Files[_file2] = Media(_file2);
            _fingerprinter.Items[_file1] = RandomItems(1, 80);
            _fingerprinter.Items[_file2] = RandomItems(1, 80);
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);

        private DedupeReport Compare() =>
            new DuplicateDetector(_settings, _prober, _extractor, _fingerprinter, _levelMeter).Compare(_file1, _file2);

        private static MediaInfo Media(string path, double duration = 600, long size = 1000000, string codec = "h264",
            int width = 1280, int height = 720, string frameRate = "30/1", long? bitRate = 2000000, bool audio = true)
        {
            Rational.TryParse(frameRate, out Rational rate);
            return new MediaInfo(path, size, duration,
                new VideoStreamInfo(0, codec, width, height, new Rational(1, 1), rate, bitRate, 0),
                audio ? new AudioStreamInfo(1, "aac", 44100, 2, duration) : null);
        }

        private static uint[] RandomItems(int seed, int count)
        {
            var random = new Random(seed);
            return Enumerable.Range(0, count).Select(_ => (uint)random.Next() ^ ((uint)random.Next() << 16)).ToArray();
        }

        [Fact]
        public void AllChecksPass_IsDuplicate()
        {
            DedupeReport report = Compare();

            Assert.True(report.IsDuplicate);
            Assert.Equal(CheckOutcome.Match, report[CheckNames.Frames]!.Outcome);
            Assert.Equal(100, report[CheckNames.Frames]!.Score);
            Assert.Equal(CheckOutcome.Match, report[CheckNames.Audio]!.Outcome);
            Assert.Equal(CheckOutcome.Disabled, report[CheckNames.Size]!.Outcome);
            Assert.Equal(CheckOutcome.Disabled, report[CheckNames.Bitrate]!.Outcome);
            Assert.Equal(CheckOutcome.Disabled, report[CheckNames.VideoCodec]!.Outcome);
        }

        [Fact]
        public void Report_HasOneLineForEachCheck()
        {
            string[] lines = Compare().ToString().Split('\n');

            Assert.Equal("Dedupe: \"movie1.mp4\" \"movie2.mp4\"", lines[0]);
            Assert.Equal("Size: <disabled>", lines[2]);
            Assert.StartsWith("Runtime: Match [0:10:00.000 / 0:10:00.000]", lines[3]);
            // The best frame of file 2 is the second frame of the window (1/30 s after its start, 59 s).
            Assert.StartsWith("Frames: Match(100) [start 100 at -0.97 s, end 100 at -0.97 s", lines[8]);
            Assert.StartsWith("Audio: Match(100)", lines[9]);
            Assert.Equal("Decision: Duplicate", lines[10]);
        }

        [Fact]
        public void JournalEntry_HasStructuredFields()
        {
            var entry = Compare().ToJournalEntry();

            Assert.Equal("duplicate", entry.Fields["DEDUPE_DECISION"]);
            Assert.Equal(_file1, entry.Fields["DEDUPE_FILE1"]);
            Assert.Equal("match", entry.Fields["DEDUPE_FRAMERATE"]);
            Assert.Equal("disabled", entry.Fields["DEDUPE_SIZE"]);
            Assert.Equal("100", entry.Fields["DEDUPE_FRAMES_SCORE"]);
            Assert.Contains("Decision: Duplicate", entry.Message);
        }

        [Fact]
        public void RuntimeOutsideTolerance_FailsAndSkipsTheRest()
        {
            _prober.Files[_file2] = Media(_file2, duration: 602.5);

            DedupeReport report = Compare();

            Assert.False(report.IsDuplicate);
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Runtime]!.Outcome);
            Assert.All(report.Checks.SkipWhile(c => c.Name != CheckNames.FrameRate),
                c => Assert.Equal(CheckOutcome.Skipped, c.Outcome));
            Assert.Equal(0, _extractor.Calls);
        }

        [Fact]
        public void RuntimeWithinTolerance_Matches()
        {
            _prober.Files[_file2] = Media(_file2, duration: 601.9);

            Assert.True(Compare().IsDuplicate);
        }

        [Fact]
        public void FrameRateMustBeExact()
        {
            _prober.Files[_file2] = Media(_file2, frameRate: "30000/1001");

            Assert.Equal(CheckOutcome.NoMatch, Compare()[CheckNames.FrameRate]!.Outcome);
        }

        [Fact]
        public void DifferentAspectRatio_Fails()
        {
            _prober.Files[_file2] = Media(_file2, width: 960, height: 720);

            Assert.Equal(CheckOutcome.NoMatch, Compare()[CheckNames.AspectRatio]!.Outcome);
        }

        [Fact]
        public void DifferentResolution_SameAspect_ComparesAtSmallerSize()
        {
            _prober.Files[_file2] = Media(_file2, width: 854, height: 480);

            DedupeReport report = Compare();

            Assert.True(report.IsDuplicate);
            // 854x480 is the smaller frame. Its comparison size is 427x240.
            Assert.Equal((427, 240), _extractor.LastSize);
        }

        [Fact]
        public void SizeCheck_WhenEnabled_UsesTolerance()
        {
            _settings.Prechecks.Size.Enabled = true;
            _settings.Prechecks.Size.ToleranceBytes = 10;
            _prober.Files[_file2] = Media(_file2, size: 1000011);

            Assert.Equal(CheckOutcome.NoMatch, Compare()[CheckNames.Size]!.Outcome);
        }

        [Fact]
        public void CodecCheck_WhenEnabled_ComparesCodecs()
        {
            _prober.Files[_file2] = Media(_file2, codec: "hevc");
            Assert.True(Compare().IsDuplicate);

            _settings.Prechecks.VideoCodec.Enabled = true;
            Assert.Equal(CheckOutcome.NoMatch, Compare()[CheckNames.VideoCodec]!.Outcome);
        }

        [Fact]
        public void BitrateCheck_UnknownBitrate_Fails()
        {
            _settings.Prechecks.Bitrate.Enabled = true;
            _prober.Files[_file2] = Media(_file2, bitRate: null);

            CheckResult result = Compare()[CheckNames.Bitrate]!;

            Assert.Equal(CheckOutcome.NoMatch, result.Outcome);
            Assert.Equal("2,000 kb/s / unknown", result.Detail);
        }

        [Fact]
        public void BitrateCheck_WithinTolerance_Matches()
        {
            _settings.Prechecks.Bitrate.Enabled = true;
            _prober.Files[_file2] = Media(_file2, bitRate: 2080000);

            Assert.Equal(CheckOutcome.Match, Compare()[CheckNames.Bitrate]!.Outcome);
        }

        [Fact]
        public void ShortFile_FailsSanity()
        {
            _prober.Files[_file2] = Media(_file2, duration: 119);
            _settings.Prechecks.Runtime.Enabled = false;

            CheckResult result = Compare()[CheckNames.Sanity]!;

            Assert.Equal(CheckOutcome.NoMatch, result.Outcome);
            Assert.Contains("file 2 is shorter than", result.Detail);
        }

        [Fact]
        public void AudioInOnlyOneFile_FailsSanity()
        {
            _prober.Files[_file2] = Media(_file2, audio: false);

            Assert.Equal("only file 1 has audio", Compare()[CheckNames.Sanity]!.Detail);
        }

        [Fact]
        public void NoAudioInEitherFile_DecidesOnFrames()
        {
            _prober.Files[_file1] = Media(_file1, audio: false);
            _prober.Files[_file2] = Media(_file2, audio: false);

            DedupeReport report = Compare();

            Assert.True(report.IsDuplicate);
            Assert.Equal(CheckOutcome.Skipped, report[CheckNames.Audio]!.Outcome);
        }

        [Fact]
        public void StartFrameBelowThreshold_SkipsEndFrameAndAudio()
        {
            _extractor.DifferentFile = _file2;

            DedupeReport report = Compare();

            Assert.False(report.IsDuplicate);
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Frames]!.Outcome);
            Assert.Contains("end not compared", report[CheckNames.Frames]!.Detail);
            Assert.Equal(CheckOutcome.Skipped, report[CheckNames.Audio]!.Outcome);
            Assert.Equal(2, _extractor.Calls);
            Assert.Equal(0, _fingerprinter.Calls);
        }

        [Fact]
        public void FramesAreSampledOneMinuteFromStartAndEnd()
        {
            _prober.Files[_file2] = Media(_file2, duration: 601);

            Compare();

            // File 1: one frame at each time. File 2: a window of 1 s + the 1 s runtime difference at each side.
            Assert.Equal(new[] { 60.0, 540.0 }, _extractor.Positions);
            Assert.Equal(new[] { (58.0, 4.0), (539.0, 4.0) }, _extractor.Windows);
        }

        [Fact]
        public void DifferentAudio_IsNotDuplicate()
        {
            _fingerprinter.Items[_file2] = RandomItems(2, 80);

            DedupeReport report = Compare();

            Assert.False(report.IsDuplicate);
            Assert.Equal(CheckOutcome.Match, report[CheckNames.Frames]!.Outcome);
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Audio]!.Outcome);
        }

        [Fact]
        public void AudioSample_StartsAtTheMiddle_AndSearchesAMargin()
        {
            _prober.Files[_file2] = Media(_file2, duration: 602);

            Compare();

            // File 1: middle 300, 10 s. File 2: middle 301, margin 1 + (2 / 2) = 2 s each side.
            Assert.Equal((300.0, 10.0), _fingerprinter.Requests[0]);
            Assert.Equal((299.0, 14.0), _fingerprinter.Requests[1]);
        }

        [Fact]
        public void SilenceInBothFiles_IsAMatch()
        {
            _fingerprinter.Items[_file1] = new uint[80];
            _fingerprinter.Items[_file2] = new uint[80];
            _levelMeter.Peaks[_file1] = double.NegativeInfinity;
            _levelMeter.Peaks[_file2] = -75;

            DedupeReport report = Compare();

            Assert.True(report.IsDuplicate, report.ToString());
            Assert.Equal("Audio: Match [both audio samples are silent]", report[CheckNames.Audio]!.ToString());
        }

        [Fact]
        public void SilenceInOnlyFile1_IsNotAMatch()
        {
            _fingerprinter.Items[_file1] = new uint[80];
            _fingerprinter.Items[_file2] = new uint[80];
            _levelMeter.Peaks[_file1] = double.NegativeInfinity;
            _levelMeter.Peaks[_file2] = -30;

            CheckResult result = Compare()[CheckNames.Audio]!;

            Assert.Equal(CheckOutcome.NoMatch, result.Outcome);
            Assert.Contains("file 2 is not", result.Detail);
        }

        [Fact]
        public void SteadySoundInBothFiles_IsNotAMatch()
        {
            // For example, the same hum or noise. Its fingerprint cannot be compared.
            _fingerprinter.Items[_file1] = new uint[80];
            _fingerprinter.Items[_file2] = new uint[80];

            CheckResult result = Compare()[CheckNames.Audio]!;

            Assert.Equal(CheckOutcome.NoMatch, result.Outcome);
            Assert.Contains("too uniform", result.Detail);
            Assert.Equal(new[] { _file1 }, _levelMeter.Requests);
        }

        [Fact]
        public void SameFile_Throws()
        {
            Assert.Throws<ArgumentException>(() =>
                new DuplicateDetector(_settings, _prober, _extractor, _fingerprinter, _levelMeter).Compare(_file1, _file1));
        }

        [Fact]
        public void SymbolicLinkToSameFile_Throws()
        {
            string link = Path.Combine(_directory, "link.mp4");
            File.CreateSymbolicLink(link, _file1);

            Assert.Throws<ArgumentException>(() =>
                new DuplicateDetector(_settings, _prober, _extractor, _fingerprinter, _levelMeter).Compare(_file1, link));
        }

        [Fact]
        public void MissingFile_Throws()
        {
            Assert.Throws<FileNotFoundException>(() =>
                new DuplicateDetector(_settings, _prober, _extractor, _fingerprinter, _levelMeter).Compare(_file1, "/nonexistent/x.mp4"));
        }

        private sealed class FakeProber : IMediaProber
        {
            public Dictionary<string, MediaInfo> Files { get; } = new Dictionary<string, MediaInfo>();

            public MediaInfo Probe(string path) => Files[path];
        }

        private sealed class FakeExtractor : IFrameExtractor
        {
            public string? DifferentFile { get; set; }
            public int Calls { get; private set; }
            public (int, int) LastSize { get; private set; }
            public List<double> Positions { get; } = new List<double>();

            public List<(double, double)> Windows { get; } = new List<(double, double)>();

            public GrayImage ExtractFrame(string path, int streamIndex, double positionSeconds, int width, int height)
            {
                Calls++;
                LastSize = (width, height);
                Positions.Add(positionSeconds);
                return Image(path == DifferentFile ? 2 : 1, width, height);
            }

            // The window has an unrelated frame, then the matching frame, then another unrelated frame.
            public IReadOnlyList<GrayImage> ExtractFrames(string path, int streamIndex, double startSeconds, double lengthSeconds,
                int width, int height)
            {
                Calls++;
                LastSize = (width, height);
                Windows.Add((startSeconds, lengthSeconds));
                return new[] { Image(9, width, height), Image(path == DifferentFile ? 2 : 1, width, height), Image(10, width, height) };
            }

            private static GrayImage Image(int seed, int width, int height)
            {
                var pixels = new byte[width * height];
                new Random(seed).NextBytes(pixels);
                return new GrayImage(width, height, pixels);
            }
        }

        private sealed class FakeLevelMeter : IAudioLevelMeter
        {
            // The level of each file. A file that is not in the list is loud.
            public Dictionary<string, double> Peaks { get; } = new Dictionary<string, double>();
            public List<string> Requests { get; } = new List<string>();

            public double MeasurePeakDecibels(string path, int streamIndex, double startSeconds, double lengthSeconds)
            {
                Requests.Add(path);
                return Peaks.TryGetValue(path, out double peak) ? peak : -10;
            }
        }

        private sealed class FakeFingerprinter : IAudioFingerprinter
        {
            public Dictionary<string, uint[]> Items { get; } = new Dictionary<string, uint[]>();
            public List<(double, double)> Requests { get; } = new List<(double, double)>();
            public int Calls => Requests.Count;

            public AudioFingerprint Fingerprint(string path, int streamIndex, double startSeconds, double lengthSeconds)
            {
                Requests.Add((startSeconds, lengthSeconds));
                return new AudioFingerprint(Items[path]);
            }
        }
    }
}
