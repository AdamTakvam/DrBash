using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DrMedia.Lib.Video;

namespace DrMedia.Lib.Dedupe
{
    /// <summary>
    /// All settings of the duplicate test. The default values are the recommended values.
    /// The settings file (appsettings.json) needs to contain only the values that are different.
    /// </summary>
    public sealed class DedupeSettings
    {
        /// <summary>Where to find ffmpeg and ffprobe.</summary>
        public FfmpegTools Tools { get; set; } = new FfmpegTools();

        /// <summary>The fast tests on file properties, done before the frames and the audio are compared.</summary>
        public PrecheckSettings Prechecks { get; set; } = new PrecheckSettings();

        /// <summary>The frame comparison.</summary>
        public ScoreSettings Frames { get; set; } = new ScoreSettings { MatchThreshold = 90 };

        /// <summary>The audio comparison.</summary>
        public ScoreSettings Audio { get; set; } = new ScoreSettings { MatchThreshold = 70 };

        /// <summary>Reads settings from a JSON file. Comments and trailing commas are permitted.</summary>
        /// <exception cref="SettingsException">The file cannot be read, or a value is not valid.</exception>
        public static DedupeSettings Load(string path)
        {
            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new SettingsException($"Cannot read the settings file {path}: {ex.Message}", ex);
            }

            var options = new JsonSerializerOptions
            {
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                PropertyNameCaseInsensitive = true,
                // An unknown name is almost always a typing error ("Enabeld"). Without this
                // option, the setting would silently keep its default value.
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                // Fill the default objects instead of replacing them. Without this option,
                // "Size": { "Enabled": true } would make a new object, and its tolerance
                // would be 0 instead of the default value.
                PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
            };

            DedupeSettings? settings;
            try
            {
                settings = JsonSerializer.Deserialize<DedupeSettings>(json, options);
            }
            catch (JsonException ex)
            {
                throw new SettingsException($"The settings file {path} is not valid: {ex.Message}", ex);
            }
            if (settings == null)
                throw new SettingsException($"The settings file {path} is empty.");

            settings.Validate();
            return settings;
        }

        /// <summary>Makes sure that all values are in their permitted ranges.</summary>
        /// <exception cref="SettingsException">A value is not valid.</exception>
        public void Validate()
        {
            var errors = new List<string>();
            if (Tools == null || Prechecks == null || Frames == null || Audio == null ||
                Prechecks.Size == null || Prechecks.Runtime == null || Prechecks.FrameRate == null ||
                Prechecks.AspectRatio == null || Prechecks.VideoCodec == null || Prechecks.Bitrate == null)
            {
                throw new SettingsException("A settings section is null. Remove it to use its default values.");
            }

            if (string.IsNullOrWhiteSpace(Tools.FfmpegPath))
                errors.Add("Tools.FfmpegPath must not be empty.");
            if (string.IsNullOrWhiteSpace(Tools.FfprobePath))
                errors.Add("Tools.FfprobePath must not be empty.");
            if (Tools.TimeoutSeconds <= 0)
                errors.Add("Tools.TimeoutSeconds must be more than 0.");

            CheckThreshold(errors, "Frames.MatchThreshold", Frames.MatchThreshold);
            CheckThreshold(errors, "Audio.MatchThreshold", Audio.MatchThreshold);
            CheckTolerance(errors, "Prechecks.Size.ToleranceBytes", Prechecks.Size.ToleranceBytes);
            CheckTolerance(errors, "Prechecks.Runtime.ToleranceSeconds", Prechecks.Runtime.ToleranceSeconds);
            CheckTolerance(errors, "Prechecks.AspectRatio.TolerancePercent", Prechecks.AspectRatio.TolerancePercent);
            CheckTolerance(errors, "Prechecks.Bitrate.TolerancePercent", Prechecks.Bitrate.TolerancePercent);

            if (errors.Count > 0)
                throw new SettingsException("Settings are not valid: " + string.Join(" ", errors));
        }

