using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using DrMedia.Lib.Video;
using Xunit;

namespace DrMedia.Lib.Tests
{
    // Expected values come from media.lib/media-props.sh on Debian (with mediainfo and exiftool), unless a test says that it
    // checks a fixed bug or a difference of the port.
    public class MediaPropsTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "drmedia-props-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly FakeProber _prober = new FakeProber();
        private readonly MediaProps _props;

        public MediaPropsTests()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "data"));
            File.WriteAllText(Path.Combine(_dir, "data", "global.conf"), "");
            File.WriteAllText(Path.Combine(_dir, "data", "media-scripts.conf"), "");
            _log = new Logger(_out, _err);
            var config = new Config(_log, new Dictionary<string, string>
            {
                ["HOME"] = "/home/u",
                ["DRB_DATA"] = Path.Combine(_dir, "data"),
                ["DRB_MEDIA_REPO"] = _dir + "/",
            });
            config.SourceConfigFile();
            MediaConfig media = MediaConfig.Load(config, _log);
            _props = new MediaProps(_log, media, new Runner(_log, config), _prober);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }

        private sealed class FakeProber : IMediaProber
        {
            public MediaInfo? Info { get; set; }

            public MediaInfo Probe(string path)
            {
                if (Info == null)
                    throw new MediaToolException("ffprobe failed");
                return Info;
            }
        }

        private string MakeFile(string relativePath, int size = 1)
        {
            string path = Path.Combine(_dir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[size]);
            return path;
        }

        private static MediaInfo Info(string path, long size, double seconds, int width, int height)
        {
            var video = new VideoStreamInfo(0, "h264", width, height, new Rational(1, 1), new Rational(30, 1), null, 0);
            return new MediaInfo(path, size, seconds, video, null);
        }

        // -------------------- GetResolution (width, height) --------------------

        [Theory]
        [InlineData(7680, 4320, "8k")]
        [InlineData(3840, 2160, "4k")]
        [InlineData(2560, 1440, "1440p")]
        [InlineData(1920, 1080, "1080p")]
        [InlineData(1280, 720, "720p")]
        [InlineData(640, 480, "480p")]
        [InlineData(480, 320, "320p")]
        [InlineData(360, 240, "240p")]
        [InlineData(64, 48, "240p")]
        [InlineData(1080, 1920, "1080p")]
        public void GetResolution_Names(int width, int height, string expected)
        {
            Assert.Equal(expected, _props.GetResolution(width, height));
        }

        [Theory]
        [InlineData(MediaProps.Min8k, "4k")]
        [InlineData(MediaProps.Min8k + 1, "8k")]
        [InlineData(MediaProps.Min4k, "1440p")]
        [InlineData(MediaProps.Min4k + 1, "4k")]
        [InlineData(MediaProps.Min320, "240p")]
        [InlineData(MediaProps.Min320 + 1, "320p")]
        public void GetResolution_LimitIsExclusive(int pixels, string expected)
        {
            Assert.Equal(expected, _props.GetResolution(pixels, 1));
        }

        [Theory]
        [InlineData(0, 5)]
        [InlineData(5, 0)]
        [InlineData(-1, 5)]
        public void GetResolution_ZeroSize_IsEmpty(int width, int height)
        {
            Assert.Equal(string.Empty, _props.GetResolution(width, height));
        }

        [Fact]
        public void GetResolution_Verbose_WritesWidthByHeight()
        {
            // Bash bug fixed: exiftool gave the height first, so the message said "1080 x 1920".
            _log.Verbose = true;
            _props.GetResolution(1920, 1080);
            Assert.Equal("Resolution: 1920 x 1080\n", _err.ToString());
        }

        [Fact]
        public void GetResolution_NotVerbose_WritesNothing()
        {
            _props.GetResolution(1920, 1080);
            Assert.Equal(string.Empty, _err.ToString());
        }

        // -------------------- GetResolution (file) --------------------

        [Fact]
        public void GetResolution_File_UsesTheProber()
        {
            string file = MakeFile("a.mp4");
            _prober.Info = Info(file, 1, 10, 1920, 1080);
            string rez;
            Assert.Equal(0, _props.GetResolution(file, out rez));
            Assert.Equal("1080p", rez);
        }

        [Fact]
        public void GetResolution_File_Empty_Returns99()
        {
            string rez;
            Assert.Equal(99, _props.GetResolution("", out rez));
            Assert.Equal(99, _props.GetResolution(null, out rez));
            Assert.Equal(string.Empty, rez);
        }

        [Fact]
        public void GetResolution_File_ProbeFails_Returns1()
        {
            string rez;
            Assert.Equal(1, _props.GetResolution("/no/such.mp4", out rez));
            Assert.Equal(string.Empty, rez);
            Assert.Contains("Unable to read resolution from: /no/such.mp4 (no data)", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void GetResolution_File_NoVideo_Returns1()
        {
            string file = MakeFile("a.mp3");
            _prober.Info = new MediaInfo(file, 1, 70, null, null);
            string rez;
            Assert.Equal(1, _props.GetResolution(file, out rez));
            Assert.Contains("Unable to read resolution from: " + file + " (no data)", _err.ToString(), StringComparison.Ordinal);
        }

        // -------------------- FormatFilename --------------------

        [Fact]
        public void FormatFilename_ColorsTheSubdirectory()
        {
            string file = MakeFile("sub/short.mp4");
            Assert.Equal("\u001b[1;34msub\u001b[0m/short.mp4", _props.FormatFilename(file));
        }

        [Fact]
        public void FormatFilename_NoColor()
        {
            string file = MakeFile("sub/short.mp4");
            Assert.Equal("sub/short.mp4", _props.FormatFilename(file, false));
        }

        [Fact]
        public void FormatFilename_InTheRoot_HasNoFolder()
        {
            string file = MakeFile("short.mp4");
            Assert.Equal("short.mp4", _props.FormatFilename(file));
        }

        [Fact]
        public void FormatFilename_DeepFolder()
        {
            string file = MakeFile("a/b/c.mp4");
            Assert.Equal("\u001b[1;34ma/b\u001b[0m/c.mp4", _props.FormatFilename(file));
        }

        [Fact]
        public void FormatFilename_NotAFile_IsEmpty()
        {
            Assert.Equal(string.Empty, _props.FormatFilename(Path.Combine(_dir, "nope.mp4")));
            Assert.Equal(string.Empty, _props.FormatFilename(_dir));
            Assert.Equal(string.Empty, _props.FormatFilename(""));
            Assert.Equal(string.Empty, _props.FormatFilename(null));
        }

        [Fact]
        public void FormatFilename_DisplayFullPath()
        {
            string file = MakeFile("sub/short.mp4");
            _props.DisplayFullPath = true;
            Assert.Equal(file, _props.FormatFilename(file));
        }

        [Fact]
        public void FormatFilename_MediaRootStartsFromTheRepo()
        {
            Assert.Equal(_dir + "/", _props.MediaRoot);
        }

        [Fact]
        public void FormatFilename_OutsideTheRoot_KeepsThePath()
        {
            string file = MakeFile("x/a.mp4");
            _props.MediaRoot = "/elsewhere/";
            Assert.Equal(file, _props.FormatFilename(file, false));
        }

        [Fact]
        public void FormatFilename_RootOnlyAtTheStart()
        {
            // Bash bug fixed: sed removed the first match of MEDIA_ROOT anywhere in the name (as a regular expression).
            string file = MakeFile("x/sub/a.mp4");
            _props.MediaRoot = "sub/";
            Assert.Equal(file, _props.FormatFilename(file, false));
        }

        [Fact]
        public void FormatFilename_RootWithoutSlash()
        {
            string file = MakeFile("sub/a.mp4");
            _props.MediaRoot = _dir;
            Assert.Equal("/sub/a.mp4", _props.FormatFilename(file, false));
            Assert.Equal("\u001b[1;34m/sub\u001b[0m/a.mp4", _props.FormatFilename(file));
        }

        // -------------------- FormatDuration --------------------

        [Theory]
        [InlineData(0.3, "300 ms")]
        [InlineData(0, "0 ms")]
        [InlineData(1.0, "1 s 0 ms")]
        [InlineData(9.9996, "10 s 0 ms")]
        [InlineData(45.12, "45 s 120 ms")]
        [InlineData(59.9, "59 s 900 ms")]
        [InlineData(70.034286, "1 min 10 s")]
        [InlineData(119.9, "1 min 59 s")]
        [InlineData(303.4, "5 min 3 s")]
        [InlineData(3599.7, "59 min 59 s")]
        [InlineData(3659.9, "1 h 0 min")]
        [InlineData(3906, "1 h 5 min")]
        [InlineData(7200, "2 h 0 min")]
        public void FormatDuration_AsMediainfo(double seconds, string expected)
        {
            Assert.Equal(expected, MediaProps.FormatDuration(seconds));
        }

        // -------------------- DisplayMediaProperties --------------------

        [Fact]
        public void DisplayMediaProperties_Full()
        {
            // Bash: "        Duration   45 s 120 ms" (mediainfo's space before the value; fixed).
            string file = MakeFile("short.mp4");
            _props.DisplayMediaProperties(Info(file, 6380, 45.12, 320, 240), false, "7");
            Assert.Equal(
                "7) short.mp4\n" +
                "        Size      6 KB\n" +
                "        Duration  45 s 120 ms\n" +
                "        Height    240 pixels\n" +
                "        Width     320 pixels\n",
                _out.ToString());
        }

        [Fact]
        public void DisplayMediaProperties_Full_ThousandsSeparator()
        {
            string file = MakeFile("mid.mp4");
            _props.DisplayMediaProperties(Info(file, 42393, 303.4, 1920, 1080));
            Assert.Equal(
                "mid.mp4\n" +
                "        Size      41 KB\n" +
                "        Duration  5 min 3 s\n" +
                "        Height    1,080 pixels\n" +
                "        Width     1,920 pixels\n",
                _out.ToString());
        }

        [Fact]
        public void DisplayMediaProperties_Compact()
        {
            // Bash: "\t41 KB |  5 min 3 s | ..." (the same space; fixed).
            string file = MakeFile("mid.mp4");
            _props.DisplayMediaProperties(Info(file, 42393, 303.4, 1920, 1080), true);
            Assert.Equal("mid.mp4\n\t41 KB | 5 min 3 s | 1920 x 1080 (1080p)\n", _out.ToString());
        }

        [Fact]
        public void DisplayMediaProperties_Compact_4k()
        {
            string file = MakeFile("long.mkv");
            _props.DisplayMediaProperties(Info(file, 786432, 3906, 3840, 2160), true, "3");
            Assert.Equal("3) long.mkv\n\t768 KB | 1 h 5 min | 3840 x 2160 (4k)\n", _out.ToString());
        }

        [Fact]
        public void DisplayMediaProperties_NoVideo()
        {
            string file = MakeFile("audio.mp3");
            _props.DisplayMediaProperties(new MediaInfo(file, 560128, 70.034286, null, null), true);
            _props.DisplayMediaProperties(new MediaInfo(file, 560128, 70.034286, null, null));
            Assert.Equal(
                "audio.mp3\n" +
                "\t547 KB | 1 min 10 s |  x  ()\n" +
                "audio.mp3\n" +
                "        Size      547 KB\n" +
                "        Duration  1 min 10 s\n" +
                "        Height    \n" +
                "        Width     \n",
                _out.ToString());
        }

        [Fact]
        public void DisplayMediaProperties_NameWithoutColor_InASubfolder()
        {
            string file = MakeFile("sub/a.mp4");
            _props.DisplayMediaProperties(Info(file, 10, 1, 64, 48), true, "1");
            Assert.Equal("1) sub/a.mp4\n\t10B | 1 s 0 ms | 64 x 48 (240p)\n", _out.ToString());
        }

        [Fact]
        public void FormatMediaProperties_IsWhatDisplayWrites()
        {
            string file = MakeFile("sub/a.mp4");
            MediaInfo info = Info(file, 42393, 303.4, 1920, 1080);
            foreach (bool compact in new[] { true, false })
            {
                _out.GetStringBuilder().Clear();
                _props.DisplayMediaProperties(info, compact, "4");
                Assert.Equal(_out.ToString(), _props.FormatMediaProperties(info, compact, "4") + "\n");
            }
            Assert.Equal("4) sub/a.mp4\n\t41 KB | 5 min 3 s | 1920 x 1080 (1080p)", _props.FormatMediaProperties(info, true, "4"));
        }

        [Fact]
        public void DisplayMediaProperties_Quiet_WritesNothing()
        {
            string file = MakeFile("a.mp4");
            _log.Quiet = true;
            _props.DisplayMediaProperties(Info(file, 10, 1, 64, 48), false);
            _props.DisplayMediaProperties(Info(file, 10, 1, 64, 48), true);
            Assert.Equal(string.Empty, _out.ToString());
        }

        // -------------------- With ffprobe --------------------

        [Fact]
        public void WithFfprobe_ResolutionAndProperties()
        {
            string file = Path.Combine(_dir, "sub", "clip.mp4");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true };
            foreach (string arg in new[] { "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=blue:size=1280x720:rate=25:duration=45.12",
                "-c:v", "libx264", "-preset", "ultrafast", file })
                start.ArgumentList.Add(arg);
            using (Process process = Process.Start(start)!)
            {
                process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.Equal(0, process.ExitCode);
            }

            var log = new Logger(_out, _err);
            var config = new Config(log, new Dictionary<string, string>
            {
                ["HOME"] = "/home/u",
                ["DRB_DATA"] = Path.Combine(_dir, "data"),
                ["DRB_MEDIA_REPO"] = _dir + "/",
            });
            config.SourceConfigFile();
            var props = new MediaProps(log, MediaConfig.Load(config, log), new Runner(log, config));

            string rez;
            Assert.Equal(0, props.GetResolution(file, out rez));
            Assert.Equal("720p", rez);

            props.DisplayMediaProperties(new FfprobeMediaProber(new FfmpegTools()).Probe(file), true, "1");
            string size = Files.GetDisplayFileSize(new FileInfo(file).Length);
            Assert.EndsWith("1) sub/clip.mp4\n\t" + size + " | 45 s 120 ms | 1280 x 720 (720p)\n", _out.ToString(), StringComparison.Ordinal);
        }
    }
}
