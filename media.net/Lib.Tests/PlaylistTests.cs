using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrMedia.Lib.Tests
{
    // Expected values come from media.lib/playlist.sh on Debian, unless a test says that it checks a fixed bug or a
    // difference of the port.
    public class PlaylistTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "drmedia-playlist-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly Config _config;
        private readonly FakeTerminal _terminal = new FakeTerminal();
        private readonly Dictionary<string, string> _environment;
        private readonly List<string> _required = new List<string>();

        private static readonly IReadOnlyDictionary<string, string> UrlMap =
            new Dictionary<string, string> { ["/share/videos"] = "https://myserver/videos/" };

        public PlaylistTests()
        {
            Directory.CreateDirectory(_dir);
            _log = new Logger(_out, _err);
            _environment = new Dictionary<string, string> { ["HOME"] = Path.Combine(_dir, "home") };
            _config = new Config(_log, _environment);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }

        private sealed class FakeTerminal : ITerminal
        {
            public Queue<string?> Keys { get; } = new Queue<string?>();
            public string Written { get; private set; } = string.Empty;

            public string? EditLine(string prompt, string text, IReadOnlyList<string> history) => null;

            public string? ReadLine(string prompt) => null;

            public string? ReadKey() => Keys.Count > 0 ? Keys.Dequeue() : null;

            public void Write(string text)
            {
                Written += text;
            }
        }

        private Playlist NewPlaylist(string? smbConf = null)
        {
            var runner = new Runner(_log, _config);
            var playlist = new Playlist(_log, new Config(_log, _environment), runner, new Input(_log, runner, _terminal),
                smbConf ?? Path.Combine(_dir, "smb.conf"));
            playlist.RequirePackage = packages =>
            {
                _required.AddRange(packages);
                return 0;
            };
            return playlist;
        }

        private string WriteSmbConf(string text)
        {
            string path = Path.Combine(_dir, "smb.conf");
            File.WriteAllText(path, text);
            return path;
        }

        private static string Win(IReadOnlyDictionary<string, string> map, string file, int expectedStatus = 0)
        {
            string winPath;
            Assert.Equal(expectedStatus, Playlist.GetWinPath(map, file, out winPath));
            return winPath;
        }

        // -------------------- GetWinPath --------------------

        [Theory]
        [InlineData("Z")]
        [InlineData("Z:")]
        [InlineData("Z:\\")]
        public void GetWinPath_DriveLetter(string root)
        {
            var map = new Dictionary<string, string> { ["/share/videos/"] = root };
            Assert.Equal("Z:\\sub\\a.mp4", Win(map, "/share/videos/sub/a.mp4"));
        }

        [Fact]
        public void GetWinPath_DriveLetter_KeepsTheCase()
        {
            var map = new Dictionary<string, string> { ["/share/videos"] = "z:" };
            Assert.Equal("z:\\a.mp4", Win(map, "/share/videos/a.mp4"));
        }

        [Theory]
        [InlineData("/share/videos", "https://myserver/videos/")]
        [InlineData("/share/videos/", "https://myserver/videos")]
        public void GetWinPath_Url(string path, string root)
        {
            var map = new Dictionary<string, string> { [path] = root };
            Assert.Equal("https://myserver/videos/sub/a.mp4", Win(map, "/share/videos/sub/a.mp4"));
            Assert.Equal("https://myserver/videos/a b.mp4", Win(map, "/share/videos/a b.mp4"));
        }

        [Theory]
        [InlineData("\\\\myserver\\Videos\\")]
        [InlineData("\\\\myserver\\Videos")]
        public void GetWinPath_Unc(string root)
        {
            var map = new Dictionary<string, string> { ["/share/videos/"] = root };
            Assert.Equal("\\\\myserver\\Videos\\sub\\a.mp4", Win(map, "/share/videos/sub/a.mp4"));
        }

        [Fact]
        public void GetWinPath_OnlyAtAFolderBoundary()
        {
            var map = new Dictionary<string, string> { ["/share/videos/"] = "Z" };
            Assert.Equal(string.Empty, Win(map, "/share/videos2/x.mp4", 1));
            Assert.Equal(string.Empty, Win(map, "/share/videos", 1));
            Assert.Equal(string.Empty, Win(map, "/other/a.mp4", 1));
        }

        [Fact]
        public void GetWinPath_RootCoversAll()
        {
            var map = new Dictionary<string, string> { ["/"] = "Y:" };
            Assert.Equal("Y:\\share\\videos2\\x.mp4", Win(map, "/share/videos2/x.mp4"));
        }

        [Fact]
        public void GetWinPath_LongestMappingWins()
        {
            // Bash took the first match in the random order of the associative array.
            var map = new Dictionary<string, string> { ["/"] = "Y", ["/share/videos"] = "Z", ["/share"] = "X" };
            Assert.Equal("Z:\\a.mp4", Win(map, "/share/videos/a.mp4"));
            Assert.Equal("X:\\other\\a.mp4", Win(map, "/share/other/a.mp4"));
            Assert.Equal("Y:\\tmp\\a.mp4", Win(map, "/tmp/a.mp4"));
        }

        [Fact]
        public void GetWinPath_NoMap_Returns99()
        {
            Assert.Equal(string.Empty, Win(null!, "/a", 99));
        }

        [Fact]
        public void GetWinPath_EmptyMap_Returns1()
        {
            Assert.Equal(string.Empty, Win(new Dictionary<string, string>(), "/a", 1));
        }

        // -------------------- IsUrlRoot and RequireSamba --------------------

        [Theory]
        [InlineData("https://server/videos", true)]
        [InlineData("http://server", true)]
        [InlineData("smb+x.y-z://server", true)]
        [InlineData("Z", false)]
        [InlineData("Z:\\", false)]
        [InlineData("\\\\server\\share", false)]
        [InlineData("1http://server", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsUrlRoot_Works(string? root, bool expected)
        {
            Assert.Equal(expected, Playlist.IsUrlRoot(root));
        }

        [Fact]
        public void RequireSamba_DriveOrUnc_RequiresSambaOnce()
        {
            NewPlaylist().RequireSamba(new[] { "https://x/", "Z", "\\\\s\\v" });
            Assert.Equal(new[] { "samba" }, _required);
        }

        [Fact]
        public void RequireSamba_UrlsOnly_RequiresNothing()
        {
            Playlist playlist = NewPlaylist();
            playlist.RequireSamba(new[] { "https://x/", "http://y" });
            playlist.RequireSamba(new string[0]);
            Assert.Empty(_required);
        }

        // -------------------- GetShareMap --------------------

        [Fact]
        public void GetShareMap_ReadsDriveLetterComments()
        {
            string conf = WriteSmbConf(
                "[global]\n   workgroup = WORKGROUP\n\n" +
                "# DriveLetter: Z\n[media]\n   path = /var/media   \n   read only = no\n\n" +
                "[other]\n   path = /srv/other\n\n" +
                "# DriveLetter: M\n[music]\npath=/srv/music\n");
            var map = new Dictionary<string, string>();
            Assert.Equal(0, NewPlaylist(conf).GetShareMap(map));
            // Bash bug fixed: the spaces after "/var/media" were part of the path.
            Assert.Equal(new Dictionary<string, string> { ["/var/media"] = "Z", ["/srv/music"] = "M" }, map);
            Assert.Equal("Drive Mapping: Z = /var/media\nDrive Mapping: M = /srv/music\n", _out.ToString());
        }

        [Fact]
        public void GetShareMap_LowerCaseLetter_IsNotADriveLetter()
        {
            string conf = WriteSmbConf("# DriveLetter: z\n[media]\npath = /var/media\n");
            var map = new Dictionary<string, string>();
            Assert.Equal(1, NewPlaylist(conf).GetShareMap(map));
            Assert.Empty(map);
        }

        [Theory]
        [InlineData("\\\\SERVER\\My Videos")]
        [InlineData("https://server/videos/")]
        public void GetShareMap_UncPathOrUrl(string root)
        {
            string conf = WriteSmbConf("# DriveLetter: " + root + "  \n[media]\npath = /var/media\n");
            var map = new Dictionary<string, string>();
            Assert.Equal(0, NewPlaylist(conf).GetShareMap(map));
            Assert.Equal(new Dictionary<string, string> { ["/var/media"] = root }, map);
        }

        [Fact]
        public void GetShareMap_NoComments_Returns1()
        {
            string conf = WriteSmbConf("[media]\npath = /var/media\n");
            Assert.Equal(1, NewPlaylist(conf).GetShareMap(new Dictionary<string, string>()));
            Assert.Equal(string.Empty, _out.ToString());
        }

        [Fact]
        public void GetShareMap_NoFile_Returns1()
        {
            Assert.Equal(1, NewPlaylist(Path.Combine(_dir, "none.conf")).GetShareMap(new Dictionary<string, string>()));
        }

        [Fact]
        public void GetShareMap_NoMap_Returns99()
        {
            Assert.Equal(99, NewPlaylist().GetShareMap(null));
        }

        [Fact]
        public void GetShareMap_Verbose_WritesWhatItFinds()
        {
            string conf = WriteSmbConf("# DriveLetter: Z\n[media]\npath = /var/media\n");
            _log.Verbose = true;
            NewPlaylist(conf).GetShareMap(new Dictionary<string, string>());
            Assert.Contains("Found drive letter in " + conf + ": Z", _out.ToString(), StringComparison.Ordinal);
            Assert.Contains("Found path in " + conf + ": /var/media", _out.ToString(), StringComparison.Ordinal);
        }

        // -------------------- CreatePlaylist --------------------

        [Fact]
        public void CreatePlaylist_WritesTheFile_AsBash()
        {
            // Bash: the same bytes (od -c), with "/other/b.mp4" skipped.
            Playlist playlist = NewPlaylist();
            playlist.PlaylistTitle = "my list";
            playlist.PlaylistFile = Path.Combine(_dir, "out");
            int status = playlist.CreatePlaylist(new[] { "/share/videos/sub/a.mp4", "/other/b.mp4", "/share/videos/c d.mp4" }, UrlMap);

            Assert.Equal(0, status);
            string file = Path.Combine(_dir, "out", "my list.m3u8");
            Assert.Equal(file, playlist.PlaylistFile);
            Assert.Equal(file, playlist.PlaylistWinFile);
            byte[] expected = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(
                "#EXTM3U\r\n#my list.m3u8\r\nhttps://myserver/videos/sub/a.mp4\r\nhttps://myserver/videos/c d.mp4\r\n")).ToArray();
            Assert.Equal(expected, File.ReadAllBytes(file));
            Assert.Contains("File /other/b.mp4 is in a location with no mapping from Windows clients [skipping]", _err.ToString(), StringComparison.Ordinal);
            Assert.Empty(_required);
        }

        [Fact]
        public void CreatePlaylist_DefaultFile_IsInHome()
        {
            Playlist playlist = NewPlaylist();
            Assert.Equal(0, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Equal(Path.Combine(_dir, "home", "Videos", "Playlists", "playlist.m3u8"), playlist.PlaylistFile);
            Assert.True(File.Exists(playlist.PlaylistFile));
        }

        [Fact]
        public void CreatePlaylist_FileNameWithoutPath_IsInTheDefaultFolder()
        {
            Playlist playlist = NewPlaylist();
            playlist.PlaylistFile = "x.m3u8";
            Assert.Equal(0, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Equal(Path.Combine(_dir, "home", "Videos", "Playlists", "x.m3u8"), playlist.PlaylistFile);
        }

        [Fact]
        public void CreatePlaylist_FileNameWithPath()
        {
            Playlist playlist = NewPlaylist();
            string file = Path.Combine(_dir, "lists", "y.m3u8");
            playlist.PlaylistFile = file;
            playlist.PlaylistTitle = "ignored";
            Assert.Equal(0, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Equal(file, playlist.PlaylistFile);
            byte[] bytes = File.ReadAllBytes(file);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
            Assert.StartsWith("#EXTM3U\r\n#ignored.m3u8\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), StringComparison.Ordinal);
        }

        [Fact]
        public void CreatePlaylist_PlaylistOnAMappedShare_GivesTheClientPath()
        {
            var map = new Dictionary<string, string> { [_dir] = "Z" };
            Playlist playlist = NewPlaylist();
            playlist.PlaylistFile = Path.Combine(_dir, "lists");
            Assert.Equal(0, playlist.CreatePlaylist(new[] { Path.Combine(_dir, "a.mp4") }, map));
            Assert.Equal("Z:\\lists\\playlist.m3u8", playlist.PlaylistWinFile);
            Assert.Equal(new[] { "samba" }, _required);
            Assert.EndsWith("Z:\\a.mp4\r\n", File.ReadAllText(playlist.PlaylistFile), StringComparison.Ordinal);
        }

        [Fact]
        public void CreatePlaylist_NoFileMapped_WritesNothing()
        {
            Playlist playlist = NewPlaylist();
            playlist.PlaylistFile = Path.Combine(_dir, "out");
            Assert.Equal(1, playlist.CreatePlaylist(new[] { "/other/a.mp4" }, UrlMap));
            Assert.False(Directory.Exists(Path.Combine(_dir, "out")));
            Assert.Contains("none of the selected files are on Windows-mapped shares", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void CreatePlaylist_Strict_StopsAndWritesNothing()
        {
            // Bash bug fixed: the playlist was left with the files before the unmapped one.
            Playlist playlist = NewPlaylist();
            playlist.PlaylistStrict = true;
            playlist.PlaylistFile = Path.Combine(_dir, "out");
            Assert.Equal(2, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4", "/other/b.mp4", "/share/videos/c.mp4" }, UrlMap));
            Assert.False(File.Exists(Path.Combine(_dir, "out", "playlist.m3u8")));
            Assert.Equal(Path.Combine(_dir, "out"), playlist.PlaylistFile);
        }

        [Fact]
        public void CreatePlaylist_StrictFromTheEnvironment()
        {
            _environment["PLAYLIST_STRICT"] = "1";
            _environment["PLAYLIST_TITLE"] = "env title";
            _environment["PLAYLIST_FILE"] = "/x";
            Playlist playlist = NewPlaylist();
            Assert.True(playlist.PlaylistStrict);
            Assert.Equal("env title", playlist.PlaylistTitle);
            Assert.Equal("/x", playlist.PlaylistFile);
        }

        [Fact]
        public void CreatePlaylist_Exists_AsksBeforeOverwriting()
        {
            Playlist playlist = NewPlaylist();
            string file = Path.Combine(_dir, "a.m3u8");
            File.WriteAllText(file, "old");
            playlist.PlaylistFile = file;
            _terminal.Keys.Enqueue("n");
            Assert.Equal(2, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Equal("old", File.ReadAllText(file));
            Assert.Equal(file + " exists! Overwrite [y/N]? ", _terminal.Written);

            _terminal.Keys.Enqueue("Y");
            Assert.Equal(0, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Contains("https://myserver/videos/a.mp4", File.ReadAllText(file), StringComparison.Ordinal);
        }

        [Fact]
        public void CreatePlaylist_Exists_EnterIsNo()
        {
            Playlist playlist = NewPlaylist();
            string file = Path.Combine(_dir, "a.m3u8");
            File.WriteAllText(file, "old");
            playlist.PlaylistFile = file;
            _terminal.Keys.Enqueue(string.Empty);
            Assert.Equal(2, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
            Assert.Equal("old", File.ReadAllText(file));
        }

        [Fact]
        public void CreatePlaylist_OverwriteButNothingMapped_KeepsTheOldFile()
        {
            // Bash bug fixed: the old playlist was emptied and then deleted.
            Playlist playlist = NewPlaylist();
            string file = Path.Combine(_dir, "a.m3u8");
            File.WriteAllText(file, "old");
            playlist.PlaylistFile = file;
            _terminal.Keys.Enqueue("y");
            Assert.Equal(1, playlist.CreatePlaylist(new[] { "/other/a.mp4" }, UrlMap));
            Assert.Equal("old", File.ReadAllText(file));
        }

        [Fact]
        public void CreatePlaylist_NotWritable_Returns1()
        {
            string locked = Path.Combine(_dir, "locked");
            Directory.CreateDirectory(locked);
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                if (Environment.UserName == "root")
                    return;
                Playlist playlist = NewPlaylist();
                playlist.PlaylistFile = locked;
                Assert.Equal(1, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }, UrlMap));
                Assert.Contains("You don't have write permission to the playlist directory.", _err.ToString(), StringComparison.Ordinal);
            }
            finally
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        [Fact]
        public void CreatePlaylist_EmptyMap_Returns20()
        {
            Assert.Equal(20, NewPlaylist().CreatePlaylist(new[] { "/a.mp4" }, new Dictionary<string, string>()));
            Assert.Contains("FATAL: No drive mapping could be inferred through any available means.", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void CreatePlaylist_NoFiles_Returns99()
        {
            Assert.Equal(99, NewPlaylist().CreatePlaylist(null, UrlMap));
        }

        [Fact]
        public void CreatePlaylist_NoMap_UsesSamba()
        {
            string conf = WriteSmbConf("# DriveLetter: Z\n[media]\npath = /share/videos\n");
            Playlist playlist = NewPlaylist(conf);
            playlist.PlaylistFile = Path.Combine(_dir, "out");
            Assert.Equal(0, playlist.CreatePlaylist(new[] { "/share/videos/sub/a.mp4" }));
            Assert.EndsWith("Z:\\sub\\a.mp4\r\n", File.ReadAllText(playlist.PlaylistFile), StringComparison.Ordinal);
            Assert.Equal(new[] { "samba" }, _required);
        }

        [Fact]
        public void CreatePlaylist_NoMapAndNoSamba_WritesTheHelp()
        {
            Playlist playlist = NewPlaylist(Path.Combine(_dir, "none.conf"));
            Assert.Equal(1, playlist.CreatePlaylist(new[] { "/share/videos/a.mp4" }));
            Assert.Contains("PlayList Help:", _out.ToString(), StringComparison.Ordinal);
        }

        // -------------------- PlaylistHelp --------------------

        [Fact]
        public void PlaylistHelp_AsBash()
        {
            // Expected/PlaylistHelp.txt is the Bash output (HOME=/home/u), without the tab-stop codes of "tabs 4": the port
            // sets the tab stops only when the output is a terminal.
            _environment["HOME"] = "/home/u";
            NewPlaylist().PlaylistHelp();
            string expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Expected", "PlaylistHelp.txt"));
            Assert.Equal(expected, _out.ToString());
        }
    }
}