        private static void CheckThreshold(List<string> errors, string name, double value)
        {
            if (double.IsNaN(value) || value < 0 || value > 100)
                errors.Add($"{name} must be from 0 to 100.");
        }

        private static void CheckTolerance(List<string> errors, string name, double value)
        {
            if (double.IsNaN(value) || value < 0)
                errors.Add($"{name} must not be less than 0.");
        }
    }

    /// <summary>A settings value is not valid.</summary>
    public sealed class SettingsException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public SettingsException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    /// <summary>Settings for a similarity comparison that gives a score from 0 to 100.</summary>
    public sealed class ScoreSettings
    {
        /// <summary>The lowest score (0 to 100) that is a match.</summary>
        public double MatchThreshold { get; set; }
    }

    /// <summary>Settings for the prechecks.</summary>
    public sealed class PrecheckSettings
    {
        /// <summary>
        /// File sizes must be within a tolerance. Disabled by default: a different encode of the
        /// same video almost always has a different size. Only copies of one encode (with
        /// different metadata, for example) have nearly the same size.
        /// </summary>
        public SizePrecheck Size { get; set; } = new SizePrecheck { Enabled = false, ToleranceBytes = 1048576 };

        /// <summary>Runtimes must be within a tolerance. Enabled by default.</summary>
        public RuntimePrecheck Runtime { get; set; } = new RuntimePrecheck { Enabled = true, ToleranceSeconds = 2 };

        /// <summary>
        /// Frame rates must be exactly the same. Enabled by default: at different frame rates,
        /// the frames at the sample times are not the same frames.
        /// </summary>
        public Precheck FrameRate { get; set; } = new Precheck { Enabled = true };

        /// <summary>
        /// Display aspect ratios must be within a tolerance. Enabled by default: if the picture
        /// shapes are different, one copy is cropped, padded, or stretched, and the frames
        /// cannot match after scaling.
        /// </summary>
        public PercentPrecheck AspectRatio { get; set; } = new PercentPrecheck { Enabled = true, TolerancePercent = 1 };

        /// <summary>
        /// Video codecs (h264, hevc, ...) must be the same. Disabled by default: a copy encoded
        /// again with a different codec is still a duplicate. Different videos are already found
        /// by the frame comparison, so this check only adds false negatives.
        /// </summary>
        public Precheck VideoCodec { get; set; } = new Precheck { Enabled = false };

        /// <summary>
        /// Video stream bit rates must be within a tolerance. Disabled by default.
        /// </summary>
        /// <remarks>
        /// The bit rate is the quantity of data that the encoder uses for each second of video.
        /// It is not set by the resolution and frame rate: the person or program that encodes the
        /// video chooses a quality, and the encoder uses as many bits as each scene needs for that
        /// quality (a dark, still scene needs few bits, a fast action scene needs many). Thus two
        /// encodes of one video at the same resolution usually have different bit rates. Only
        /// copies of the same encode (for example, the same file in a different container) have
        /// almost the same bit rate. A small tolerance allows for the different ways that
        /// containers calculate the value. If the bit rate of a file is not known, the check fails.
        /// </remarks>
        public PercentPrecheck Bitrate { get; set; } = new PercentPrecheck { Enabled = false, TolerancePercent = 5 };
    }

    /// <summary>A precheck that can be enabled or disabled.</summary>
    public class Precheck
    {
        /// <summary>True to do this check.</summary>
        public bool Enabled { get; set; }
    }

    /// <summary>The file size precheck.</summary>
    public sealed class SizePrecheck : Precheck
    {
        /// <summary>The largest permitted size difference, in bytes.</summary>
        public long ToleranceBytes { get; set; }
    }

    /// <summary>The runtime precheck.</summary>
    public sealed class RuntimePrecheck : Precheck
    {
        /// <summary>The largest permitted runtime difference, in seconds.</summary>
        public double ToleranceSeconds { get; set; }
    }

    /// <summary>A precheck with a tolerance in percent.</summary>
    public sealed class PercentPrecheck : Precheck
    {
        /// <summary>The largest permitted difference, as a percentage of the larger value.</summary>
        public double TolerancePercent { get; set; }
    }
}
