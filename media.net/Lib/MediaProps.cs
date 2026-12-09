using System;
using System.Globalization;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using DrMedia.Lib.Video;

namespace DrMedia.Lib
{
    /// <summary>
    /// Resolution names, file names for display, and media properties for display. Port of media.lib/media-props.sh.
    /// </summary>
    /// <remarks>
    /// <para>Bash reads the properties with exiftool (GetResolution) and mediainfo (the text that the caller passes to
    /// DisplayMediaProperties). The port reads them with ffprobe (<see cref="IMediaProber"/>), and writes them as mediainfo
    /// does: durations as "1 h 5 min", "5 min 3 s", "45 s 120 ms" or "300 ms", and sizes in pixels as "1,080 pixels".</para>
    /// </remarks>
    public sealed class MediaProps
    {
        /// <summary>The smallest pixel count (width × height) above which a video is 8k. Bash: min_8k.</summary>
        public const int Min8k = 20736000;

        /// <summary>The smallest pixel count above which a video is 4k. Bash: min_4k.</summary>
        public const int Min4k = 5990400;

        /// <summary>The smallest pixel count above which a video is 1440p. Bash: min_1440.</summary>
        public const int Min1440 = 2880000;

        /// <summary>The smallest pixel count above which a video is 1080p. Bash: min_1080.</summary>
        public const int Min1080 = 1497600;

        /// <summary>The smallest pixel count above which a video is 720p. Bash: min_720.</summary>
        public const int Min720 = 614400;

        /// <summary>The smallest pixel count above which a video is 480p. Bash: min_480.</summary>
        public const int Min480 = 240000;

        /// <summary>The smallest pixel count above which a video is 320p; below it is 240p. Bash: min_320.</summary>
        public const int Min320 = 129600;

        private const string TableIndent = "        ";

        private readonly Logger _log;
        private readonly Runner _runner;
        private readonly IMediaProber _prober;

        /// <summary>Creates the media property functions.</summary>
        /// <param name="log">The logger.</param>
        /// <param name="config">The media configuration: <see cref="MediaRoot"/> starts as its repository.</param>
        /// <param name="runner">The runner, to install ffmpeg (ffprobe) if it is missing.</param>
        /// <param name="prober">Reads the media properties. Default: ffprobe.</param>
        public MediaProps(Logger log, MediaConfig config, Runner runner, IMediaProber? prober = null)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _prober = prober ?? new FfprobeMediaProber(new FfmpegTools());
            MediaRoot = config.Repo;
        }

        /// <summary>The media directory. <see cref="FormatFilename"/> removes it from the start of a name. Bash: MEDIA_ROOT.</summary>
        public string MediaRoot { get; set; }

        /// <summary>Makes <see cref="FormatFilename"/> give the name as it is, with its full path. Bash: DISPLAY_FULL_PATH.</summary>
        public bool DisplayFullPath { get; set; }

        /// <summary>Gives the resolution name of a video file. Installs ffmpeg if it is missing. Bash: GetResolution.</summary>
        /// <param name="file">The file.</param>
        /// <param name="resolution">The resolution name ("4k", "1080p", ...; see <see cref="GetResolution(int, int)"/>). Empty on an error.</param>
        /// <returns>0, 1 if the file has no video size (an error is written), or 99 if no file is given.</returns>
        /// <exception cref="RequireException">ffmpeg is missing and cannot be installed.</exception>
        public int GetResolution(string? file, out string resolution)
        {
            resolution = string.Empty;
            _runner.Require("ffmpeg");
            if (string.IsNullOrEmpty(file))
                return 99;

            VideoStreamInfo? video = null;
            try
            {
                video = _prober.Probe(file!).Video;
            }
            catch (Exception e) when (e is MediaToolException || e is IOException)
            {
                // As exiftool gives no data for a file that it cannot read.
            }
            if (video == null || video.Width <= 0 || video.Height <= 0)
            {
                _log.LogError("Unable to read resolution from: " + file + " (no data)");
                return 1;
            }
            resolution = GetResolution(video.Width, video.Height);
            return 0;
        }

        /// <summary>
        /// Gives the resolution name for a frame size: "8k", "4k", "1440p", "1080p", "720p", "480p", "320p" or "240p". The pixel
        /// count (width × height) must be above the limit of a name (<see cref="Min8k"/> and the others). Bash: _GetResolution.
        /// </summary>
        /// <remarks>Bash bug fixed: GetResolution gave the height as the width (exiftool writes the height first), so the
        /// verbose message showed "1080 x 1920". The name was correct.</remarks>
        /// <param name="width">The frame width.</param>
        /// <param name="height">The frame height.</param>
        /// <returns>The name, or an empty string if a size is 0 or less (Bash: status 99).</returns>
        public string GetResolution(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return string.Empty;

            _log.LogVerboseError("Resolution: " + width.ToString(CultureInfo.InvariantCulture) + " x " + height.ToString(CultureInfo.InvariantCulture));

            long rez = (long)width * height;
            if (rez > Min8k)
                return "8k";
            if (rez > Min4k)
                return "4k";
            if (rez > Min1440)
                return "1440p";
            if (rez > Min1080)
                return "1080p";
            if (rez > Min720)
                return "720p";
            if (rez > Min480)
                return "480p";
            if (rez > Min320)
                return "320p";
            return "240p";
        }

