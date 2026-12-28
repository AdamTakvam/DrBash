using System;
using System.Collections.Generic;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrMedia.Lib.Tests
{
    public class MediaConfigTests : IDisposable
    {
        private readonly string _data = Path.Combine(Path.GetTempPath(), "drmedia-config-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly Dictionary<string, string> _environment;

        public MediaConfigTests()
        {
            Directory.CreateDirectory(_data);
            File.WriteAllText(Path.Combine(_data, "global.conf"), "");
            _log = new Logger(_out, _err);
            _environment = new Dictionary<string, string> { ["HOME"] = "/home/u", ["DRB_DATA"] = _data };
        }

        private string MediaConf => Path.Combine(_data, "media-scripts.conf");

        public void Dispose()
        {
            if (Directory.Exists(_data))
                Directory.Delete(_data, recursive: true);
        }

        private (Config, MediaConfig) Load(string? mediaConf = "")
        {
            if (mediaConf != null)
                File.WriteAllText(MediaConf, mediaConf);
            var config = new Config(_log, _environment);
            config.SourceConfigFile();
            return (config, MediaConfig.Load(config, _log));
        }

        private string DataPath(string name)
        {
            return Path.Combine(_data, name);
        }

        // -------------------- Settings --------------------

        [Fact]
        public void Defaults()
        {
            var (_, media) = Load();
            Assert.Equal(Environment.UserName, media.User);
            Assert.Equal("users", media.Group);
            // Fixed bug: the Bash defaults were the literal text ~/Videos, which no command expands.
            Assert.Equal("/home/u/Videos", media.Repo);
            Assert.Equal("/home/u/Videos/Staging", media.Staging);
            Assert.Equal("/home/u/Videos/Playlists", media.Playlists);
            Assert.Equal("mp4 avi", media.Exts);
            Assert.True(media.Compact);
            Assert.True(media.RepoSearch);
            Assert.Equal("", media.Map);
            Assert.Equal(DataPath("media-scripts.conf"), media.MediaConfigFile);
        }

        [Fact]
        public void SourceMediaConfigFile_ReadsTheSettings()
        {
            var (_, media) = Load("DRB_MEDIA_REPO=/mnt/f\nDRB_MEDIA_COMPACT=no\nDRB_MEDIA_REPOSEARCH=maybe\nDRB_MEDIA_MAP='/mnt/f=Z'\n");
            Assert.Equal("/mnt/f", media.Repo);
            Assert.False(media.Compact);
            Assert.False(media.RepoSearch);
            Assert.Equal("/mnt/f=Z", media.Map);
        }

        [Fact]
        public void Environment_IsUsedWhenTheFileDoesNotSetIt()
        {
            _environment["DRB_MEDIA_REPO"] = "/mnt/env";
            var (_, media) = Load();
            Assert.Equal("/mnt/env", media.Repo);
        }

        [Fact]
        public void SourceMediaConfigFile_MissingFile_LogsAndKeepsTheDefaults()
        {
            var (_, media) = Load(null);
            Assert.Contains("Configuration file does not exist or is not readable: " + MediaConf, _err.ToString());
            Assert.Contains("\t2. To suppress this warning, just create an empty file at that location.", _err.ToString());
            Assert.Equal("users", media.Group);
        }

        [Fact]
        public void MapAndPlaylists_AreSetOnlyForThisProgram()
        {
            var (config, media) = Load("DRB_MEDIA_MAP=/a=Z\n");
            media.Map = "/b=Y";
            media.Playlists = "/tmp/pl";
            Assert.Equal("/b=Y", media.Map);
            Assert.Equal("/tmp/pl", config.ConfigGet("MEDIA_PLAYLISTS"));
            Assert.Equal("DRB_MEDIA_MAP=/a=Z\n", File.ReadAllText(MediaConf));
        }

        [Fact]
        public void ConfigSet_SavesMediaSettingsInMediaScriptsConf()
        {
            var (config, _) = Load("");
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("MEDIA_GROUP", "video"));
            Assert.Equal("DRB_MEDIA_GROUP=video\n", File.ReadAllText(MediaConf));
            Assert.Equal(ConfigSetResult.ReadOnly, config.ConfigSet("MEDIA_LIB", "/x"));
        }

        // -------------------- IsMediaFile and NameTaken --------------------

        [Theory]
        [InlineData("a.mp4", true)]
        [InlineData("A.MP4", true)]
        [InlineData("dir.x/b.avi", true)]
        [InlineData("a.mkv", false)]
        [InlineData("mp4", false)]
        [InlineData("a.mp4.part", false)]
        public void IsMediaFile_ChecksTheExtension(string file, bool expected)
        {
            var (_, media) = Load();
            Assert.Equal(expected, media.IsMediaFile(file));
        }

        [Fact]
        public void IsMediaFile_ListMayHaveDotsAndCapitals()
        {
            // Fixed bug: Bash made only the file extension lower case, so an extension in capitals in the list never matched.
            var (_, media) = Load("DRB_MEDIA_EXTS='.MKV  webm'\n");
            Assert.True(media.IsMediaFile("a.mkv"));
            Assert.True(media.IsMediaFile("a.webm"));
            Assert.False(media.IsMediaFile("a.mp4"));
        }

        [Fact]
        public void NameTaken_FollowsBash()
        {
            string a = DataPath("a.mp4");
            string b = DataPath("b.mp4");
            File.WriteAllText(a, "a");
            File.WriteAllText(b, "b");

            Assert.True(MediaConfig.NameTaken(a, b));
            Assert.False(MediaConfig.NameTaken(a, DataPath("c.mp4")));
            Assert.False(MediaConfig.NameTaken(a, a));
            // A rename that only changes the case: on a case-sensitive file system, A.mp4 is not listed.
            Assert.False(MediaConfig.NameTaken(a, DataPath("A.mp4")));
        }

        [Fact]
        public void NameTaken_SymbolicLinkToTheSameFile_IsNotTaken()
        {
            string a = DataPath("a.mp4");
            File.WriteAllText(a, "a");
            File.CreateSymbolicLink(DataPath("link.mp4"), a);
            Assert.False(MediaConfig.NameTaken(a, DataPath("link.mp4")));
        }

        // -------------------- Data files --------------------

        [Fact]
        public void DataFiles_AreInTheDataDirectory()
        {
            // Fixed bug: Bash used ${DRB_DATA:-.}, the current directory if DRB_DATA is not set, not the default ~/.config/DrBash.
            var (_, media) = Load();
            Assert.Equal(DataPath("media-fixtitle-abbr.shdata"), media.FileAbbr);
            Assert.Equal(DataPath("media-fixtitle-filler.shdata"), media.FileFiller);
            Assert.Equal(DataPath("media-fixtitle-patterns.shdata"), media.FilePatterns);
            Assert.Equal(DataPath("media-fixtitle-delete.shdata"), media.FileDelete);
            Assert.Equal(DataPath("media-fixtags-tagfixes.shdata"), media.FileTags);
            Assert.Equal(DataPath("media-fixtags-autotags.shdata"), media.FileAutoTags);
        }

        [Fact]
        public void ReadDataFile_SkipsCommentsAndEmptyLines()
        {
            string file = DataPath("list.shdata");
            File.WriteAllText(file, "# comment\nHD\n\n   \n  # indented comment\n  VHS\nPG-13\n");
            Assert.Equal(new[] { "HD", "  VHS", "PG-13" }, MediaConfig.ReadDataFile(file));
        }

        [Fact]
        public void ConfigFiles_ReadTheLists()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileAbbr, "# abbreviations\nHD\nDVD\n");
            File.WriteAllText(media.FileFiller, "# filler\na\nthe\n");
            File.WriteAllText(media.FilePatterns, "# patterns\n()\n");
            Assert.Equal(new[] { "HD", "DVD" }, media.ConfigFileAbbr());
            Assert.Equal(new[] { "a", "the" }, media.ConfigFileFiller());
            Assert.Equal(new[] { "()" }, media.ConfigFilePatterns());
        }

        [Fact]
        public void ConfigFile_Missing_LogsAndGivesNull()
        {
            var (_, media) = Load();
            Assert.Null(media.ConfigFileAbbr());
            Assert.Contains("Configuration file not found: " + media.FileAbbr, _err.ToString());
        }

        [Fact]
        public void ConfigFile_Unreadable_LogsAndGivesNull()
        {
            if (Environment.UserName == "root")
                return;
            var (_, media) = Load();
            File.WriteAllText(media.FileFiller, "a\n");
            File.SetUnixFileMode(media.FileFiller, UnixFileMode.None);
            Assert.Null(media.ConfigFileFiller());
            Assert.Contains("Configuration file cannot be read: " + media.FileFiller, _err.ToString());
        }

        [Fact]
        public void ConfigFileDelete_RemovesPatternsThatMatchEverything()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileDelete, "# delete\n~$\n\\.part$\n()\n.*\n(a\n");
            Assert.Equal(new[] { "~$", "\\.part$", "(a" }, media.ConfigFileDelete());
            Assert.Contains("Ignoring deletion pattern that would match every file: ()", _err.ToString());
            Assert.Contains("Ignoring deletion pattern that would match every file: .*", _err.ToString());
        }

        [Fact]
        public void ConfigFileTagFixes_ReadsTheArray()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileTags, "# fixes\n(\n  # comment\n  ['\\bfavourite\\b']='fav'\n  ['x$']='y'\n)\n");
            IReadOnlyDictionary<string, string>? fixes = media.ConfigFileTagFixes();
            Assert.Equal("fav", fixes!["\\bfavourite\\b"]);
            Assert.Equal("y", fixes["x$"]);
        }

        [Fact]
        public void ConfigFileTagFixes_MissingFile_MakesTheDefault()
        {
            var (_, media) = Load();
            IReadOnlyDictionary<string, string>? fixes = media.ConfigFileTagFixes();
            Assert.Equal("fav", fixes!["favorite"]);
            Assert.Equal("# Set of replacement patterns used to normalize media tags.\ndeclare -A tagfixes=(\n  [favorite]='fav'\n)\n", File.ReadAllText(media.FileTags));
        }

        [Fact]
        public void ConfigFileAutoTags_MissingFile_MakesAnEmptyDefault()
        {
            var (_, media) = Load();
            Assert.Empty(media.ConfigFileAutoTags()!);
            Assert.Equal("# Set of words or regex patterns that, if found in a media title, add the tag given as the value.\ndeclare -A autotags=(\n)\n", File.ReadAllText(media.FileAutoTags));
        }

        [Fact]
        public void ConfigFileAutoTags_InvalidArray_LogsAndGivesNull()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileAutoTags, "[a]=b\n");
            Assert.Null(media.ConfigFileAutoTags());
            Assert.Contains("Autotags file is not a valid associative array: " + media.FileAutoTags, _err.ToString());
        }

        // The new format: each file is a Bash script that assigns one variable. The old format above still reads.

        [Fact]
        public void ConfigFileAbbr_ReadsTheNewFormat()
        {
            var (_, media) = Load();
            const string text = "# c\nabbr=(\n  'HD'\n  'don'\\''t'\n  '\\bhd\\s'\n  # mid\n  '  VHS'\n)\n";
            File.WriteAllText(media.FileAbbr, text);
            Assert.Equal(new[] { "HD", "don't", "\\bhd\\s", "  VHS" }, media.ConfigFileAbbr());
            Assert.Equal(text, File.ReadAllText(media.FileAbbr));
        }

        [Fact]
        public void ConfigFileAbbr_OldFormat_IsNotConverted()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileAbbr, "# c\nHD\n");
            Assert.Equal(new[] { "HD" }, media.ConfigFileAbbr());
            Assert.Equal("# c\nHD\n", File.ReadAllText(media.FileAbbr));
            Assert.False(File.Exists(media.FileAbbr + ".old"));
        }

        [Fact]
        public void ConfigFilePatterns_CommentsOnly_IsEmpty()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FilePatterns, "# only\npatterns=(\n)\n");
            Assert.Empty(media.ConfigFilePatterns()!);
        }

        [Fact]
        public void ConfigFileAbbr_InvalidNewFormat_LogsAndGivesNull()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileAbbr, "abbr=( 'x'\n");
            Assert.Null(media.ConfigFileAbbr());
            Assert.Contains(media.FileAbbr, _err.ToString());
        }

        [Fact]
        public void ConfigFileDelete_NewFormat_DropsEmptyMatch()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileDelete, "delete=( '' '~$' )\n");
            Assert.Equal(new[] { "~$" }, media.ConfigFileDelete());
            Assert.Contains("Ignoring deletion pattern that would match every file: ", _err.ToString());
        }

        [Fact]
        public void ConfigFileTagFixes_ReadsTheNewFormat()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileTags, "# c\ndeclare -A tagfixes=(\n  [favorite]='fav'\n  ['\\.\\.+']='.'\n)\n");
            IReadOnlyDictionary<string, string>? fixes = media.ConfigFileTagFixes();
            Assert.Equal("fav", fixes!["favorite"]);
            Assert.Equal(".", fixes["\\.\\.+"]);
        }

        [Fact]
        public void ConfigFileTagFixes_NewFormatWithoutDeclare_LogsAndGivesNull()
        {
            var (_, media) = Load();
            File.WriteAllText(media.FileTags, "x\ntagfixes=([a]='b')\n");
            Assert.Null(media.ConfigFileTagFixes());
            Assert.Contains("Tag Fixes file is not a valid associative array: " + media.FileTags, _err.ToString());
        }
    }
}
