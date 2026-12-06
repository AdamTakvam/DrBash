using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace DrMedia.Lib.Video
{
    /// <summary>Reads the properties of a media file.</summary>
    public interface IMediaProber
    {
        /// <summary>Reads the properties of a media file.</summary>
        /// <exception cref="MediaToolException">The file cannot be read as media.</exception>
        MediaInfo Probe(string path);
    }

    /// <summary>
    /// Reads media properties with ffprobe. ffprobe reads only the file headers, so the time
    /// does not increase with the file length.
    /// </summary>
    public sealed class FfprobeMediaProber : IMediaProber
    {
        private readonly FfmpegTools _tools;

        /// <summary>Creates a prober.</summary>
        public FfprobeMediaProber(FfmpegTools tools)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        }

        /// <inheritdoc />
        public MediaInfo Probe(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                throw new FileNotFoundException("The file does not exist.", path);

            byte[] json = ToolRunner.Run(_tools.FfprobePath, new[]
            {
                "-v", "error",
                "-print_format", "json",
                "-show_format",
                "-show_streams",
                "--", path,
            }, _tools.TimeoutSeconds);

            return Parse(Encoding.UTF8.GetString(json), path, file.Length);
        }

        /// <summary>Makes a <see cref="MediaInfo"/> from ffprobe JSON output.</summary>
        internal static MediaInfo Parse(string json, string path, long sizeBytes)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            VideoStreamInfo? video = null;
            AudioStreamInfo? audio = null;
            double? videoDuration = null;

            if (root.TryGetProperty("streams", out JsonElement streams))
            {
                foreach (JsonElement stream in streams.EnumerateArray())
                {
                    string type = GetString(stream, "codec_type") ?? "";
                    if (type == "video" && video == null && !IsAttachedPicture(stream))
                    {
                        video = ParseVideo(stream);
                        videoDuration = GetDouble(stream, "duration");
                    }
                    else if (type == "audio" && audio == null)
                    {
                        audio = new AudioStreamInfo(
                            GetInt(stream, "index") ?? 0,
                            GetString(stream, "codec_name") ?? "unknown",
                            (int)(GetDouble(stream, "sample_rate") ?? 0),
                            GetInt(stream, "channels") ?? 0,
                            GetDouble(stream, "duration"));
                    }
                }
            }

            double duration = 0;
            if (root.TryGetProperty("format", out JsonElement format))
                duration = GetDouble(format, "duration") ?? 0;
            if (duration <= 0)
                duration = videoDuration ?? 0;
            if (duration <= 0)
                throw new MediaToolException($"ffprobe did not report a runtime for: {path}");

            return new MediaInfo(path, sizeBytes, duration, video, audio);
        }

        private static VideoStreamInfo ParseVideo(JsonElement stream)
        {
            Rational.TryParse(GetString(stream, "sample_aspect_ratio"), out Rational sampleAspectRatio);
            Rational.TryParse(GetString(stream, "r_frame_rate"), out Rational frameRate);

            return new VideoStreamInfo(
                GetInt(stream, "index") ?? 0,
                GetString(stream, "codec_name") ?? "unknown",
                GetInt(stream, "width") ?? 0,
                GetInt(stream, "height") ?? 0,
                sampleAspectRatio,
                frameRate,
                GetBitRate(stream),
                GetRotation(stream));
        }

        // MP4 files record the stream bit rate in "bit_rate". Matroska (MKV) files usually do
        // not, but mkvmerge writes it to the "BPS" tag (sometimes "BPS-eng").
        private static long? GetBitRate(JsonElement stream)
        {
            double? bitRate = GetDouble(stream, "bit_rate");
            if (bitRate == null && stream.TryGetProperty("tags", out JsonElement tags))
                bitRate = GetDouble(tags, "BPS") ?? GetDouble(tags, "BPS-eng");
            return bitRate > 0 ? (long?)bitRate : null;
        }

        // A phone video held upright is usually stored on its side, with a rotation for players.
        // ffprobe shows it in a display matrix ("rotation": -90). Old versions show a "rotate" tag.
        private static int GetRotation(JsonElement stream)
        {
            double? rotation = null;
            if (stream.TryGetProperty("side_data_list", out JsonElement sideData) && sideData.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in sideData.EnumerateArray())
                {
                    rotation = GetDouble(item, "rotation");
                    if (rotation != null)
                        break;
                }
            }
            if (rotation == null && stream.TryGetProperty("tags", out JsonElement tags))
                rotation = GetDouble(tags, "rotate");

            int degrees = (int)Math.Round(rotation ?? 0) % 360;
            return degrees < 0 ? degrees + 360 : degrees;
        }

        private static bool IsAttachedPicture(JsonElement stream)
        {
            return stream.TryGetProperty("disposition", out JsonElement disposition)
                && GetInt(disposition, "attached_pic") == 1;
        }

        private static string? GetString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out JsonElement value))
                return null;
            return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        }

        // ffprobe writes most numbers as JSON strings ("duration": "39600.007007").
        private static double? GetDouble(JsonElement element, string name)
        {
            string? text = GetString(element, name);
            if (text != null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                && !double.IsNaN(value) && !double.IsInfinity(value))
                return value;
            return null;
        }

        private static int? GetInt(JsonElement element, string name)
        {
            double? value = GetDouble(element, name);
            return value == null ? (int?)null : (int)value.Value;
        }
    }
}
