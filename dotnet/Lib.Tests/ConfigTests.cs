using System;
using System.Collections.Generic;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // Ports lib/test.config.sh, and adds tests for the parts that it does not cover.
    public class ConfigTests : IDisposable
    {
        private readonly string _data = Path.Combine(Path.GetTempPath(), "drdotnet-config-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly Dictionary<string, string> _environment;

        public ConfigTests()
        {
            Directory.CreateDirectory(_data);
            _log = new Logger(_out, _err);
            _environment = new Dictionary<string, string> { ["HOME"] = "/home/u", ["DRB_DATA"] = _data };
        }

        private string GlobalConf => Path.Combine(_data, "global.conf");

        public void Dispose()
        {
            if (Directory.Exists(_data))
                Directory.Delete(_data, recursive: true);
        }

        private Config Load(string globalConf = "")
        {
            File.WriteAllText(GlobalConf, globalConf);
            var config = new Config(_log, _environment);
            config.SourceConfigFile();
            return config;
        }

        // -------------------- Loading --------------------

        [Fact]
        public void SourceConfigFile_ReadsGlobalConf()
        {
            Config config = Load("DRB_LOG_COLOR=yes\nDRB_LOG_TIMESTAMPS=no\n");
            Assert.Equal(GlobalConf, config.GlobalConfigFile);
            Assert.True(config.LogColor);
            Assert.False(config.LogTimestamps);
            Assert.True(config.LogLabels);
        }

        [Fact]
        public void SourceConfigFile_MissingFile_ThrowsAndLogs()
        {
            var config = new Config(_log, _environment);
            var ex = Assert.Throws<ConfigException>(() => config.SourceConfigFile());
            Assert.Contains("FATAL: Configuration file does not exist or is not readable: " + GlobalConf, ex.Message);
            Assert.Contains("DRB_DATA environment variable", _err.ToString());
        }

        [Fact]
        public void Source_FileWinsOverTheEnvironment()
        {
            _environment["DRB_LOG_COLOR"] = "no";
            _environment["DRB_LOG_LABELS"] = "no";
            Config config = Load("DRB_LOG_COLOR=yes\n");
            Assert.True(config.LogColor);
            Assert.False(config.LogLabels);
        }

        [Fact]
        public void Source_LineThatIsNotAnAssignment_IsLoggedAndSkipped()
        {
            Config config = Load("rm -rf /\nDRB_LOG_COLOR=no\n");
            Assert.False(config.LogColor);
            Assert.Contains(GlobalConf + ": line 1: only variable assignments are supported", _err.ToString());
        }

        [Fact]
        public void Load_UsesTheEnvironmentVariables()
        {
            Environment.SetEnvironmentVariable("DRB_DATA", _data);
            try
            {
                File.WriteAllText(GlobalConf, "DRB_LOG_LABELS=0\n");
                Config config = Config.Load(_log);
                Assert.Equal(_data, config.Data);
                Assert.False(config.LogLabels);
            }
            finally
            {
                Environment.SetEnvironmentVariable("DRB_DATA", null);
            }
        }

        // -------------------- Defaults and ConfigGet --------------------

        [Fact]
        public void Defaults_MatchBash()
        {
            var config = new Config(_log, new Dictionary<string, string> { ["HOME"] = "/home/u" });
            Assert.Equal("/home/u/.config/DrBash", config.Data);
            Assert.Equal("/usr/local", config.Src);
            Assert.Equal("/usr/local/lib", config.Lib);
            Assert.Equal("/usr/local/env", config.Env);
            Assert.Equal("/usr/local/bin", config.Bin);
            Assert.True(config.LogColor);
        }

        [Fact]
        public void ConfigGet_WorksWithAndWithoutThePrefix()
        {
            _environment["DRB_LIB"] = "/x/lib";
            var config = new Config(_log, _environment);
            Assert.Equal("/x/lib", config.ConfigGet("LIB"));
            Assert.Equal("/x/lib", config.ConfigGet("DRB_LIB"));
            Assert.Equal("/x/lib", config.Lib);
        }

        [Fact]
        public void ConfigGet_EmptyValue_GivesTheDefault()
        {
            _environment["DRB_SRC"] = "";
            Assert.Equal("/usr/local", new Config(_log, _environment).ConfigGet("SRC"));
        }

        [Fact]
        public void ConfigGet_UnknownOrEmptyName_GivesAnEmptyString()
        {
            var config = new Config(_log, _environment);
            Assert.Equal("", config.ConfigGet("BOGUS"));
            Assert.Equal("", config.ConfigGet(""));
            Assert.Equal("", config.ConfigGet(null));
        }

        [Fact]
        public void LogBooleans_InvalidValue_IsNull()
        {
            Assert.Null(Load("DRB_LOG_COLOR=maybe\n").LogColor);
        }

        // -------------------- Version and edition --------------------

        [Fact]
        public void GetDrBashVersion_ShowsTheEdition()
        {
            _environment["DRB_EDITION"] = "Full";
            Assert.Equal("Dr. Bash " + Config.DrBashVersion + " (Full)", new Config(_log, _environment).GetDrBashVersion());
        }

        [Fact]
        public void GetDrBashEdition_WithoutDrbEdition_LooksForTheMediaModule()
        {
            _environment["DRB_SRC"] = _data;
            var config = new Config(_log, _environment);
            Assert.Equal("Lite", config.GetDrBashEdition());
            Assert.Equal("", config.GetDrBashModules());

            Directory.CreateDirectory(Path.Combine(_data, "media.shd"));
            Assert.Equal("Full", config.GetDrBashEdition());
            Assert.Equal("media", config.GetDrBashModules());
        }

        // -------------------- VariableExists and ValidateConfigValue --------------------

        [Fact]
        public void VariableExists_FindsSetVariables()
        {
            _environment["EMPTY"] = "";
            var config = new Config(_log, _environment);
            Assert.True(config.VariableExists("HOME"));
            Assert.True(config.VariableExists("EMPTY"));
            Assert.False(config.VariableExists("NOPE"));
            Assert.False(config.VariableExists(""));
            Assert.False(config.VariableExists(null));
        }

        [Theory]
        [InlineData("blah", null, true)]
        [InlineData("blah", "string", true)]
        [InlineData("true", "bool", true)]
        [InlineData("0", "bool", true)]
        [InlineData("no", "bool", true)]
        [InlineData("YES", "bool", true)]
        [InlineData("maybe", "bool", false)]
        [InlineData("-i fast loud", "params", true)]
        [InlineData("/a7/b6/jhgjh", "abs_path", true)]
        [InlineData("a7/b6/jhgjh", "abs_path", false)]
        [InlineData("/a7/b6/jhgjh", "rel_path", false)]
        [InlineData("a7/b6/jhgjh", "rel_path", true)]
        [InlineData("/a7/b6/jhgjh", "path", true)]
        [InlineData("a7/b6/jhgjh", "path", true)]
        [InlineData("", "path", false)]
        [InlineData("x", "bogus", false)]
        [InlineData("/a7/b6/jhgjh=https://myserver.edu/videos",
            @"@^(/[[:alnum:]_.-]+)+=([[:alpha:]]|\\\\[[:alnum:].-]+(\\[[:alnum:]_.-]+)*|https?://[[:alnum:].-]+(/[[:alnum:]_.-]+)*)$", true)]
        [InlineData(@"C:\temp=//server/share",
            @"@^(/[[:alnum:]_.-]+)+=([[:alpha:]]|\\\\[[:alnum:].-]+(\\[[:alnum:]_.-]+)*|https?://[[:alnum:].-]+(/[[:alnum:]_.-]+)*)$", false)]
        [InlineData("x", "@(", false)]
        public void ValidateConfigValue_ChecksTheType(string value, string? type, bool expected)
        {
            _environment["TESTVALUE"] = value;
            if (type != null)
                _environment["TESTVALUE_TYPE"] = type;
            Assert.Equal(expected, new Config(_log, _environment).ValidateConfigValue("TESTVALUE"));
        }

        [Fact]
        public void ValidateConfigValue_UnsetVariable_IsNotValid()
        {
            Assert.False(new Config(_log, _environment).ValidateConfigValue("NOPE"));
        }

        [Fact]
        public void ValidateConfigValue_Failure_IsLogged()
        {
            _environment["TESTVALUE"] = "x";
            _environment["TESTVALUE_TYPE"] = "abs_path";
            new Config(_log, _environment).ValidateConfigValue("TESTVALUE");
            Assert.Contains("Validation of config variable TESTVALUE failed!", _err.ToString());
        }

        // -------------------- ConfigEvalBool --------------------

        [Theory]
        [InlineData("true", true)]
        [InlineData("TRUE", true)]
        [InlineData("Yes", true)]
        [InlineData("1", true)]
        [InlineData("false", false)]
        [InlineData("FALSE", false)]
        [InlineData("No", false)]
        [InlineData("0", false)]
        [InlineData("maybe", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void ConfigEvalBool_ReadsBooleans(string? value, bool? expected)
        {
            Assert.Equal(expected, Config.ConfigEvalBool(value));
        }

        // -------------------- ConfigSet --------------------

        [Fact]
        public void ConfigSet_ReplacesAnExistingSetting_AndKeepsABackup()
        {
            Config config = Load("DRB_LOG_COLOR=yes\nDRB_LOG_TIMESTAMPS=no\n");

            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("LOG_COLOR", "no"));

            Assert.Equal("DRB_LOG_COLOR=no\nDRB_LOG_TIMESTAMPS=no\n", File.ReadAllText(GlobalConf));
            Assert.Equal("DRB_LOG_COLOR=yes\nDRB_LOG_TIMESTAMPS=no\n", File.ReadAllText(GlobalConf + ".bak"));
            Assert.Equal("no", config.ConfigGet("LOG_COLOR"));
        }

        [Fact]
        public void ConfigSet_ChangesAnExportLineInPlace()
        {
            Config config = Load("export DRB_LOG_COLOR=\"yes\"\nexport DRB_LOG_COLOR_X=1\n");
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("LOG_COLOR", "no"));
            Assert.Equal("export DRB_LOG_COLOR=no\nexport DRB_LOG_COLOR_X=1\n", File.ReadAllText(GlobalConf));
        }

        [Fact]
        public void ConfigSet_AppendsAKnownSettingThatIsMissingFromTheFile()
        {
            Config config = Load("DRB_LOG_COLOR=yes");
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("DRB_LOG_LABELS", "No"));
            // Fixed bug: Bash appended to the last line if the file did not end with a line break.
            Assert.Equal("DRB_LOG_COLOR=yes\nDRB_LOG_LABELS=No\n", File.ReadAllText(GlobalConf));
        }

        [Fact]
        public void ConfigSet_SameValue_DoesNotWrite()
        {
            Config config = Load("DRB_LOG_COLOR=yes\n");
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("LOG_COLOR", "yes"));
            Assert.False(File.Exists(GlobalConf + ".bak"));
        }

        [Fact]
        public void ConfigSet_SpecialCharactersSurviveARoundTrip()
        {
            Config config = Load("DRB_LOG_TIMESTAMPS=no\n");
            config.ConfigSet("LOG_TIMESTAMPS", "a b|c&d\\e");

            Config reloaded = Load(File.ReadAllText(GlobalConf));
            Assert.Equal("a b|c&d\\e", reloaded.ConfigGet("LOG_TIMESTAMPS"));
        }

        [Fact]
        public void ConfigSet_UnknownSetting_GivesUnknown()
        {
            Config config = Load();
            Assert.Equal(ConfigSetResult.Unknown, config.ConfigSet("LOG_BOGUS", "1"));
            Assert.Equal(ConfigSetResult.Unknown, config.ConfigSet("OTHER", "1"));
            Assert.False(config.VariableExists("DRB_LOG_BOGUS"));
        }

        [Fact]
        public void ConfigSet_ReadOnlySetting_GivesReadOnlyAndLeavesItAlone()
        {
            _environment["DRB_LIB"] = "/before";
            Config config = Load();
            Assert.Equal(ConfigSetResult.ReadOnly, config.ConfigSet("LIB", "/nowhere"));
            Assert.Equal("/before", config.Lib);
        }

        [Fact]
        public void ConfigSet_UnwritableFile_GivesFileError()
        {
            Config config = Load("DRB_LOG_COLOR=no\n");
            File.SetUnixFileMode(GlobalConf, UnixFileMode.UserRead);
            try
            {
                // root can write anyway.
                ConfigSetResult result = config.ConfigSet("LOG_COLOR", "yes");
                if (Environment.UserName != "root")
                    Assert.Equal(ConfigSetResult.FileError, result);
            }
            finally
            {
                File.SetUnixFileMode(GlobalConf, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }

        [Fact]
        public void ConfigSet_MissingNameOrValue_GivesMissing()
        {
            Config config = Load();
            Assert.Equal(ConfigSetResult.Missing, config.ConfigSet("LOG_COLOR", ""));
            Assert.Equal(ConfigSetResult.Missing, config.ConfigSet(null, "x"));
            Assert.Equal(ConfigSetResult.Missing, config.ConfigSet("", "x", temporary: true));
        }

        [Fact]
        public void ConfigSet_Temporary_DoesNotTouchTheFile()
        {
            Config config = Load("DRB_LOG_COLOR=no\n");
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("LOG_COLOR", "maybe", temporary: true));
            Assert.Equal("maybe", config.ConfigGet("LOG_COLOR"));
            Assert.Equal("DRB_LOG_COLOR=no\n", File.ReadAllText(GlobalConf));
        }

        [Fact]
        public void ConfigSet_Temporary_WorksOnReadOnlySettingsAndEmptyValues()
        {
            Config config = Load();
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("BIN", "/tmp/bin", temporary: true));
            Assert.Equal("/tmp/bin", config.Bin);
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("BIN", "", temporary: true));
            Assert.Equal("/usr/local/bin", config.Bin);
        }

        // -------------------- Module files --------------------

        [Fact]
        public void AddConfigFile_AddsTheFileAndTheDefaults()
        {
            Config config = Load();
            string mediaConf = Path.Combine(_data, "media.conf");
            File.WriteAllText(mediaConf, "");
            config.AddConfigFile("DRB_MEDIA", mediaConf, new Dictionary<string, string> { ["DRB_MEDIA_GROUP"] = "users" });

            Assert.Equal("users", config.ConfigGet("MEDIA_GROUP"));
            Assert.Equal(ConfigSetResult.Set, config.ConfigSet("MEDIA_GROUP", "video"));
            Assert.Equal("DRB_MEDIA_GROUP=video\n", File.ReadAllText(mediaConf));
            Assert.Equal(ConfigSetResult.Unknown, config.ConfigSet("MEDIA_BOGUS", "1"));
        }

        [Fact]
        public void GetConfigFile_FindsTheFileOfASetting()
        {
            Config config = Load();
            Assert.Equal(ConfigSetResult.Set, config.GetConfigFile("DRB_LOG_COLOR", out string? file));
            Assert.Equal(GlobalConf, file);
            Assert.Equal(ConfigSetResult.ReadOnly, config.GetConfigFile("DRB_MEDIA_LIB", out _));
            Assert.Equal(ConfigSetResult.Unknown, config.GetConfigFile("DRB_MEDIA_REPO", out _));
        }

        [Fact]
        public void CanRead_TellsIfAFileCanBeRead()
        {
            Load();
            Assert.True(Config.CanRead(GlobalConf));
            Assert.False(Config.CanRead(Path.Combine(_data, "nope")));
            Assert.False(Config.CanRead(_data));
        }
    }
}
