using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DrMedia.Lib.Video;
using DrMedia.Lib.Video.Audio;
using DrMedia.Lib.Video.Imaging;

namespace DrMedia.Lib.Dedupe
{
    /// <summary>Decides if two video files are duplicates.</summary>
    public interface IDuplicateDetector
    {
        /// <summary>Compares two video files.</summary>
        /// <exception cref="ArgumentException">The two paths are the same file.</exception>
        /// <exception cref="FileNotFoundException">A file does not exist.</exception>
        /// <exception cref="MediaToolException">ffmpeg or ffprobe cannot read a file.</exception>
        DedupeReport Compare(string file1, string file2);
    }

    /// <summary>The check names in a <see cref="DedupeReport"/>, in the order that the checks are done.</summary>
    public static class CheckNames
    {
        /// <summary>Both files have video, both or neither have audio, and both are long enough to sample.</summary>
        public const string Sanity = "Sanity";
        /// <summary>File sizes.</summary>
        public const string Size = "Size";
        /// <summary>Runtimes.</summary>
        public const string Runtime = "Runtime";
        /// <summary>Frame rates.</summary>
        public const string FrameRate = "Frame Rate";
        /// <summary>Display aspect ratios.</summary>
        public const string AspectRatio = "Aspect Ratio";
        /// <summary>Video codecs.</summary>
        public const string VideoCodec = "Video Codec";
        /// <summary>Video stream bit rates.</summary>
        public const string Bitrate = "Bitrate";
        /// <summary>Frame comparison.</summary>
        public const string Frames = "Frames";
        /// <summary>Audio comparison.</summary>
        public const string Audio = "Audio";
    }

    /// <summary>
    /// Decides if two video files are duplicates. The checks are done from the fastest to the
    /// slowest, and the first check that fails stops the comparison. A file pair is a duplicate
    /// only if no check fails, because a false "not a duplicate" result costs some disk space,
    /// but a false "duplicate" result can cause a unique video to be deleted.
    /// </summary>
    public sealed class DuplicateDetector : IDuplicateDetector
    {
        /// <summary>Frames are compared at this time from the start and from the end of each file.</summary>
        public const double FrameSampleOffsetSeconds = 60;

        /// <summary>The length of the audio sample, which starts at the middle of the audio stream.</summary>
        public const double AudioSampleSeconds = 10;

        /// <summary>Files shorter than this are never duplicates: the two frame samples would overlap.</summary>
        public const double MinimumRuntimeSeconds = 2 * FrameSampleOffsetSeconds;

        // The middles of two audio streams are not at the same point in the audio if one stream
        // is longer. The search for the best alignment covers half the runtime difference, plus
        // this margin for encoder delay and for extra frames at the start of one file.
        private const double AudioSearchMarginSeconds = 1;

        // Two copies of a video often start or end a few frames apart, and in a fast scene two
        // adjacent frames can look quite different. Thus the frame from file 1 is compared with
        // each frame of file 2 in a window around the same time, and the best score is used.
        // The window is this margin plus the runtime difference (extra time can be at the start
        // or at the end of a file), but not more than the maximum.
        private const double FrameSearchMarginSeconds = 1;
        private const double MaximumFrameSearchSeconds = 5;

        // The largest alignment search, if the runtime precheck is disabled and the runtimes are very different.
        private const double MaximumAudioSearchSeconds = 30;

        // A fingerprint with fewer items than this (approximately 2.5 seconds) is too short to compare.
        private const int MinimumFingerprintItems = 20;

        // A reference sample with less variety than this is silence or a steady sound such as
        // noise or hum (see AudioFingerprint.Variety). Its fingerprint cannot be compared.
        private const double MinimumFingerprintVariety = 0.5;

        // Audio with a peak level at or below this is silent. Encoded digital silence is usually
        // exactly zero, and even quiet room tone is louder than this.
        private const double MaximumSilencePeakDecibels = -60;

        private readonly DedupeSettings _settings;
        private readonly IMediaProber _prober;
        private readonly IFrameExtractor _frameExtractor;
        private readonly IAudioFingerprinter _fingerprinter;
        private readonly IAudioLevelMeter _levelMeter;

