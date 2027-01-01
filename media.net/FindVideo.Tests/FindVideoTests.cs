using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using DrMedia.Lib;
using DrMedia.Lib.Video;
using Xunit;

namespace DrMedia.FindVideo.Tests
{
    // Expected/ holds the output of media.shd/findvideo.sh on Debian, for the same files (see CreateFiles). {ROOT} is the
    // media folder and {CWD} the current folder. Bash ran with piped input, so it was interactive and wrote no prompts; the
    // port writes its prompts to the terminal, so stdout is the same. Tests without an expected file check fixed bugs and
    // differences of the port (see CLAUDE.md, "findvideo port").
    public class FindVideoTests : IDisposable
    {
        private const string E = "\u001b";

        private static readonly string[] FileNames =
        {
            "The Lion, The Witch [fantasy].mp4", "Narnia/Prince Caspian [fantasy].mp4", "Narnia/sub/dawn treader [x].mkv",
            "Narnia/witch's lair.mp4", "other/Matrix 1 [scifi].mp4", "other/Matrix 2 [scifi].mp4", "other/matrix 3.mp4",
            "zebra.mp4", "Apple.mp4", "apple pie.mp4", "apple-pie.mp4", "applepie.mp4", "Apple pie.mp4", ".hidden witch.mp4",
            "_under.mp4", "a b c.mp4", "ab.mp4", "a.b.mp4", "Zed a.mp4", "éclair a.mp4", "10 a.mp4", "9 a.mp4",
        };

