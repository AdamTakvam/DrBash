using DrMedia.Lib.Tests;
using DrMedia.Lib.Video.Audio;
using DrMedia.Lib.Video.Imaging;
using Xunit;
using DrMedia.Lib.Video;

namespace DrMedia.Lib.Tests.Video
{
    // These tests run the real ffprobe and ffmpeg programs on synthetic clips.
    public class FfmpegIntegrationTests : IClassFixture<TestClips>
    {
        private readonly TestClips _clips;
        private readonly FfmpegTools _tools = new FfmpegTools();

        public FfmpegIntegrationTests(TestClips clips)
        {
            _clips = clips;
        }

        [Fact]
        public void Probe_ReadsStreams()
        {
            MediaInfo info = new FfprobeMediaProber(_tools).Probe(_clips.Original);

            Assert.InRange(info.DurationSeconds, 129.5, 130.5);
            Assert.Equal(320, info.Video!.Width);
            Assert.Equal(240, info.Video.Height);
            Assert.Equal(new Rational(30, 1), info.Video.FrameRate);
            Assert.Equal("h264", info.Video.CodecName);
            Assert.NotNull(info.Video.BitRate);
            Assert.Equal(44100, info.Audio!.SampleRate);
        }

        [Fact]
        public void ExtractFrame_ScalesToRequestedSize()
        {
            GrayImage frame = new FfmpegFrameExtractor(_tools).ExtractFrame(_clips.Original, 0, 60, 100, 75);

            Assert.Equal(100, frame.Width);
            Assert.Equal(75, frame.Height);
        }

        [Fact]
        public void ExtractFrame_AfterTheEnd_Throws()
        {
            Assert.Throws<MediaToolException>(() => new FfmpegFrameExtractor(_tools).ExtractFrame(_clips.Original, 0, 500, 100, 75));
        }

        [Fact]
        public void Fingerprints_OfReencodedAudio_Match()
        {
            var fingerprinter = new ChromaprintFingerprinter(_tools);
            AudioFingerprint reference = fingerprinter.Fingerprint(_clips.Original, 1, 65, 10);
            // The re-encoded file has its audio as stream 1 too. Start 2 seconds earlier to test the alignment search.
            AudioFingerprint candidate = fingerprinter.Fingerprint(_clips.Reencoded, 1, 63, 14);

            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(reference, candidate);

            Assert.InRange(reference.Items.Length, 40, 90);
            Assert.InRange(match!.Score, 75, 100);
            Assert.InRange(match.OffsetSeconds, 1.8, 2.2);
        }

        [Fact]
        public void PeakLevel_OfSilenceAndMusic()
        {
            var meter = new FfmpegAudioLevelMeter(_tools);

            Assert.Equal(double.NegativeInfinity, meter.MeasurePeakDecibels(_clips.Silent, 1, 60, 10));
            Assert.InRange(meter.MeasurePeakDecibels(_clips.Original, 1, 60, 10), -20, 0);
        }

        [Fact]
        public void Probe_MissingFile_Throws()
        {
            Assert.Throws<System.IO.FileNotFoundException>(() => new FfprobeMediaProber(_tools).Probe("/nonexistent/clip.mp4"));
        }
    }
}