        /// <summary>Creates a detector that uses ffprobe and ffmpeg.</summary>
        public DuplicateDetector(DedupeSettings settings)
            : this(settings,
                new FfprobeMediaProber(settings?.Tools ?? throw new ArgumentNullException(nameof(settings))),
                new FfmpegFrameExtractor(settings.Tools),
                new ChromaprintFingerprinter(settings.Tools),
                new FfmpegAudioLevelMeter(settings.Tools))
        {
        }

        /// <summary>Creates a detector with the given media services.</summary>
        public DuplicateDetector(DedupeSettings settings, IMediaProber prober, IFrameExtractor frameExtractor,
            IAudioFingerprinter fingerprinter, IAudioLevelMeter levelMeter)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _settings.Validate();
            _prober = prober ?? throw new ArgumentNullException(nameof(prober));
            _frameExtractor = frameExtractor ?? throw new ArgumentNullException(nameof(frameExtractor));
            _fingerprinter = fingerprinter ?? throw new ArgumentNullException(nameof(fingerprinter));
            _levelMeter = levelMeter ?? throw new ArgumentNullException(nameof(levelMeter));
        }

        /// <inheritdoc />
        public DedupeReport Compare(string file1, string file2)
        {
            if (file1 == null)
                throw new ArgumentNullException(nameof(file1));
            if (file2 == null)
                throw new ArgumentNullException(nameof(file2));
            foreach (string file in new[] { file1, file2 })
            {
                if (!File.Exists(file))
                    throw new FileNotFoundException($"The file does not exist: {file}", file);
            }
            if (ResolvePath(file1) == ResolvePath(file2))
                throw new ArgumentException($"Both paths are the same file: {file1}");

            MediaInfo a = _prober.Probe(file1);
            MediaInfo b = _prober.Probe(file2);

            var checks = new List<(string Name, Func<CheckResult> Run)>
            {
                (CheckNames.Sanity, () => CheckSanity(a, b)),
                (CheckNames.Size, () => CheckSize(a, b)),
                (CheckNames.Runtime, () => CheckRuntime(a, b)),
                (CheckNames.FrameRate, () => CheckFrameRate(a.Video!, b.Video!)),
                (CheckNames.AspectRatio, () => CheckAspectRatio(a.Video!, b.Video!)),
                (CheckNames.VideoCodec, () => CheckVideoCodec(a.Video!, b.Video!)),
                (CheckNames.Bitrate, () => CheckBitrate(a.Video!, b.Video!)),
                (CheckNames.Frames, () => CompareFrames(a, b)),
                (CheckNames.Audio, () => CompareAudio(a, b)),
            };

            var results = new List<CheckResult>();
            bool failed = false;
            foreach (var check in checks)
            {
                if (failed)
                {
                    results.Add(new CheckResult(check.Name, CheckOutcome.Skipped));
                    continue;
                }
                CheckResult result = check.Run();
                results.Add(result);
                failed = result.Outcome == CheckOutcome.NoMatch;
            }

            return new DedupeReport(file1, file2, results, isDuplicate: !failed);
        }

        private static string ResolvePath(string path)
        {
            string fullPath = Path.GetFullPath(path);
            FileSystemInfo? target = new FileInfo(fullPath).ResolveLinkTarget(returnFinalTarget: true);
            return target?.FullName ?? fullPath;
        }