        /// <summary>
        /// Gives a file name for display: without <see cref="MediaRoot"/>, and with the folder in light blue, unless
        /// <see cref="DisplayFullPath"/> is set. Bash: FormatFilename.
        /// </summary>
        /// <remarks>Bash bug fixed: MEDIA_ROOT was a regular expression, and its first match anywhere in the name was removed.
        /// Now it is removed only from the start.</remarks>
        /// <param name="name">The file name, with its path.</param>
        /// <param name="coloredSubdirs">Color the folder. Bash: $2 (default 1).</param>
        /// <returns>The name for display. Empty if no name is given or it is not a file (Bash: status 99 or 1).</returns>
        public string FormatFilename(string? name, bool coloredSubdirs = true)
        {
            if (string.IsNullOrEmpty(name) || !File.Exists(name))
                return string.Empty;
            if (DisplayFullPath)
                return name!;

            string shown = !string.IsNullOrEmpty(MediaRoot) && name!.StartsWith(MediaRoot, StringComparison.Ordinal)
                ? name.Substring(MediaRoot.Length)
                : name!;
            if (!coloredSubdirs)
                return shown;

            int slash = shown.LastIndexOf('/');
            if (slash < 0)
                return shown;
            string subDir = slash == 0 ? "/" : shown.Substring(0, slash);
            return Colors.ColorText("LBLUE", subDir) + "/" + shown.Substring(slash + 1);
        }

        /// <summary>
        /// Writes the name of a file and its size, duration, height and width. Compact: one line, with the resolution name.
        /// Bash: DisplayMediaProperties.
        /// </summary>
        /// <remarks>Bash bugs fixed: the file name came from the caller's variable $file, not from the properties; and the
        /// duration had a space in front of it ("Size | &#160;5 min 3 s").</remarks>
        /// <param name="info">The properties of the file (Bash: the mediainfo text, and the caller's $file).</param>
        /// <param name="compact">One line. Bash: $2.</param>
        /// <param name="label">Written as "label) " before the name, if not empty. Bash: $3.</param>
        public void DisplayMediaProperties(MediaInfo info, bool compact = false, string? label = null)
        {
            foreach (string line in FormatMediaProperties(info, compact, label).Split('\n'))
                _log.Log(line);
        }

        /// <summary>
        /// Gives the text that <see cref="DisplayMediaProperties"/> writes, with a line break between the lines and none at
        /// the end. Bash: $(DisplayMediaProperties ...).
        /// </summary>
        /// <param name="info">The properties of the file.</param>
        /// <param name="compact">One line for the properties.</param>
        /// <param name="label">Written as "label) " before the name, if not empty.</param>
        /// <returns>The text.</returns>
        public string FormatMediaProperties(MediaInfo info, bool compact = false, string? label = null)
        {
            if (info == null)
                throw new ArgumentNullException(nameof(info));

            string nameLine = (string.IsNullOrEmpty(label) ? string.Empty : label + ") ") + FormatFilename(info.Path, false);
            string s = Files.GetDisplayFileSize(info.SizeBytes);
            string d = FormatDuration(info.DurationSeconds);
            VideoStreamInfo? video = info.Video;

            if (compact)
            {
                string w = video == null ? string.Empty : video.Width.ToString(CultureInfo.InvariantCulture);
                string h = video == null ? string.Empty : video.Height.ToString(CultureInfo.InvariantCulture);
                string rez = video == null ? string.Empty : GetResolution(video.Width, video.Height);
                return nameLine + "\n\t" + s + " | " + d + " | " + w + " x " + h + " (" + rez + ")";
            }

            // Bash indents the table by 8: its first column is empty in the first row and the 6 spaces of indentation
            // of the source lines in the others, and column -t adds 2.
            string hText = video == null ? string.Empty : FormatPixels(video.Height);
            string wText = video == null ? string.Empty : FormatPixels(video.Width);
            string table = Logger.FormatTable("Size\t" + s + "\nDuration\t" + d + "\nHeight\t" + hText + "\nWidth\t" + wText);
            var text = new System.Text.StringBuilder(nameLine);
            foreach (string row in table.Split('\n'))
                text.Append('\n').Append(TableIndent).Append(row);
            return text.ToString();
        }

        /// <summary>
        /// Writes a duration as mediainfo does: the two largest units, rounded down ("1 h 5 min", "5 min 3 s", "45 s 120 ms",
        /// "300 ms"). Bash: the Duration line of mediainfo.
        /// </summary>
        /// <param name="seconds">The duration in seconds.</param>
        /// <returns>The duration for display.</returns>
        public static string FormatDuration(double seconds)
        {
            long ms = seconds > 0 ? (long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero) : 0;
            if (ms < 1000)
                return Number(ms) + " ms";
            if (ms < 60000)
                return Number(ms / 1000) + " s " + Number(ms % 1000) + " ms";
            if (ms < 3600000)
                return Number(ms / 60000) + " min " + Number(ms / 1000 % 60) + " s";
            return Number(ms / 3600000) + " h " + Number(ms / 60000 % 60) + " min";
        }

        // "1,080 pixels": mediainfo writes "1 080 pixels", and Bash replaces the space with a comma.
        private static string FormatPixels(int pixels)
        {
            return pixels.ToString("#,0", CultureInfo.InvariantCulture) + " pixels";
        }

        private static string Number(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