        private readonly string _dir = Path.Combine(Path.GetTempPath(), "drmedia-findvideo-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly FakeTerminal _terminal = new FakeTerminal();
        private readonly FakeProber _prober = new FakeProber();
        private readonly Dictionary<string, string> _environment;

        public FindVideoTests()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "data"));
            File.WriteAllText(Path.Combine(_dir, "data", "global.conf"), "");
            File.WriteAllText(Path.Combine(_dir, "data", "media-scripts.conf"), "");
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Cwd);
            _environment = new Dictionary<string, string>
            {
                ["HOME"] = Path.Combine(_dir, "home"),
                ["DRB_DATA"] = Path.Combine(_dir, "data"),
                ["DRB_MEDIA_REPO"] = Root,
                ["DRB_MEDIA_PLAYLISTS"] = Path.Combine(_dir, "playlists"),
            };
        }

        private string Root => Path.Combine(_dir, "root");

        private string Cwd => Path.Combine(_dir, "cwd");

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }

        // -------------------- Helpers --------------------

        private sealed class FakeTerminal : ITerminal
        {
            public Queue<string> Lines { get; } = new Queue<string>();
            public Queue<string> Keys { get; } = new Queue<string>();
            public List<string> Prompts { get; } = new List<string>();
            public List<string> Texts { get; } = new List<string>();
            public string Written { get; private set; } = string.Empty;

            public string? EditLine(string prompt, string text, IReadOnlyList<string> history)
            {
                Prompts.Add(prompt);
                Texts.Add(text);
                return Lines.Count > 0 ? Lines.Dequeue() : null;
            }

            public string? ReadLine(string prompt) => Lines.Count > 0 ? Lines.Dequeue() : null;

            public string? ReadKey() => Keys.Count > 0 ? Keys.Dequeue() : null;

            public void Write(string text)
            {
                Written += text;
            }
        }

        private sealed class FakeProber : IMediaProber
        {
            public Dictionary<string, MediaInfo> Infos { get; } = new Dictionary<string, MediaInfo>();

            public MediaInfo Probe(string path)
            {
                MediaInfo? info;
                if (Infos.TryGetValue(path, out info))
                    return info;
                throw new MediaToolException("no media");
            }
        }

        private void CreateFiles()
        {
            foreach (string name in FileNames)
            {
                string path = Path.Combine(Root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, string.Empty);
            }
            File.CreateSymbolicLink(Path.Combine(Root, "link witch.mp4"), "zebra.mp4");
        }

        private FindVideo NewProgram(bool redirected = false, TextWriter? output = null, TextWriter? error = null)
        {
            var log = new Logger(output ?? _out, error ?? _err);
            var config = new Config(log, _environment);
            config.SourceConfigFile();
            MediaConfig media = MediaConfig.Load(config, log);
            var program = new FindVideo(log, config, media, new Runner(log, config), _terminal, _prober, redirected, Cwd)
            {
                HasSudo = () => false,
                CanSudo = () => false,
                CanRun = command => false,
            };
            return program;
        }

        private int Run(params string[] args)
        {
            return NewProgram().Run(args);
        }

        private void Type(params string[] lines)
        {
            foreach (string line in lines)
                _terminal.Lines.Enqueue(line);
        }

        private string Expected(string name)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Expected", name));
            return text.Replace("{ROOT}", Root, StringComparison.Ordinal).Replace("{CWD}", Cwd, StringComparison.Ordinal);
        }

        private static string NoColor(string text)
        {
            return Regex.Replace(text, E + @"\[[0-9;]*m", string.Empty);
        }

        private static MediaInfo Info(string path, long size, double seconds, int width = 320, int height = 240)
        {
            var video = new VideoStreamInfo(0, "h264", width, height, new Rational(1, 1), new Rational(30, 1), null, 0);
            return new MediaInfo(path, size, seconds, video, null);
        }

        // -------------------- Searches, as Bash --------------------

        [Theory]
        [InlineData("search1")]
        [InlineData("search2")]
        [InlineData("search3")]
        [InlineData("search4")]
        [InlineData("search5")]
        [InlineData("search6")]
        [InlineData("search7")]
        [InlineData("search8")]
        [InlineData("search9")]
        public void Search_AsBash(string name)
        {
            CreateFiles();
            string term = Expected(name + "-args.txt").TrimEnd('\n');
            var both = new StringWriter { NewLine = "\n" };
            int status = NewProgram(false, both, both).Run(new[] { "-d=" + Root, "-I", term });
            Assert.Equal(NoColor(Expected(name + ".txt")), NoColor(both.ToString()));
            Assert.Equal(Expected(name + ".txt").Contains("No matches found", StringComparison.Ordinal) ? 1 : 0, status);
        }

        [Fact]
        public void Search_TwoTerms_AsBash()
        {
            CreateFiles();
            Assert.Equal(0, Run("-d=" + Root, "-I", "matrix", "scifi"));
            Assert.Equal(Expected("search-and.txt"), _out.ToString());
        }

        [Fact]
        public void Search_NotRecursive_AsBash()
        {
            // Bash: "Searching  in:" (two spaces; fixed).
            CreateFiles();
            Assert.Equal(0, Run("-d=" + Root, "-I", "-R", "a"));
            Assert.Equal(Expected("search-norecurse.txt").Replace("Searching  in:", "Searching in:", StringComparison.Ordinal), _out.ToString());
        }

        [Fact]
        public void Search_FullPath_AsBash()
        {
            CreateFiles();
            Assert.Equal(0, Run("-d=" + Root, "-I", "-f", "witch"));
            Assert.Equal(Expected("search-fullpath.txt"), _out.ToString());
        }

        [Fact]
        public void Search_SkipsLinksAndHiddenFilesAndFolders()
        {
            CreateFiles();
            Directory.CreateDirectory(Path.Combine(Root, ".trash", "sub"));
            File.WriteAllText(Path.Combine(Root, ".trash", "sub", "witch t.mp4"), string.Empty);
            File.WriteAllText(Path.Combine(Root, "Narnia", ".witch n.mp4"), string.Empty);
            Run("-d=" + Root, "-I", "witch");
            Assert.Equal(Root + "/Narnia/witch's lair.mp4\n" + Root + "/The Lion, The Witch [fantasy].mp4\n",
                _out.ToString().Substring(_out.ToString().IndexOf('\n') + 1));
        }

        [Fact]
        public void Search_HiddenSearchFolder_IsSearched()
        {
            // Only hidden names under the search folder are left out (Bash: find -mindepth 1).
            string hidden = Path.Combine(Root, ".x");
            Directory.CreateDirectory(hidden);
            File.WriteAllText(Path.Combine(hidden, "witch.mp4"), string.Empty);
            Run("-d=" + hidden, "-I", "witch");
            Assert.Contains(hidden + "/witch.mp4\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Search_InvalidPattern_IsAnError()
        {
            // Bash: grep wrote "grep: Unmatched ( or \(".
            CreateFiles();
            Assert.Equal(1, Run("-d=" + Root, "-I", "bad("));
            Assert.Contains("Invalid search pattern: bad(", _err.ToString(), StringComparison.Ordinal);
        }

        // -------------------- Interactive session, as Bash --------------------

        [Fact]
        public void Session_AsBash()
        {
            // Commands: r, f, x, s, f with a quoted term, u without and with a mapping, u to toggle, q.
            CreateFiles();
            foreach (string line in Expected("session1-in.txt").TrimEnd('\n').Split('\n'))
                Type(line);
            Assert.Equal(0, Run("-d=" + Root, "witch"));
            Assert.Equal(Expected("session1-out.txt"), _out.ToString());
            Assert.Equal(Expected("session1-err.txt"), NoColor(_err.ToString()));
            Assert.All(_terminal.Prompts, prompt => Assert.Equal("Enter a command, or h for help, or q to quit: ", prompt));
        }

        // -------------------- Help, as Bash --------------------

        [Fact]
        public void Help_AsBash()
        {
            // Bash: with APPNAME findvideo, and the tab-stop codes of "tabs 4" (the port sets them only on a terminal).
            Assert.Equal(0, NewProgram(redirected: true).Run(new[] { "-h", "witch" }));
            Assert.Equal(Expected("help-out.txt"), _out.ToString());
        }

        [Fact]
        public void PromptHelp_AsBash()
        {
            // Bash showed example 6 with single backslashes (Log halved them); the port shows what the user types.
            NewProgram(redirected: true).DisplayPromptHelp();
            Assert.Equal(Expected("prompthelp-out.txt"), _out.ToString());
        }

        [Fact]
        public void HelpCommand_WritesThePromptHelp()
        {
            Type("h", "q");
            NewProgram(redirected: false).Run(new[] { "-d=" + Root });
            Assert.Contains("== The Prompt (interactive mode) ==", _out.ToString(), StringComparison.Ordinal);
        }

        // -------------------- FormatRegex and sorting --------------------

        [Theory]
        [InlineData("abc", ".*abc.*")]
        [InlineData("^abc", ".*/abc.*")]
        [InlineData("abc$", ".*abc \\[.*")]
        [InlineData("^abc$", ".*/abc \\[.*")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void FormatRegex_AsBash(string? term, string expected)
        {
            Assert.Equal(expected, FindVideo.FormatRegex(term));
        }

        [Fact]
        public void SortCompare_AsGlibcSort()
        {
            // The order of sort in en_US.UTF-8 on Debian.
            string[] expected = { "10 a.mp4", "9 a.mp4", "a b c.mp4", "a.b.mp4", "ab.mp4", "Apple.mp4", "apple pie.mp4",
                "apple-pie.mp4", "applepie.mp4", "Apple pie.mp4", "éclair a.mp4", ".hidden witch.mp4", "_under.mp4", "zebra.mp4", "Zed a.mp4" };
            List<string> list = expected.Reverse().ToList();
            System.Globalization.CultureInfo saved = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("en-US");
                list.Sort(FindVideo.SortCompare);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = saved;
            }
            Assert.Equal(expected, list);
        }

        // -------------------- Command line --------------------

        [Fact]
        public void Sudo_RunsAsRoot()
        {
            FindVideo program = NewProgram();
            program.HasSudo = () => true;
            _terminal.Lines.Enqueue("x runParam");
            _terminal.Lines.Enqueue("q");
            program.Run(new[] { "-d=" + Root });
            Assert.StartsWith(Colors.ColorText("GREEN", "Running with elevated privileges") + "\n", _out.ToString(), StringComparison.Ordinal);
            Assert.Contains("declare -- runParam=\"-r\"", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Redirected_IsNotInteractive()
        {
            // Bash bug fixed: IsInteractive was called the wrong way round, so interactive mode never turned off.
            CreateFiles();
            FindVideo program = NewProgram(redirected: true);
            Assert.Equal(0, program.Run(new[] { "-d=" + Root, "-i", "zebra" }));
            Assert.False(program.Interactive);
            Assert.Empty(_terminal.Prompts);
            Assert.EndsWith(Root + "/zebra.mp4\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void NoMatch_FirstSearch_Exits1()
        {
            CreateFiles();
            Assert.Equal(1, Run("-d=" + Root, "nothing"));
            Assert.Empty(_terminal.Prompts);
            Assert.Contains("No matches found for case-insensitive search term(s): \"nothing\"", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void NoTerms_ShowsThePrompt()
        {
            Type("q");
            Assert.Equal(0, Run("-d=" + Root));
            Assert.Single(_terminal.Prompts);
        }

        [Fact]
        public void InvalidParameter_IsAWarning()
        {
            CreateFiles();
            Run("-d=" + Root, "-I", "-x", "zebra");
            Assert.Contains("Warning: Invalid parameter: -x\n", _out.ToString(), StringComparison.Ordinal);
            Assert.Contains("Searching recursively in: " + Root + "/\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void LoggingFlags_AreNotSearchTerms()
        {
            CreateFiles();
            FindVideo program = NewProgram();
            Type("q");
            program.Run(new[] { "-d=" + Root, "-q", "zebra" });
            Assert.Equal(new[] { "zebra" }, program.SearchTerms);
            Assert.Equal("\n", _out.ToString());   // As Bash: EditorLine writes its line break in quiet mode too.
        }

        [Theory]
        [InlineData("/")]
        [InlineData("//")]
        [InlineData("/tmp/..")]
        public void RootFolder_IsRefused(string folder)
        {
            Assert.Equal(1, Run("-d=" + folder, "x"));
            Assert.Contains("The search folder is /.", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void RootFolder_LinkToRoot_IsRefused()
        {
            string link = Path.Combine(_dir, "rootlink");
            File.CreateSymbolicLink(link, "/");
            Assert.Equal(1, Run("-d=" + link, "x"));
        }

        // The search folder (the owner, 2026-12-09): -d=PATH if given (an error if it does not exist); else the repository
        // if DRB_MEDIA_REPOSEARCH is true (a warning and the current folder if it does not exist); else the current folder.
        private FindVideo RunForRoot(params string[] args)
        {
            FindVideo program = NewProgram();
            Type("q");
            program.Run(args);
            return program;
        }

        [Fact]
        public void MediaRoot_RepoSearch_IsTheRepository()
        {
            Assert.Equal(Root + "/", RunForRoot().MediaRoot);
        }

        [Fact]
        public void MediaRoot_NoRepoSearch_IsTheCurrentFolder()
        {
            _environment["DRB_MEDIA_REPOSEARCH"] = "false";
            Assert.Equal(Cwd + "/", RunForRoot().MediaRoot);
        }

        [Fact]
        public void MediaRoot_RepoSearch_MissingRepository_WarnsAndUsesTheCurrentFolder()
        {
            string missing = Path.Combine(_dir, "none");
            _environment["DRB_MEDIA_REPO"] = missing;
            Assert.Equal(Cwd + "/", RunForRoot().MediaRoot);
            Assert.Contains("Warning: The media repository (DRB_MEDIA_REPO) does not exist: " + missing +
                ". Searching the current directory.\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void MediaRoot_RepoSearch_UnsetRepository_WarnsAndUsesTheCurrentFolder()
        {
            // Even if the default folder (~/Videos) exists: the default is not a configured repository.
            _environment.Remove("DRB_MEDIA_REPO");
            Directory.CreateDirectory(Path.Combine(_dir, "home", "Videos"));
            Assert.Equal(Cwd + "/", RunForRoot().MediaRoot);
            Assert.Contains("Warning: DRB_MEDIA_REPO is not set. Searching the current directory.\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void MediaRoot_RepoSearchUnset_IsTrue()
        {
            Assert.False(_environment.ContainsKey("DRB_MEDIA_REPOSEARCH"));
            Assert.Equal(Root + "/", RunForRoot().MediaRoot);
        }

        [Fact]
        public void MediaRoot_RepoSearchFromTheConfigFile()
        {
            File.WriteAllText(Path.Combine(_dir, "data", "media-scripts.conf"), "DRB_MEDIA_REPOSEARCH=false\n");
            Assert.Equal(Cwd + "/", RunForRoot().MediaRoot);
        }

        [Fact]
        public void MediaRoot_D_OverridesTheRepository()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "other"));
            Assert.Equal(Path.Combine(_dir, "other") + "/", RunForRoot("-d=" + Path.Combine(_dir, "other")).MediaRoot);
        }

        [Fact]
        public void MediaRoot_DDot_IsTheCurrentFolder()
        {
            Assert.Equal(Cwd + "/", RunForRoot("-d=.").MediaRoot);
        }

        [Fact]
        public void MediaRoot_DRelative_IsFromTheCurrentFolder()
        {
            Directory.CreateDirectory(Path.Combine(Cwd, "sub"));
            Assert.Equal("sub/", RunForRoot("-d=sub").MediaRoot);
        }

        [Fact]
        public void MediaRoot_DMissing_IsAnError()
        {
            Assert.Equal(1, Run("-d=" + Path.Combine(_dir, "none"), "a"));
            Assert.Contains("The search folder does not exist: " + Path.Combine(_dir, "none") + "\n", NoColor(_err.ToString()), StringComparison.Ordinal);
            Assert.Empty(_terminal.Prompts);
        }

        [Fact]
        public void History_HasTheSearchWithSpaces()
        {
            // Bash bug fixed: printf "%q" without a space joined the terms ("s narniawitch").
            CreateFiles();
            FindVideo program = NewProgram();
            Type("q");
            program.Run(new[] { "-d=" + Root, "matrix", "1 [scifi]" });
            Assert.Equal("s matrix '1 [scifi]'", program.Input.History[0]);
        }

        // -------------------- The prompt --------------------

        [Fact]
        public void EndOfInput_Quits()
        {
            // Bash read the empty input again and again.
            CreateFiles();
            Assert.Equal(0, Run("-d=" + Root, "zebra"));
            Assert.Single(_terminal.Prompts);
        }

        [Fact]
        public void Action_IsTheFirstLetter_AnyCase()
        {
            CreateFiles();
            Type("X searchSubs", "quit");
            Run("-d=" + Root, "zebra");
            Assert.Contains("declare -i searchSubs=\"1\"", _out.ToString(), StringComparison.Ordinal);
            Assert.Equal(2, _terminal.Prompts.Count);
        }

        [Fact]
        public void InvalidAction_WritesTheHelp()
        {
            CreateFiles();
            Type("z", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Invalid action: z", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("== The Prompt (interactive mode) ==", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void UnreadableCommand_IsAnError()
        {
            CreateFiles();
            Type("f 'abc", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Cannot read the command:", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Parameters_ExpandVariables()
        {
            // As Bash eval: $NAME is expanded.
            CreateFiles();
            _environment["TERM_X"] = "lion";
            FindVideo program = NewProgram();
            Type("f $TERM_X", "q");
            program.Run(new[] { "-d=" + Root, "witch" });
            Assert.Equal(new[] { "witch", "lion" }, program.SearchTerms);
        }

        [Fact]
        public void Filter_ToNothing_ShowsThePromptAgain()
        {
            // Bash bug fixed: the program hung in a loop without a prompt.
            CreateFiles();
            Type("f zzz", "x SEARCHTERMS", "q");
            Assert.Equal(0, Run("-d=" + Root, "witch"));
            Assert.Contains("It looks like we filtered out all of the results!", _out.ToString(), StringComparison.Ordinal);
            Assert.Contains("No matches found for case-insensitive search term(s): \"witch\" AND \"zzz\"", _err.ToString(), StringComparison.Ordinal);
            Assert.Equal(3, _terminal.Prompts.Count);
        }

        [Fact]
        public void Filter_PartOfAnEarlierTerm_IsAdded()
        {
            // Bash bug fixed: "ar" was not added after "narnia", because the test was a substring test.
            CreateFiles();
            FindVideo program = NewProgram();
            Type("f ar", "f ar", "q");
            program.Run(new[] { "-d=" + Root, "narnia" });
            Assert.Equal(new[] { "narnia", "ar" }, program.SearchTerms);
        }

        [Fact]
        public void Filter_NoParameter_IsAnError()
        {
            CreateFiles();
            Type("f", "s", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("No filter parameters supplied", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("No search parameter supplied", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Filter_IsTextNotRegex_AndOnlyTheFileName()
        {
            CreateFiles();
            FindVideo program = NewProgram();
            Type("f other", "q");
            program.Run(new[] { "-d=" + Root, "matrix" });
            Assert.Empty(program.Videos);

            var program2 = NewProgram();
            Type("f .", "q");
            program2.Run(new[] { "-d=" + Root, "matrix" });
            Assert.Equal(3, program2.Videos.Count);
        }

        // -------------------- x --------------------

        [Fact]
        public void X_SetsAndShowsVariables_AsBash()
        {
            // Bash output of the same commands (see CLAUDE.md, "findvideo port").
            CreateFiles();
            Type("x SEARCHTERMS a \"b c\"", "x SEARCHTERMS z", "x searchSubs abc", "x menuMode", "x DISPLAY_FULL_PATH",
                "x MEDIA_ROOT", "x nosuch", "q");
            Run("-d=" + Root, "zebra");
            string output = _out.ToString();
            Assert.Contains("declare -a SEARCHTERMS=([0]=\"a\" [1]=\"b c\")\n", output, StringComparison.Ordinal);
            Assert.Contains("declare -a SEARCHTERMS=([0]=\"z\" [1]=\"b c\")\n", output, StringComparison.Ordinal);
            Assert.Contains("declare -i searchSubs=\"0\"\n", output, StringComparison.Ordinal);
            Assert.Contains("declare -i menuMode=\"1\"\n", output, StringComparison.Ordinal);
            Assert.Contains("declare -i DISPLAY_FULL_PATH=\"0\"\n", output, StringComparison.Ordinal);
            Assert.Contains("declare -- MEDIA_ROOT=\"" + Root + "/\"\n", output, StringComparison.Ordinal);
            Assert.Contains("declare: nosuch: not found", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void X_Debug_SetsVerboseToo()
        {
            CreateFiles();
            Type("x DEBUG 1", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("declare -- DEBUG=\"1\"\ndeclare -- VERBOSE=\"1\"\n", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void X_All_ListsTheVariablesByName()
        {
            CreateFiles();
            Type("x", "q");
            Run("-d=" + Root, "zebra");
            string output = _out.ToString();
            int a = output.IndexOf("declare -- DEBUG=", StringComparison.Ordinal);
            int b = output.IndexOf("declare -a SEARCHTERMS=([0]=\"zebra\")", StringComparison.Ordinal);
            int c = output.IndexOf("declare -a videos=([0]=\"" + Root + "/zebra.mp4\")", StringComparison.Ordinal);
            Assert.True(a >= 0 && b > a && c > b);
        }

        [Fact]
        public void X_Quote_EscapesAsDeclare()
        {
            CreateFiles();
            Type("x MEDIA_ROOT 'a\"b$c\\d'", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("declare -- MEDIA_ROOT=\"a\\\"b\\$c\\\\d\"", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void X_ArrayIntoScalar_IsAnError()
        {
            CreateFiles();
            Type("x MEDIA_ROOT a b", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("MEDIA_ROOT is not an array.", _err.ToString(), StringComparison.Ordinal);
        }

        // -------------------- p and o --------------------

        private void AddClips()
        {
            Directory.CreateDirectory(Root);
            foreach (string name in new[] { "clip-a.mp4", "clip-b.mp4", "clip-c.mp4", "clip-d.mp4" })
                File.WriteAllText(Path.Combine(Root, name), string.Empty);
            _prober.Infos[Path.Combine(Root, "clip-a.mp4")] = Info(Path.Combine(Root, "clip-a.mp4"), 6380, 45.12);
            _prober.Infos[Path.Combine(Root, "clip-b.mp4")] = Info(Path.Combine(Root, "clip-b.mp4"), 6380, 45.9);
            _prober.Infos[Path.Combine(Root, "clip-c.mp4")] = Info(Path.Combine(Root, "clip-c.mp4"), 6300, 45.5);
            _prober.Infos[Path.Combine(Root, "clip-d.mp4")] = Info(Path.Combine(Root, "clip-d.mp4"), 42393, 303.4, 1920, 1080);
        }

        private static string Colored(int color, int style, string text)
        {
            return Colors.ColorTextCSB(color, style, 0, text);
        }

        [Fact]
        public void P_GroupsByDuration_AsBash()
        {
            // As findvideo.sh: an empty first group (blank line, red skipped), then green and yellow groups; the same duration
            // in italics (3), the same duration and size underlined (4). Sizes are compared in bytes (Bash: mediainfo text).
            AddClips();
            Type("p", "q");
            Run("-d=" + Root, "clip");
            string expected = "\n\n" +
                Colored(32, 0, "2) clip-c.mp4\n\t6 KB | 45 s 500 ms | 320 x 240 (240p)\n") +
                Colored(32, 3, "0) clip-a.mp4\n\t6 KB | 45 s 120 ms | 320 x 240 (240p)\n") +
                Colored(32, 4, "1) clip-b.mp4\n\t6 KB | 45 s 900 ms | 320 x 240 (240p)\n") + "\n" +
                Colored(33, 0, "3) clip-d.mp4\n\t41 KB | 5 min 3 s | 1920 x 1080 (1080p)\n") + "\n\n";
            string output = _out.ToString();
            Assert.EndsWith(expected, output, StringComparison.Ordinal);
        }

        [Fact]
        public void P_Indices_OnlyThoseFiles()
        {
            AddClips();
            Type("p 3 1", "q");
            Run("-d=" + Root, "clip");
            string output = _out.ToString();
            Assert.Contains("1) clip-b.mp4", output, StringComparison.Ordinal);
            Assert.Contains("3) clip-d.mp4", output, StringComparison.Ordinal);
            Assert.DoesNotContain("0) clip-a.mp4\n\t", output, StringComparison.Ordinal);
        }

        [Fact]
        public void P_InvalidIndex_IsAnError()
        {
            // Bash bug fixed: an index out of range gave an empty file name, and text gave result 0.
            AddClips();
            Type("p 9 x -1 1", "q");
            Run("-d=" + Root, "clip");
            Assert.Contains("Invalid result number: 9", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("Invalid result number: x", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("Invalid result number: -1", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("1) clip-b.mp4", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void P_NotMedia_IsAnError()
        {
            CreateFiles();
            Type("p", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Failed to get media info for: " + Root + "/zebra.mp4", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void P_NotCompact_WritesTheTable()
        {
            _environment["DRB_MEDIA_COMPACT"] = "false";
            AddClips();
            Type("p 3", "q");
            Run("-d=" + Root, "clip");
            // 303 seconds: the empty first group takes red (as Bash).
            Assert.Contains(Colored(32, 0, "3) clip-d.mp4\n        Size      41 KB\n        Duration  5 min 3 s\n" +
                "        Height    1,080 pixels\n        Width     1,920 pixels\n"), _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void P_FirstFileIsNotItalic()
        {
            // Bash compared the first file with a duration of 0, so a clip shorter than 1 second was in italics.
            Directory.CreateDirectory(Root);
            string file = Path.Combine(Root, "tiny.mp4");
            File.WriteAllText(file, string.Empty);
            _prober.Infos[file] = Info(file, 10, 0.5);
            Type("p", "q");
            Run("-d=" + Root, "tiny");
            Assert.Contains(Colored(31, 0, "0) tiny.mp4\n\t10B | 500 ms | 320 x 240 (240p)\n"), _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void O_OnlyGroups()
        {
            AddClips();
            Type("o", "q");
            Run("-d=" + Root, "clip");
            string output = _out.ToString();
            // The empty first group is not written and takes no color.
            Assert.Contains(Colored(31, 0, "2) clip-c.mp4\n\t6 KB | 45 s 500 ms | 320 x 240 (240p)\n"), output, StringComparison.Ordinal);
            Assert.DoesNotContain("3) clip-d.mp4\n\t", output, StringComparison.Ordinal);
        }

        [Fact]
        public void O_NoGroups_SaysSo()
        {
            AddClips();
            Type("o 0 3", "q");
            Run("-d=" + Root, "clip");
            Assert.Contains("No duplicates found.", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void O_NeedsTwoFiles()
        {
            AddClips();
            Type("o 1", "q");
            Run("-d=" + Root, "clip");
            Assert.Contains("Cannot show pairs of results with only one result!", _err.ToString(), StringComparison.Ordinal);
        }

        // -------------------- d, e, a, n, w --------------------

        [Fact]
        public void D_AnswerNo_KeepsTheFile()
        {
            CreateFiles();
            _terminal.Keys.Enqueue("n");
            Type("d 0", "q");
            Run("-d=" + Root, "zebra");
            Assert.True(File.Exists(Path.Combine(Root, "zebra.mp4")));
            Assert.Equal("Are you sure that you want to delete \"zebra.mp4\" (this action might be irreversible) (Y/n)? ", _terminal.Written);
        }

        [Fact]
        public void D_Yes_DeletesWithRm_AndShowsTheName()
        {
            // Bash bug fixed: the name was formatted after the delete, so the message was " deleted".
            CreateFiles();
            _terminal.Keys.Enqueue("y");
            Type("d", "q");
            FindVideo program = NewProgram();
            program.Run(new[] { "-d=" + Root, "zebra" });
            Assert.False(File.Exists(Path.Combine(Root, "zebra.mp4")));
            string output = NoColor(_out.ToString());
            Assert.Contains("\nNo trash configured. Deleting zebra.mp4 permanently...\nzebra.mp4 deleted\n", output, StringComparison.Ordinal);
            Assert.Empty(program.Videos);
        }

        [Fact]
        public void D_EnterIsYes()
        {
            CreateFiles();
            _terminal.Keys.Enqueue(string.Empty);
            Type("d 0", "q");
            Run("-d=" + Root, "zebra");
            Assert.False(File.Exists(Path.Combine(Root, "zebra.mp4")));
        }

        [Fact]
        public void E_RenamesTheFile()
        {
            CreateFiles();
            Type("e 0", "striped horse", "q");
            FindVideo program = NewProgram();
            program.Run(new[] { "-d=" + Root, "zebra" });
            Assert.Equal("zebra", _terminal.Texts[1]);
            Assert.True(File.Exists(Path.Combine(Root, "striped horse.mp4")));
            Assert.False(File.Exists(Path.Combine(Root, "zebra.mp4")));
        }

        [Fact]
        public void A_CopiesTheResults()
        {
            CreateFiles();
            string target = Path.Combine(_dir, "archive");
            Type("a " + target, "q");
            Run("-d=" + Root, "matrix");
            Assert.True(File.Exists(Path.Combine(target, "Matrix 1 [scifi].mp4")));
            Assert.True(File.Exists(Path.Combine(target, "matrix 3.mp4")));
            Assert.Contains("Search results have been archived to " + target, _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void A_DefaultIsTheRepositoryAndTheTerms()
        {
            CreateFiles();
            Type("a", "q");
            Run("-d=" + Root, "matrix", "scifi");
            Assert.True(File.Exists(Path.Combine(Root, "matrix scifi", "Matrix 1 [scifi].mp4")));
        }

        [Fact]
        public void N_WithoutResults_DoesNotRunTheScript()
        {
            // Without files, media-fixname would process the current directory.
            CreateFiles();
            FindVideo program = NewProgram();
            program.CanRun = command => true;
            Type("n 99", "q");
            program.Run(new[] { "-d=" + Root, "zebra" });
            Assert.Contains("There are no results to normalize.", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void N_WithoutTheScripts_IsAnError()
        {
            CreateFiles();
            Type("n", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Dr. Bash is not installed correctly.", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void W_NeedsSudo()
        {
            CreateFiles();
            Type("w", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Resetting file permissions requires sudo access!", _err.ToString(), StringComparison.Ordinal);
        }

        // -------------------- l and u --------------------

        [Fact]
        public void L_CreatesAPlaylist_WithAUrlMapping()
        {
            CreateFiles();
            Type("l \"My List\" " + Root + "/=https://myserver/videos/", "q");
            Run("-d=" + Root, "matrix");
            string file = Path.Combine(_dir, "playlists", "My List.m3u8");
            Assert.Contains("Drive mapping saved for this session.", _out.ToString(), StringComparison.Ordinal);
            Assert.Contains("Playlist created: " + file, _out.ToString(), StringComparison.Ordinal);
            Assert.EndsWith("https://myserver/videos/other/matrix 3.mp4\r\n", File.ReadAllText(file), StringComparison.Ordinal);
        }

        [Fact]
        public void L_DefaultTitle_IsTheTerms()
        {
            CreateFiles();
            _environment["DRB_MEDIA_MAP"] = Root + "=https://myserver/videos";
            Type("l", "q");
            Run("-d=" + Root, "matrix", "scifi");
            Assert.True(File.Exists(Path.Combine(_dir, "playlists", "matrix-scifi.m3u8")));
            Assert.DoesNotContain("Drive mapping saved", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void L_Workstation_UsesLocalPaths()
        {
            CreateFiles();
            _environment["DRB_MEDIA_SETUP"] = "workstation";
            Type("l", "q");
            Run("-d=" + Root, "matrix");
            string text = File.ReadAllText(Path.Combine(_dir, "playlists", "matrix.m3u8"));
            Assert.StartsWith("#EXTM3U\n" + Root + "/", text, StringComparison.Ordinal);
            Assert.EndsWith(Root + "/other/matrix 3.mp4\n", text, StringComparison.Ordinal);
        }

        [Fact]
        public void L_Both_MakesTwoPlaylists()
        {
            CreateFiles();
            _environment["DRB_MEDIA_SETUP"] = "both";
            _environment["DRB_MEDIA_MAP"] = Root + "=https://myserver/videos";
            Type("l", "q");
            Run("-d=" + Root, "matrix");
            Assert.EndsWith(Root + "/other/matrix 3.mp4\n", File.ReadAllText(Path.Combine(_dir, "playlists", "matrix.local.m3u8")), StringComparison.Ordinal);
            Assert.EndsWith("https://myserver/videos/other/matrix 3.mp4\r\n", File.ReadAllText(Path.Combine(_dir, "playlists", "matrix.m3u8")), StringComparison.Ordinal);
        }

        [Fact]
        public void L_Workstation_WithAMapping_IsForAnotherComputer()
        {
            CreateFiles();
            _environment["DRB_MEDIA_SETUP"] = "workstation";
            Type("l x " + Root + "=https://myserver/videos", "q");
            Run("-d=" + Root, "matrix");
            Assert.Contains("https://myserver/videos/", File.ReadAllText(Path.Combine(_dir, "playlists", "x.m3u8")), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("v", "findvideo.m3u8")]
        [InlineData("v 0", ".mp4")]
        public void V_StartsThePlayer(string command, string played)
        {
            CreateFiles();
            string player = Path.Combine(_dir, "player");
            File.WriteAllText(player, "#!/bin/bash\necho \"$@\" > \"$0.tmp\"; mv \"$0.tmp\" \"$0.log\"\n");
            File.SetUnixFileMode(player, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            _environment["DISPLAY"] = ":9";
            _environment["XDG_RUNTIME_DIR"] = _dir;
            _environment["DRB_MEDIA_PLAYER"] = player + " --fs";
            Type(command, "q");
            Run("-d=" + Root, "matrix");
            for (int i = 0; i < 50 && !File.Exists(player + ".log"); i++)
                System.Threading.Thread.Sleep(100);
            string log = File.ReadAllText(player + ".log").Trim();
            Assert.StartsWith("--fs /", log, StringComparison.Ordinal);
            Assert.EndsWith(played, log, StringComparison.Ordinal);
        }

        [Fact]
        public void V_NeedsAScreenAndAPlayer()
        {
            CreateFiles();
            Type("v", "q");
            Run("-d=" + Root, "matrix");
            Assert.Contains("There's no screen here", _err.ToString(), StringComparison.Ordinal);

            _environment["DISPLAY"] = ":9";
            _environment["DRB_MEDIA_PLAYER"] = "no-such-player";
            Type("v", "q");
            Run("-d=" + Root, "matrix");
            Assert.Contains("no-such-player is not installed", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void L_BadMapping_IsAnError()
        {
            CreateFiles();
            Type("l x a=b=c", "q");
            Run("-d=" + Root, "matrix");
            Assert.Contains("Playlist drive mapping specified improperly.", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void L_Help()
        {
            CreateFiles();
            Type("l ?", "q");
            Run("-d=" + Root, "matrix");
            Assert.Contains("PlayList Help:", _out.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void U_BadMapping_IsAnError()
        {
            CreateFiles();
            Type("u nomapping", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("Path mapping specified improperly: nomapping", _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void U_MappingThatDoesNotCover_ShowsTheError()
        {
            CreateFiles();
            Type("u /elsewhere=https://x/", "q");
            Run("-d=" + Root, "zebra");
            Assert.Contains("0) Error: Configured media file mapping cannot resolve media file path\n", _out.ToString(), StringComparison.Ordinal);
        }
    }
}