        private static CheckResult CheckSanity(MediaInfo a, MediaInfo b)
        {
            string? problem = null;
            if (a.Video == null)
                problem = "file 1 has no video stream";
            else if (b.Video == null)
                problem = "file 2 has no video stream";
            else if (a.Video.FrameWidth <= 0 || a.Video.FrameHeight <= 0)
                problem = "file 1 has no frame size";
            else if (b.Video.FrameWidth <= 0 || b.Video.FrameHeight <= 0)
                problem = "file 2 has no frame size";
            else if ((a.Audio == null) != (b.Audio == null))
                problem = a.Audio == null ? "only file 2 has audio" : "only file 1 has audio";
            else if (a.DurationSeconds < MinimumRuntimeSeconds)
                problem = $"file 1 is shorter than {FormatTime(MinimumRuntimeSeconds)} ({FormatTime(a.DurationSeconds)})";
            else if (b.DurationSeconds < MinimumRuntimeSeconds)
                problem = $"file 2 is shorter than {FormatTime(MinimumRuntimeSeconds)} ({FormatTime(b.DurationSeconds)})";

            return problem == null
                ? new CheckResult(CheckNames.Sanity, CheckOutcome.Match)
                : new CheckResult(CheckNames.Sanity, CheckOutcome.NoMatch, detail: problem);
        }

        private CheckResult CheckSize(MediaInfo a, MediaInfo b)
        {
            SizePrecheck precheck = _settings.Prechecks.Size;
            if (!precheck.Enabled)
                return new CheckResult(CheckNames.Size, CheckOutcome.Disabled);

            bool match = Math.Abs(a.SizeBytes - b.SizeBytes) <= precheck.ToleranceBytes;
            string detail = string.Format(CultureInfo.InvariantCulture, "{0:N0} / {1:N0} bytes", a.SizeBytes, b.SizeBytes);
            return Result(CheckNames.Size, match, detail);
        }

        private CheckResult CheckRuntime(MediaInfo a, MediaInfo b)
        {
            RuntimePrecheck precheck = _settings.Prechecks.Runtime;
            if (!precheck.Enabled)
                return new CheckResult(CheckNames.Runtime, CheckOutcome.Disabled);

            bool match = Math.Abs(a.DurationSeconds - b.DurationSeconds) <= precheck.ToleranceSeconds;
            return Result(CheckNames.Runtime, match, FormatTime(a.DurationSeconds) + " / " + FormatTime(b.DurationSeconds));
        }

        private CheckResult CheckFrameRate(VideoStreamInfo a, VideoStreamInfo b)
        {
            if (!_settings.Prechecks.FrameRate.Enabled)
                return new CheckResult(CheckNames.FrameRate, CheckOutcome.Disabled);

            bool match = a.FrameRate.IsPositive && a.FrameRate == b.FrameRate;
            return Result(CheckNames.FrameRate, match, FormatFrameRate(a.FrameRate) + " / " + FormatFrameRate(b.FrameRate));
        }

        private CheckResult CheckAspectRatio(VideoStreamInfo a, VideoStreamInfo b)
        {
            PercentPrecheck precheck = _settings.Prechecks.AspectRatio;
            if (!precheck.Enabled)
                return new CheckResult(CheckNames.AspectRatio, CheckOutcome.Disabled);

            bool match = WithinPercent(a.DisplayAspectRatio, b.DisplayAspectRatio, precheck.TolerancePercent);
            string detail = string.Format(CultureInfo.InvariantCulture, "{0:0.000} / {1:0.000}", a.DisplayAspectRatio, b.DisplayAspectRatio);
            return Result(CheckNames.AspectRatio, match, detail);
        }

        private CheckResult CheckVideoCodec(VideoStreamInfo a, VideoStreamInfo b)
        {
            if (!_settings.Prechecks.VideoCodec.Enabled)
                return new CheckResult(CheckNames.VideoCodec, CheckOutcome.Disabled);

            bool match = string.Equals(a.CodecName, b.CodecName, StringComparison.OrdinalIgnoreCase);
            return Result(CheckNames.VideoCodec, match, a.CodecName + " / " + b.CodecName);
        }

        private CheckResult CheckBitrate(VideoStreamInfo a, VideoStreamInfo b)
        {
            PercentPrecheck precheck = _settings.Prechecks.Bitrate;
            if (!precheck.Enabled)
                return new CheckResult(CheckNames.Bitrate, CheckOutcome.Disabled);

            // An unknown bit rate is a failure: a false "not a duplicate" is the safe result.
            bool match = a.BitRate != null && b.BitRate != null
                && WithinPercent(a.BitRate.Value, b.BitRate.Value, precheck.TolerancePercent);
            return Result(CheckNames.Bitrate, match, FormatBitRate(a.BitRate) + " / " + FormatBitRate(b.BitRate));
        }

        private CheckResult CompareFrames(MediaInfo a, MediaInfo b)
        {
            VideoStreamInfo videoA = a.Video!;
            VideoStreamInfo videoB = b.Video!;

            // Scale both frames to the size of the smaller one (by pixel count), then make both
            // smaller again to the size that SSIM works best at.
            VideoStreamInfo smaller = (long)videoA.FrameWidth * videoA.FrameHeight <= (long)videoB.FrameWidth * videoB.FrameHeight
                ? videoA : videoB;
            StructuralSimilarity.GetComparisonSize(smaller.FrameWidth, smaller.FrameHeight, out int width, out int height);
            string size = string.Format(CultureInfo.InvariantCulture, "compared at {0}x{1}", width, height);
            double threshold = _settings.Frames.MatchThreshold;
            double window = Math.Min(MaximumFrameSearchSeconds,
                FrameSearchMarginSeconds + Math.Abs(a.DurationSeconds - b.DurationSeconds));

            FrameScore start = CompareFrame(a, b, FrameSampleOffsetSeconds, FrameSampleOffsetSeconds, window, width, height);
            if (start.Score < threshold)
            {
                // The end frame cannot raise the score (the score is the lower of the two), so do not read it.
                return new CheckResult(CheckNames.Frames, CheckOutcome.NoMatch, start.Score,
                    string.Format(CultureInfo.InvariantCulture, "start {0}, end not compared, {1}", start, size));
            }

            FrameScore end = CompareFrame(a, b, a.DurationSeconds - FrameSampleOffsetSeconds,
                b.DurationSeconds - FrameSampleOffsetSeconds, window, width, height);
            int score = Math.Min(start.Score, end.Score);
            return new CheckResult(CheckNames.Frames, score >= threshold ? CheckOutcome.Match : CheckOutcome.NoMatch, score,
                string.Format(CultureInfo.InvariantCulture, "start {0}, end {1}, {2}", start, end, size));
        }

        // Compares the frame of file 1 at positionA with each frame of file 2 within the window
        // around positionB, and returns the best score.
        private FrameScore CompareFrame(MediaInfo a, MediaInfo b, double positionA, double positionB, double window,
            int width, int height)
        {
            GrayImage frameA = _frameExtractor.ExtractFrame(a.Path, a.Video!.Index, positionA, width, height);
            double startB = Math.Max(0, positionB - window);
            IReadOnlyList<GrayImage> framesB = _frameExtractor.ExtractFrames(b.Path, b.Video!.Index, startB,
                (positionB - startB) + window, width, height);

            double best = -1;
            int bestIndex = 0;
            for (int i = 0; i < framesB.Count; i++)
            {
                double similarity = StructuralSimilarity.Compare(frameA, framesB[i]);
                if (similarity > best)
                {
                    best = similarity;
                    bestIndex = i;
                }
            }

            // The time of the best frame, from its position in the window. It is approximate
            // (to one frame) and only for the report.
            double frameRate = b.Video.FrameRate.ToDouble();
            double? shift = frameRate > 0 ? startB + (bestIndex / frameRate) - positionB : (double?)null;
            return new FrameScore((int)Math.Floor(best * 100), shift);
        }

        private readonly struct FrameScore
        {
            public FrameScore(int score, double? shiftSeconds)
            {
                Score = score;
                ShiftSeconds = shiftSeconds;
            }

            public int Score { get; }

            public double? ShiftSeconds { get; }

            public override string ToString() => ShiftSeconds == null
                ? Score.ToString(CultureInfo.InvariantCulture)
                : string.Format(CultureInfo.InvariantCulture, "{0} at {1:+0.00;-0.00;0.00} s", Score, ShiftSeconds.Value);
        }

        private CheckResult CompareAudio(MediaInfo a, MediaInfo b)
        {
            if (a.Audio == null || b.Audio == null)
                return new CheckResult(CheckNames.Audio, CheckOutcome.Skipped, detail: "neither file has audio");

            double durationA = a.Audio.DurationSeconds ?? a.DurationSeconds;
            double durationB = b.Audio.DurationSeconds ?? b.DurationSeconds;
            double middleA = durationA / 2;
            double middleB = durationB / 2;

            // The sample from file 1 is the reference. The sample from file 2 is longer by the
            // search margin at each end, and the matcher finds where the reference fits in it.
            double margin = Math.Min(MaximumAudioSearchSeconds,
                (Math.Abs(durationA - durationB) / 2) + AudioSearchMarginSeconds);
            double startB = Math.Max(0, middleB - margin);
            double lengthB = (middleB - startB) + AudioSampleSeconds + margin;

            AudioFingerprint reference = _fingerprinter.Fingerprint(a.Path, a.Audio.Index, middleA, AudioSampleSeconds);
            AudioFingerprint candidate = _fingerprinter.Fingerprint(b.Path, b.Audio.Index, startB, lengthB);

            if (reference.Items.Length < MinimumFingerprintItems || candidate.Items.Length < MinimumFingerprintItems)
                return new CheckResult(CheckNames.Audio, CheckOutcome.NoMatch, detail: "audio sample too short to compare");

            if (reference.Variety < MinimumFingerprintVariety)
            {
                // The fingerprint cannot tell silence from a steady sound, but the level can.
                // Silence in both files is a match. Any other steady sound cannot be compared.
                bool silentA = _levelMeter.MeasurePeakDecibels(a.Path, a.Audio.Index, middleA, AudioSampleSeconds)
                    <= MaximumSilencePeakDecibels;
                bool silentB = silentA
                    && _levelMeter.MeasurePeakDecibels(b.Path, b.Audio.Index, middleB, AudioSampleSeconds)
                    <= MaximumSilencePeakDecibels;
                if (silentA && silentB)
                    return new CheckResult(CheckNames.Audio, CheckOutcome.Match, detail: "both audio samples are silent");
                return new CheckResult(CheckNames.Audio, CheckOutcome.NoMatch, detail: silentA
                    ? "the audio sample of file 1 is silent, but file 2 is not"
                    : "the audio sample of file 1 is too uniform to compare");
            }

            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(reference, candidate);
            if (match == null)
                return new CheckResult(CheckNames.Audio, CheckOutcome.NoMatch, detail: "no alignment found");

            int score = (int)Math.Floor(match.Score);
            double shift = startB + match.OffsetSeconds - middleA;
            string detail = string.Format(CultureInfo.InvariantCulture, "file 2 is shifted {0:+0.00;-0.00;0.00} s", shift);
            return new CheckResult(CheckNames.Audio,
                score >= _settings.Audio.MatchThreshold ? CheckOutcome.Match : CheckOutcome.NoMatch, score, detail);
        }

        private static CheckResult Result(string name, bool match, string detail)
        {
            return new CheckResult(name, match ? CheckOutcome.Match : CheckOutcome.NoMatch, detail: detail);
        }

        // True if the values are within a percentage of the larger value.
        private static bool WithinPercent(double a, double b, double percent)
        {
            double larger = Math.Max(Math.Abs(a), Math.Abs(b));
            return larger == 0 || Math.Abs(a - b) / larger * 100 <= percent;
        }

        private static string FormatTime(double seconds)
        {
            // Whole hours, so that a runtime of more than one day does not wrap to 0.
            var time = TimeSpan.FromSeconds(seconds);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:mm\\:ss\\.fff}", (long)time.TotalHours, time);
        }

        private static string FormatFrameRate(Rational rate)
        {
            if (!rate.IsPositive)
                return "unknown";
            return rate.Denominator == 1
                ? rate.ToString()
                : string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.###})", rate, rate.ToDouble());
        }

        private static string FormatBitRate(long? bitRate)
        {
            return bitRate == null
                ? "unknown"
                : string.Format(CultureInfo.InvariantCulture, "{0:N0} kb/s", bitRate.Value / 1000);
        }
    }
}
