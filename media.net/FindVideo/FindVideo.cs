using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using DrMedia.Lib;
using DrMedia.Lib.Video;

namespace DrMedia.FindVideo
{
    /// <summary>
    /// Finds video files by name, and runs actions on the results at a prompt. Port of media.shd/findvideo.sh.
    /// </summary>
    /// <remarks>
    /// <para>The Bash globals are fields; the x command shows and sets them by their Bash names.</para>
    /// <para>Bash bugs fixed (see CLAUDE.md, "findvideo port"): a filter that left no results hung the program; a term that
    /// was part of an earlier term was not added; the search terms went into the history without spaces; interactive mode
    /// did not turn off when the output was piped; the delete messages lost the file name; Ctrl+D at the prompt looped.</para>
    /// </remarks>
    public sealed class FindVideo
    {
        /// <summary>The name of the program. Bash: APPNAME.</summary>
        public const string AppName = "findvideo.net";

        private const string MenuPrompt = "Enter a command, or h for help, or q to quit: ";

        private readonly Logger _log;
        private readonly Config _config;
        private readonly MediaConfig _media;
        private readonly Runner _runner;
        private readonly Input _input;
        private readonly MediaProps _props;
        private readonly Playlist _playlist;
        private readonly IMediaProber _prober;
        private readonly bool _outputRedirected;
        private readonly string _workingDirectory;
        private readonly Dictionary<string, Variable> _variables;

        // The Bash globals.
        private readonly List<string> _searchTerms = new List<string>();   // SEARCHTERMS: what you're looking for
        private bool _interactive = true;                                   // interactive
        private RunMode _runParam = RunMode.User;                           // runParam: -u (User) or -r (Root)
        private bool _searchSubs = true;                                    // searchSubs: look in subdirectories too
        private bool _displayUrls;                                          // displayURLs: show client paths
        private readonly List<string> _videos = new List<string>();         // videos: the results
        private bool _refreshResults = true;                                // refreshResults: (re)run the search
        private bool _displayResults = true;                                // displayResults: (re)display the results
        private bool _showMenu = true;                                      // showMenu: show the prompt
        private int _menuMode;                                              // menuMode: 0 until the prompt is shown
        private bool _quit;                                                 // quit

        /// <summary>Creates the program.</summary>
        /// <param name="log">The logger.</param>
        /// <param name="config">The configuration.</param>
        /// <param name="media">The media configuration.</param>
        /// <param name="runner">The runner.</param>
        /// <param name="terminal">The terminal for the prompts.</param>
        /// <param name="prober">Reads the media properties (p and o).</param>
        /// <param name="outputRedirected">The standard output is a file or a pipe: interactive mode is off.</param>
        /// <param name="workingDirectory">The current directory, for -d=. (Bash: $PWD).</param>
        public FindVideo(Logger log, Config config, MediaConfig media, Runner runner, ITerminal terminal, IMediaProber prober,
            bool outputRedirected, string workingDirectory)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _media = media ?? throw new ArgumentNullException(nameof(media));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _prober = prober ?? throw new ArgumentNullException(nameof(prober));
            _outputRedirected = outputRedirected;
            _workingDirectory = workingDirectory ?? throw new ArgumentNullException(nameof(workingDirectory));
            _input = new Input(log, runner, terminal ?? throw new ArgumentNullException(nameof(terminal)));
            _props = new MediaProps(log, media, runner, prober);
            _playlist = new Playlist(log, config, runner, _input);
            _variables = CreateVariables();
            CanRun = command => _runner.CanRun(command);
        }

        /// <summary>Tells if the user is in the group sudo or root. Bash: HasSudo. Tests replace it.</summary>
        internal Func<bool> HasSudo { get; set; } = General.HasSudo;

        /// <summary>Tells if the user can use sudo. Bash: CanSudo. Tests replace it.</summary>
        internal Func<bool> CanSudo { get; set; } = General.CanSudo;

        /// <summary>Tells if a command can be run (trashcan, trash, media-fixname). Bash: CanRun. Tests replace it.</summary>
        internal Func<string, bool> CanRun { get; set; }

        /// <summary>The playlist functions (tests set their options).</summary>
        internal Playlist Playlist => _playlist;

        /// <summary>The input functions (tests read the history).</summary>
        internal Input Input => _input;

        /// <summary>The search terms. Bash: SEARCHTERMS.</summary>
        internal IReadOnlyList<string> SearchTerms => _searchTerms;

        /// <summary>The results. Bash: videos.</summary>
        internal IReadOnlyList<string> Videos => _videos;

        /// <summary>The media directory that is searched. Bash: MEDIA_ROOT.</summary>
        internal string MediaRoot => _props.MediaRoot;

        /// <summary>Interactive mode. Bash: interactive.</summary>
        internal bool Interactive => _interactive;

        /// <summary>Runs findvideo.net.</summary>
        /// <param name="args">The command-line arguments.</param>
        /// <returns>The exit status.</returns>
        public static int Main(string[] args)
        {
            Logger log = Logger.ForConsole(AppName);
            try
            {
                Config config = Config.Load(log);
                MediaConfig media = MediaConfig.Load(config, log);
                var runner = new Runner(log, config);
                var program = new FindVideo(log, config, media, runner, new ConsoleTerminal(),
                    new FfprobeMediaProber(new FfmpegTools()), Console.IsOutputRedirected, Directory.GetCurrentDirectory());
                return program.Run(args);
            }
            catch (ConfigException)
            {
                return 1;
            }
            catch (RequireException ex)
            {
                return ex.ExitCode;
            }
        }

        /// <summary>Runs the program: parses the arguments, then shows the results, and the prompt in interactive mode. Bash: the main code.</summary>
        /// <param name="args">The command-line arguments.</param>
        /// <returns>The exit status: 0, or 1 if the first search finds nothing or the search folder is /.</returns>
        /// <exception cref="RequireException">A package is missing and cannot be installed. The program must exit with its status.</exception>
        public int Run(IReadOnlyList<string> args)
        {
            if (args == null)
                throw new ArgumentNullException(nameof(args));

            _log.ParseCli(args);
            _input.InitHistory();

            int? exit = ParseCli(args);
            if (exit.HasValue)
                return exit.Value;

            if (!_interactive)
                return DisplayResults() ? 0 : 1;
            return InteractiveLoop();
        }

        // -------------------- Help --------------------

        /// <summary>Writes the help for the command line. Bash: PrintHelp.</summary>
        public void PrintHelp()
        {
            SetTabs();
            _log.Log("Finds all video files in the current directory tree that match the supplied regular expression.");
            _log.Log("Additional actions are available in interactive mode (default if output not redirected).");
            _log.Log("This command plays nice with output redirection. So don't be afraid to redirect the output.");
            _log.Log();
            _log.LogTable(Logger.Header("Usage:") + "\t" + AppName + " [FLAGS] [OPTIONS] PATTERN...\n" +
                "  \t" + AppName + " -h");
            _log.Log();
            _log.LogHeader("FLAGS:");
            _log.LogTable("\t-f\tDisplay the full path to media files in search results.\n" +
                "  \t-F\tDo not display the path to the media directory in search results. (default)\n" +
                "  \t-h\tDisplay this help text.\n" +
                "  \t-i\tRun in interactive mode (default).\n" +
                "  \t-I\tDo not run in interactive mode (just print results and exit).\n" +
                "  \t-r\tSearch in subdirectories (default).\n" +
                "  \t-R\tDo not search subdirectories.\n" +
                "  " + Logger.LogParamsHelp());
            _log.Log();
            _log.LogHeader("OPTIONS:");
            _log.LogTable("\t-d=PATH\tThe directory in which to conduct the search (default = " + _workingDirectory + ").");
            _log.Log();
            _log.LogHeader("Required Parameters:");
            DisplayPatternHelp();
            _log.Log();
            _log.LogHeader("Environment Variables:");
            _log.LogTable("\tDRB_MEDIA_REPOSEARCH\ttrue or unset = Always search the configured repository directory regardless of where the command is invoked.\n" +
                "  \t\tfalse = Search in the current directory.\n" +
                "  \t\tIf DRB_MEDIA_REPO is not set or does not exist, the current directory is searched (with a warning).\n" +
                "  \t\tNote: The -d flag will override this setting.\n" +
                "  \tDRB_MEDIA_REPO\tThe path to the repository, if DRB_MEDIA_REPOSEARCH=true\n" +
                "  \tDRB_MEDIA_PLAYLISTS\tThe path to a writeable directory where playlists will be saved.");
            _log.Log();
            _log.LogHeader("Notes:");
            _log.LogTable("\t1.\tIf you have sudo privileges, then all file operations will be executed as root.\n" +
                "  \t\t  When this is the case, the message \"Running with elevated privileges\" is displayed in green.\n" +
                "  \t\t  If this behavior is not desired, then run this script as a less privileged user.\n" +
                "  \t2.\tIf the output of this script is redirected anywhere (e.g " + AppName + " > media.txt) or if you source this script from another, \n" +
                "  \t\t  then interactive mode is disabled even if you specify the -i command-line option. \n" +
                "  \t\t  The output format is also stripped down for easy piping. You're welcome!");
            _log.Log();
            _log.LogHeader("Command Examples:");
            _log.Log("\tSearches that will find \"The Chronicles of Narnia: The Lion, The Witch, And The Wardrobe.mp4\":");
            _log.Log("\t* " + AppName + " \".*narnia.*witch.*wardrobe\"");
            _log.Log("\t* " + AppName + " \"the lion\"");
            _log.Log("\t* " + AppName + " narnia wardrobe witch");
        }

        /// <summary>Writes the help for the prompt. Bash: DisplayPromptHelp.</summary>
        /// <remarks>Example 6 shows the doubled backslashes that the user types. Bash wrote it with Log, which halved them.</remarks>
        public void DisplayPromptHelp()
        {
            SetTabs();
            _log.Log();
            _log.LogHeader("== The Prompt (interactive mode) ==");
            _log.Log("\tThe prompt is where you run actions against a result set.");
            _log.Log("\tActions consist of a letter designation followed by one or more parameters as described below.");
            _log.Log();
            _log.LogHeader("Conventions:");
            _log.LogTable("\tlower-case\tLiteral value.\n" +
                "  \tUPPER-CASE\tA parameter type as defined below.\n" +
                "  \t#...\tA list of search result identifiers separated by spaces (e.g. 1 2 3 4).\n" +
                "  \t[PARAM]\tPARAM is optional.\n" +
                "  \t'quotes'\tAny value containing spaces must be quoted.");
            _log.Log();
            _log.LogHeader("Actions:");
            _log.LogTable("\ta [PATH]\tCreate an archive of the result set at location PATH.\n" +
                "  \t\tPATH must be an absolute POSIX path on the server. If no directory exists at that location, one will be created.\n" +
                "  \t\tIf not specified, defaults to $DRB_MEDIA_REPO\\<search terms>\n" +
                "  \td #...\tDelete the file(s). Prompts for confirmation on each one.\n" +
                "  \t\tNote: Will attempt to use trashcan (script) then the trash (command) before resorting to /bin/rm.\n" +
                "  \te\tEdit all dem sumbitches!\n" +
                "  \te #...\tEdit the name of one or more files.\n" +
                "  \tf PATTERN\tFilter the current results to only those also matching PATTERN.\n" +
                "  \t\t(It's the same behavior as if you had specified an additional term in the original query.)\n" +
                "  \tl\tCreate a playlist (.m3u8) from your search results. The title will be your search query.\n" +
                "  \t\tDRB_MEDIA_SETUP says who it's for: server = your Windows computers (you need a share mapping), workstation = this computer, both = one playlist for each.\n" +
                "  \tl TITLE\tCreate a playlist from your search results named TITLE.\n" +
                "  \tl TITLE PATH=DRIVE_LETTER|UNC|URL\tCreate a playlist from your search results named TITLE for other computers, using the specified drive mapping.\n" +
                "  \tl ?\tGet more help using the playlist feature.\n" +
                "  \tn\tApply file normalization rules (media-fixname) to all files in result set.\n" +
                "  \tn #...\tApply file normalization rules to the specified files.\n" +
                "  \t\tIf you want to apply the rules to a set of files in a staging area and merge them into your main repo, exit this program and run: mediamerge\n" +
                "  \to\tShow duplicates only (results with matching runtimes)\n" +
                "  \tp\tShow media properties for all search results ordered and color-grouped by runtime.\n" +
                "  \tp #...\tGet media properties. Specify one or more file indices (e.g. p 1 2 3). Results ordered and color-grouped by runtime.\n" +
                "  \tr\tRefresh/Redisplay the list of matches.\n" +
                "  \ts PATTERN\tInitiate a new title search using PATTERN.\n" +
                "  \tu\tToggle between file and URL style output.\n" +
                "  \tu PATH=DRIVE_LETTER|UNC|URL\tSet a path mapping for this session (equates a path on the server with something you can access from a client) and show URL style output.\n" +
                "  \tv\tWatch all search results, one after another, right here on this computer.\n" +
                "  \tv #...\tWatch the specified files.\n" +
                "  \t\tThey play in your desktop's default player, or the one you set with: drbashctl media DRB_MEDIA_PLAYER COMMAND\n" +
                "  \tw\tReset permissions for all files in search directory");
            _log.Log();
            _log.LogHeader("Parameter Types:");
            DisplayPatternHelp();
            _log.LogTable("\tTITLE\tWhat you want to call the playlist [default: your search terms].\n" +
                "  \tPATH\tAn absolute (i.e. starts with a /) directory location (from the server's perspective) [default: Samba config tags].\n" +
                "  \tDRIVE_LETTER\tThe letter of a mapped network drive containing the media (from the client's perspective).\n" +
                "  \tUNC\tThe Windows SMB path to a network share containing the media. Remember to double-up your backslashes (see example below).\n" +
                "  \tURL\tThe http(s):// style path to the media.");
            _log.Log();
            _log.LogHeader("Examples:");
            _log.Log("\t1. To get the properties of the fourth search result: " + Colors.ColorText("LGREEN", "p 4"));
            _log.Log("\t2. To filter the results to include only those that also include the word 'bunny': " + Colors.ColorText("LGREEN", "f bunny"));
            _log.Log("\t3. To start a new search for just the first 2 Matrix movies (quotes matter!): " + Colors.ColorText("LGREEN", "s \"Matrix [12]\""));
            _log.Log("\t4. To generate a playlist from the current matches: " + Colors.ColorText("LGREEN", "l \"My Playlist\" /share/videos/=Z"));
            _log.Log("\t5. To generate a playlist from the current matches: " + Colors.ColorText("LGREEN", "l \"My Playlist\" /share/videos/=https://myserver/videos/"));
            _log.Log("\t6. To generate a playlist from the current matches: " + Colors.ColorText("LGREEN", "l \"My Playlist\" /share/videos/=\\\\\\\\myserver\\\\Videos\\\\"));
            _log.Log("\t7. To copy the current matches into a new directory: " + Colors.ColorText("LGREEN", "a /share/videos/Narnia"));
            _log.Log();
        }

        /// <summary>Writes the help for PATTERN. Bash: DisplayPatternHelp.</summary>
        public void DisplayPatternHelp()
        {
            _log.LogTable("\tPATTERN     \tAny extended regular expression(s) that matches any part of the desired file name,\n" +
                "  \t\tor a quoted set of words to look for exactly as given,\n" +
                "  \t\tor an unquoted set of words to look for in any order anywhere in the filename (logical AND).\n" +
                "  \t\tNote: PATTERN is case-insensitive.\n" +
                "  \t\tNote: A leading ^ matches the start of the file name.\n" +
                "  \t\tNote: A trailing $ matches the end of the title, just before the [tags].");
        }

        // -------------------- Search --------------------

        /// <summary>
        /// Translates a search term into the regular expression for a path: a leading ^ matches after a /, and a trailing $
        /// matches before " [" (the tags). Otherwise the term can match anywhere. Bash: FormatRegex.
        /// </summary>
        /// <param name="regex">The search term.</param>
        /// <returns>The regular expression (POSIX ERE), or an empty string for an empty term.</returns>
        public static string FormatRegex(string? regex)
        {
            if (string.IsNullOrEmpty(regex))
                return string.Empty;
            string result = regex!.StartsWith("^", StringComparison.Ordinal) ? ".*/" + regex.Substring(1) : ".*" + regex;
            return result.EndsWith("$", StringComparison.Ordinal) ? result.Substring(0, result.Length - 1) + " \\[.*" : result + ".*";
        }

        /// <summary>
        /// Finds the files under <see cref="MediaRoot"/> whose path matches the first search term (case-insensitive), and sorts
        /// them. Bash: SearchFiles (find -type f | grep -Ei, then sort).
        /// </summary>
        /// <remarks>As in Bash, the pattern can match a directory name too (owner's decision). The sort is that of sort in
        /// the user's locale (see <see cref="SortCompare"/>).</remarks>
        private void SearchFiles()
        {
            if (_searchTerms.Count == 0 || string.IsNullOrEmpty(_searchTerms[0]))
                return;
            string searchTerm = _searchTerms[0];
            _log.LogVerbose("Searching for: \"" + searchTerm + "\"");

            Regex regex;
            try
            {
                regex = ExtendedRegex.Create("^.*/[^/]*" + FormatRegex(searchTerm) + "[^/]*$", ignoreCase: true);
            }
            catch (ArgumentException)
            {
                _log.LogError("Invalid search pattern: " + searchTerm);
                return;
            }

            string root = _props.MediaRoot;
            if (!Directory.Exists(root))
            {
                _log.LogError("The search folder does not exist: " + root);
                return;
            }
            foreach (string file in FindFiles(root, _searchSubs))
            {
                if (regex.IsMatch(file))
                    _videos.Add(file);
            }
            _videos.Sort(SortCompare);
        }

        /// <summary>
        /// Compares as sort does in a glibc locale such as en_US.UTF-8: spaces and punctuation count only when everything
        /// else is equal, and then lower case comes first. Bash: sort (in SortArray).
        /// </summary>
        internal static int SortCompare(string? a, string? b)
        {
            CompareInfo compare = CultureInfo.CurrentCulture.CompareInfo;
            int result = compare.Compare(a, b, CompareOptions.IgnoreSymbols);
            if (result == 0)
                result = compare.Compare(a, b, CompareOptions.None);
            return result != 0 ? result : string.CompareOrdinal(a, b);
        }

        // find ROOT -mindepth 1 [-maxdepth 1] -name '.*' -prune -o -type f -print: regular files, without hidden files and
        // hidden folders under ROOT (ROOT itself may be hidden); symbolic links are not files and are not followed.
        private static IEnumerable<string> FindFiles(string root, bool recursive)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false,
            };
            return new FileSystemEnumerable<string>(root, (ref FileSystemEntry entry) => entry.ToSpecifiedFullPath(), options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                    !entry.IsDirectory && (entry.Attributes & FileAttributes.ReparsePoint) == 0 && !entry.FileName.StartsWith(".", StringComparison.Ordinal),
                ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                    (entry.Attributes & FileAttributes.ReparsePoint) == 0 && !entry.FileName.StartsWith(".", StringComparison.Ordinal),
            };
        }

        /// <summary>
        /// Keeps the results whose file name (not the path) contains each of the other search terms, as text and
        /// case-insensitive. Bash: FilterMatches.
        /// </summary>
        /// <returns>False if no result is left.</returns>
        private bool FilterMatches()
        {
            if (_searchTerms.Count < 2)
            {
                _log.LogDebug("No filter criteria specified.");
                return true;
            }

            List<string> filterTerms = _searchTerms.Skip(1).ToList();
            _log.LogVerbose("Filtering results on: " + Serialize(filterTerms, " AND "));

            List<string> kept = _videos.Where(result =>
            {
                string name = Path.GetFileName(result);
                return filterTerms.All(term => term.Length == 0 || name.Contains(term, StringComparison.OrdinalIgnoreCase));
            }).ToList();
            _videos.Clear();
            _videos.AddRange(kept);

            if (_videos.Count == 0)
            {
                _log.Log("It looks like we filtered out all of the results!");
                _showMenu = false;
                return false;
            }
            _log.Log("Performed incremental filter and am left with " + _videos.Count.ToString(CultureInfo.InvariantCulture) + " matches.");
            return true;
        }

        /// <summary>Runs the search if needed, and writes the results. Bash: DisplayResults.</summary>
        /// <returns>False if nothing is found before the prompt was shown (the program exits with 1).</returns>
        private bool DisplayResults()
        {
            _displayResults = false;
            _showMenu = true;

            if (_refreshResults)
            {
                _videos.Clear();
                _log.LogVerbose("Search Terms = " + Serialize(_searchTerms, " AND "));
                SearchFiles();
                _log.LogDebug("SearchFiles() returned " + _videos.Count.ToString(CultureInfo.InvariantCulture) + " results.");
                FilterMatches();
                _log.LogDebug("FilterMatches() returned " + _videos.Count.ToString(CultureInfo.InvariantCulture) + " results.");
            }

            if (_searchTerms.Count == 0)
            {
                // Ran the program with no parameters? Give 'em a prompt!
                _showMenu = true;
                return true;
            }

            if (_videos.Count == 0)
            {
                _log.LogError("No matches found for case-insensitive search term(s): " + Serialize(_searchTerms, " AND "));
                if (_menuMode == 0)
                {
                    _showMenu = false;
                    return false;
                }
                // Bash bug fixed: FilterMatches had turned the menu off, so the program looped without a prompt.
                _showMenu = true;
                return true;
            }

            if (_interactive)
            {
                // Format results for human consumption
                _log.LogHeader("\nMatches:");
                for (int i = 0; i < _videos.Count; i++)
                {
                    _log.Log(i.ToString(CultureInfo.InvariantCulture) + ") ", LogFormat.NoNewline);
                    _log.Log(_displayUrls ? GetUrl(_videos[i]) : _props.FormatFilename(_videos[i]));
                }
            }
            else
            {
                // Format results for computer consumption.
                foreach (string file in _videos)
                    _log.Log(file);
            }
            return true;
        }

        // "a" AND "b" (Bash: SerializeArray -q -d='AND' -ds -dS).
        private static string Serialize(IEnumerable<string> terms, string delimiter)
        {
            return string.Join(delimiter, terms.Select(term => "\"" + term + "\""));
        }

        // -------------------- The prompt --------------------

        /// <summary>Shows the results and the prompt until the user quits. Bash: InteractiveLoop.</summary>
        private int InteractiveLoop()
        {
            while (!_quit)
            {
                if (_displayResults && !DisplayResults())
                    return 1;
                if (_showMenu && !_quit)
                    ShowMenu();
            }
            return 0;
        }

        /// <summary>Reads a command at the prompt and runs it. Bash: ShowMenu.</summary>
        /// <remarks>The parameters are split as Bash eval splits them (quotes, backslashes, $NAME), without commands and
        /// globbing. At the end of the input (Ctrl+D), the program quits (Bash read the empty input again and again).</remarks>
        private void ShowMenu()
        {
            _menuMode = 1;

            string cmd = _input.EditorLine(MenuPrompt);
            if (_input.EndOfInput)
            {
                _log.Log();
                _log.LogVerbose("--- Quitting ---");
                _quit = true;
                return;
            }

            string action = cmd.Length > 0 ? cmd.Substring(0, 1).ToLowerInvariant() : string.Empty;
            _log.LogDebug("action = " + (action.Length > 0 ? action : "<not set>"));

            var errors = new List<string>();
            IReadOnlyList<string>? indices = ShellSyntax.SplitWords(cmd.Length > 2 ? cmd.Substring(2) : string.Empty, _config.Variable, errors);
            if (indices == null)
            {
                _log.LogError("Cannot read the command: " + string.Join("; ", errors));
                return;
            }

            _log.LogDebug("#indices = " + indices.Count.ToString(CultureInfo.InvariantCulture));
            _log.LogDebug("indices[] = " + string.Join(", ", indices));

            switch (action)
            {
                case "a":
                case "d":
                case "e":
                case "f":
                case "l":
                case "n":
                case "o":
                case "p":
                case "r":
                case "s":
                case "u":
                case "v":
                case "w":
                case "x":
                    DoCommand(action, indices);
                    break;
                case "q":
                    _log.LogVerbose("--- Quitting ---");
                    _quit = true;
                    break;
                case "":
                    break;   // Just show the prompt again
                case "h":
                    DisplayPromptHelp();
                    break;
                default:
                    _log.LogError("Invalid action: " + action);
                    DisplayPromptHelp();
                    break;
            }
        }

        /// <summary>Runs a command. Bash: DoCommand.</summary>
        /// <param name="action">The command letter.</param>
        /// <param name="args">The parameters.</param>
        internal void DoCommand(string action, IReadOnlyList<string> args)
        {
            if (string.IsNullOrEmpty(action))
                return;
            action = action.ToLowerInvariant();

            var indices = new List<string>();
            var filenames = new List<string>();
            if (action == "e" || action == "n" || action == "o" || action == "p" || action == "d" || action == "v")
            {
                // Convenience mode: no indices means all of them.
                if (args.Count == 0)
                {
                    for (int i = 0; i < _videos.Count; i++)
                        indices.Add(i.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    indices.AddRange(args);
                }

                // Get the filenames corresponding to the indices passed in. Bash bug fixed: an index out of range gave an
                // empty name, and text gave result 0.
                _log.LogDebug("Number of items in videos[] = " + _videos.Count.ToString(CultureInfo.InvariantCulture));
                var valid = new List<string>();
                foreach (string index in indices)
                {
                    int i;
                    if (int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out i) && i < _videos.Count)
                    {
                        valid.Add(index);
                        filenames.Add(_videos[i]);
                    }
                    else
                    {
                        _log.LogError("Invalid result number: " + index);
                    }
                }
                indices = valid;
            }

            _log.LogDebug("action = " + action);
            _log.LogDebug("filenames = " + string.Join(", ", filenames));

            switch (action)
            {
                case "a":   // Archive
                    string path = args.Count > 0 && args[0].Length > 0 ? args[0] : _media.Repo + "/" + string.Join(" ", _searchTerms);
                    _runner.Run(_runParam, "mkdir", "-p", path);
                    foreach (string video in _videos)
                        _runner.Run(_runParam, "cp", "-a", video, path + "/");
                    _log.Log("Search results have been archived to " + path);
                    break;
                case "d":   // Delete
                    foreach (string filename in filenames)
                    {
                        if (DeleteFile(filename))
                            SetRefreshResultsFlag();
                    }
                    break;
                case "e":   // Edit
                    foreach (string filename in filenames)
                    {
                        string newName;
                        _input.EditFilename(filename, out newName, rename: true);
                    }
                    SetRefreshResultsFlag();
                    break;
                case "f":   // Filter results
                    if (args.Count == 0 || args[0].Length == 0)
                        _log.LogError("No filter parameters supplied");
                    else
                        AddSearchTerms(args);
                    break;
                case "l":   // Create playlist
                    DoPlaylistCommand(args);
                    break;
                case "n":   // Normalize
                    Normalize(filenames);
                    SetRefreshResultsFlag();
                    break;
                case "o":   // Properties (suspected duplicates only)
                    GetFileProps(indices, filenames, true);
                    break;
                case "p":   // Properties
                    GetFileProps(indices, filenames, false);
                    break;
                case "r":   // Refresh results
                    SetRedisplayResultsFlag();
                    break;
                case "s":   // New search
                    if (args.Count == 0 || args[0].Length == 0)
                    {
                        _log.LogError("No search parameter supplied");
                    }
                    else
                    {
                        StartNewSearch(args[0]);
                        AddSearchTerms(args);
                    }
                    break;
                case "u":   // Get URLs
                    DoUrlCommand(args);
                    break;
                case "v":   // Watch
                    if (filenames.Count > 0)
                        _playlist.WatchMedia(filenames, _media.Player);
                    else
                        _log.LogError("There's nothing to watch");
                    break;
                case "w":
                    ResetFilePerms(null);
                    break;
                case "x":
                    DoVariableAssignment(args);
                    if (args.Count > 0 && args[0] == "DEBUG")
                        DoVariableAssignment(args.Count > 1 ? new[] { "VERBOSE", args[1] } : new[] { "VERBOSE" });
                    break;
                default:
                    _log.LogError("Invalid action: " + action);
                    DisplayPromptHelp();
                    break;
            }
        }

        /// <summary>Starts a new set of search terms with one term. Bash: StartNewSearch.</summary>
        private void StartNewSearch(string term)
        {
            _log.LogDebug("Search term = " + term);
            _searchTerms.Clear();
            _searchTerms.Add(term);
            SetRefreshResultsFlag();
        }

        /// <summary>Adds a search term, unless it is already one of the terms. Bash: AddSearchTerm.</summary>
        /// <remarks>Bash bug fixed: a term that was part of an earlier term ("ar" after "narnia") was not added.</remarks>
        private void AddSearchTerm(string term)
        {
            _log.LogDebug("Adding search term = " + term);
            if (!_searchTerms.Contains(term))
                _searchTerms.Add(term);
            SetRefreshResultsFlag();
        }

        /// <summary>Adds search terms. Bash: AddSearchTerms.</summary>
        private void AddSearchTerms(IEnumerable<string> terms)
        {
            foreach (string term in terms)
                AddSearchTerm(term);
        }

        /// <summary>Makes the next display run the search again. Bash: SetRefreshResultsFlag.</summary>
        private void SetRefreshResultsFlag()
        {
            _log.LogDebug("Setting refresh results flag");
            _refreshResults = true;
            SetRedisplayResultsFlag();
        }

        /// <summary>Makes the results show again. Bash: SetRedisplayResultsFlag.</summary>
        private void SetRedisplayResultsFlag()
        {
            _displayResults = true;
        }

        // -------------------- Commands --------------------

        /// <summary>
        /// Gives a file and its folder (or, without a file, everything in <see cref="MediaRoot"/>) to the media user and
        /// group: folders rwxrwxrwx, files rw-rw-r--. Needs sudo. Bash: ResetFilePerms.
        /// </summary>
        /// <param name="file">The file, or null for all files (after a question).</param>
        /// <returns>0; 1 without sudo; 2 or 3 if the user or group is not configured; 4 if the file does not exist; 9 if the user says no.</returns>
        private int ResetFilePerms(string? file)
        {
            if (!CanSudo())
            {
                _log.LogError("Resetting file permissions requires sudo access!");
                return 1;
            }

            string user = _media.User.ToLowerInvariant();
            string group = _media.Group.ToLowerInvariant();
            if (user.Length == 0)
            {
                _log.LogError("No media user configured.");
                return 2;
            }
            if (group.Length == 0)
            {
                _log.LogError("No media group configured.");
                return 3;
            }
            string owner = user + ":" + group;

            if (!string.IsNullOrEmpty(file))
            {
                // Make sure that this file really exists first
                if (!File.Exists(file))
                {
                    _log.LogError("File " + file + " does not exist!");
                    return 4;
                }
                string dir = DirName(file!);
                _runner.Run(RunMode.Root, "chown", owner, dir);
                _runner.Run(RunMode.Root, "chmod", "777", dir);
                _runner.Run(RunMode.Root, "chown", owner, file!);
                _runner.Run(RunMode.Root, "chmod", "664", file!);
                return 0;
            }

            string choice = _input.ReadChar("Are you sure you want to set all directories and files within " + _props.MediaRoot + " to:\n" +
                "    User: " + user + "\n" +
                "    Group: " + group + "\n" +
                "    Directories: rwxrwxrwx\n" +
                "    Files: rw-rw-r--\n\n" +
                "    Confirm [Y/n]? ");
            if (choice.Length > 0)
                _log.Log();
            if (string.Equals(choice, "n", StringComparison.OrdinalIgnoreCase))
                return 9;

            string root = _props.MediaRoot;
            _runner.Run(RunMode.Root, "find", root, "-type", "d", "-exec", "chown", owner, "{}", "+");
            _runner.Run(RunMode.Root, "find", root, "-type", "d", "-exec", "chmod", "777", "{}", "+");
            _runner.Run(RunMode.Root, "find", root, "-type", "f", "-exec", "chown", owner, "{}", "+");
            _runner.Run(RunMode.Root, "find", root, "-type", "f", "-exec", "chmod", "664", "{}", "+");
            return 0;
        }

        /// <summary>
        /// The n command: fixes the names (title and tags) of the files with media-fixname, which asks about each new name.
        /// Bash: Normalize.
        /// </summary>
        /// <param name="victims">The files.</param>
        private void Normalize(IReadOnlyList<string> victims)
        {
            if (!CanRun("media-fixname"))
            {
                _log.LogError("Dr. Bash is not installed correctly. Try uninstalling and reinstalling.");
                return;
            }
            // Without files, media-fixname would process the current directory.
            if (victims.Count == 0)
            {
                _log.LogError("There are no results to normalize.");
                return;
            }
            _runner.Run(RunMode.User, "media-fixname", victims.ToArray());
        }

        /// <summary>
        /// The x command: shows all program variables, shows one, or sets one (several values: an array). Bash: DoVariableAssignment.
        /// </summary>
        /// <remarks>The variables are those of the program, with their Bash names. Unlike Bash, x does not create variables.</remarks>
        private void DoVariableAssignment(IReadOnlyList<string> args)
        {
            if (args.Count == 0)
            {
                foreach (string name in _variables.Keys.OrderBy(name => name, StringComparer.Ordinal))
                    _log.Log(_variables[name].Declare(name));
                return;
            }

            string varName = args[0];
            Variable? variable;
            if (!_variables.TryGetValue(varName, out variable))
            {
                _log.LogError("declare: " + varName + ": not found");
                return;
            }

            if (args.Count > 1 && args[1].Length > 0)
            {
                if (args.Count == 2)
                {
                    variable.Set(args[1]);
                }
                else if (variable.IsArray)
                {
                    variable.SetArray(args.Skip(1).ToList());
                }
                else
                {
                    _log.LogError(varName + " is not an array.");
                    return;
                }
            }
            _log.Log(variable.Declare(varName));
        }

        /// <summary>
        /// Writes the properties of files, sorted by duration and grouped by color: files less than 2 seconds apart are in
        /// one group. A file with the same duration as the one before it is in italics, with the same size too it is
        /// underlined. Bash: GetFileProps.
        /// </summary>
        /// <remarks>
        /// <para>The output format follows DRB_MEDIA_COMPACT.</para>
        /// <para>Differences: the durations are whole seconds of the real duration (Bash used mediainfo's text, so over an
        /// hour it had only minutes and files in the same minute counted as the same duration); the same size means the same
        /// number of bytes (Bash: mediainfo's rounded text, such as "6.23 KiB"); the first file is never in italics (Bash
        /// compared it with a duration of 0).</para>
        /// </remarks>
        /// <param name="indices">The result numbers, for the labels.</param>
        /// <param name="filenames">The files.</param>
        /// <param name="dupesOnly">Write only groups of two files or more (the o command).</param>
        /// <param name="groupingTolerance">The largest difference of duration in a group, in seconds.</param>
        private void GetFileProps(IReadOnlyList<string> indices, IReadOnlyList<string> filenames, bool dupesOnly, int groupingTolerance = 2)
        {
            if (dupesOnly)
            {
                if (filenames.Count == 1)
                {
                    _log.LogError("Cannot show pairs of results with only one result!");
                    return;
                }
                if (filenames.Count == 0)
                {
                    _log.LogError("Cannot show pairs of results when you have no results!");
                    return;
                }
            }

            if (filenames.Count > 50)
                _log.Log("Please wait...");

            var props = new List<FileProps>();
            bool compact = _media.Compact;
            for (int i = 0; i < filenames.Count; i++)
            {
                string file = filenames[i];
                _log.LogDebug("Calling: ffprobe " + file);
                MediaInfo info;
                try
                {
                    info = _prober.Probe(file);
                }
                catch (Exception ex) when (ex is MediaToolException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    _log.LogError("Failed to get media info for: " + file);
                    continue;
                }

                long duration = (long)Math.Floor(Math.Round(info.DurationSeconds * 1000, MidpointRounding.AwayFromZero) / 1000);
                string vInfo = _props.FormatMediaProperties(info, compact, indices[i]) + "\n";
                _log.LogDebug("size = " + info.SizeBytes.ToString(CultureInfo.InvariantCulture));
                _log.LogDebug("duration = " + duration.ToString(CultureInfo.InvariantCulture));
                props.Add(new FileProps(duration, info.SizeBytes, vInfo, props.Count));
            }

            // Sort by duration; files with the same duration by size, so that equal sizes are next to each other.
            List<FileProps> sorted = props.OrderBy(p => p.Duration).ThenBy(p => p.Size).ThenBy(p => p.Order).ToList();

            int colorIndex = 0;
            var group = new List<KeyValuePair<int, string>>();
            void FlushGroup()
            {
                if (!dupesOnly || group.Count > 1)
                {
                    int color = (colorIndex++ % 7) + 31;
                    foreach (KeyValuePair<int, string> item in group)
                        _log.LogColorCSB(color, item.Key, 0, item.Value, LogFormat.NoNewline);
                    _log.Log();
                }
                group.Clear();
            }

            long prevDuration = 0;
            long prevSize = 0;
            bool first = true;
            foreach (FileProps prop in sorted)
            {
                int style = 0;
                if (prop.Duration - prevDuration > groupingTolerance)
                    FlushGroup();
                else if (!first && prop.Duration == prevDuration)
                    style = prop.Size == prevSize ? 4 : 3;   // underline : italics

                group.Add(new KeyValuePair<int, string>(style, prop.VInfo));
                prevDuration = prop.Duration;
                prevSize = prop.Size;
                first = false;
            }
            FlushGroup();
            if (dupesOnly && colorIndex == 0)
                _log.Log("No duplicates found.");
        }

        /// <summary>Gives the client path of a file, with the mapping in DRB_MEDIA_MAP (PATH=DRIVE_LETTER|UNC|URL). Bash: GetURL.</summary>
        /// <remarks>Bash bug fixed: a mapping without exactly one = gave an empty line; now it gives the error text.</remarks>
        private string GetUrl(string mediaFile)
        {
            const string error = "Error: Configured media file mapping cannot resolve media file path";
            string[] driveMap = SplitMapping(_media.Map);
            if (driveMap.Length != 2)
                return error;

            var urlMap = new Dictionary<string, string> { [driveMap[0]] = driveMap[1] };
            string winPath;
            return Playlist.GetWinPath(urlMap, mediaFile, out winPath) == 0 ? winPath : error;
        }

        // PATH=ROOT, split as Bash Split does: a value that ends in = gives one part.
        private static string[] SplitMapping(string mapping)
        {
            string[] parts = mapping.Split('=');
            if (parts.Length > 1 && parts[parts.Length - 1].Length == 0)
                return parts.Take(parts.Length - 1).ToArray();
            return parts;
        }

        /// <summary>The u command: sets a mapping for this session, or toggles the client paths. Bash: the u case of DoCommand.</summary>
        private void DoUrlCommand(IReadOnlyList<string> args)
        {
            if (args.Count > 0 && args[0].Length > 0)
            {
                string[] mapBits = SplitMapping(args[0]);
                if (mapBits.Length == 2)
                {
                    _playlist.RequireSamba(new[] { mapBits[1] });
                    _media.Map = args[0];
                    _log.Log("Drive mapping saved for this session.");
                    _displayUrls = true;
                    SetRedisplayResultsFlag();
                }
                else
                {
                    _log.LogError("Path mapping specified improperly: " + args[0]);
                }
            }
            else if (_media.Map.Length > 0)
            {
                if (!_displayUrls)
                {
                    string[] mapBits = SplitMapping(_media.Map);
                    if (mapBits.Length > 1)
                        _playlist.RequireSamba(new[] { mapBits[1] });
                }
                _displayUrls = !_displayUrls;
                SetRedisplayResultsFlag();
            }
            else
            {
                _log.LogError("Cannot display URLs because DRB_MEDIA_MAP is not set.\n" +
                    "        Set it for this session with: u PATH=DRIVE_LETTER|UNC|URL\n" +
                    "        Or with the command: drbashctl media DRB_MEDIA_MAP PATH=DRIVE_LETTER|UNC|URL");
            }
        }

        /// <summary>
        /// Deletes a file after a question: with trashcan or trash if one is installed, else (or if that fails) with rm.
        /// Each command runs as the user first, then with sudo. Bash: DeleteFile.
        /// </summary>
        /// <remarks>Bash bugs fixed: the messages after the delete had no file name (FormatFilename gives nothing for a file
        /// that does not exist), and the answer was not followed by a line break.</remarks>
        /// <returns>True if the file was deleted.</returns>
        private bool DeleteFile(string file)
        {
            // Check that file exists and we have sufficient permission to delete it
            if (!File.Exists(file))
            {
                _log.LogError(file + " does not exist!");
                return false;
            }
            if (_runParam == RunMode.User && _runner.Run(RunMode.User, "test", "-w", DirName(file)) != 0)
            {
                _log.LogError("Insufficient permissions to delete " + file);
                return false;
            }

            string shown = _props.FormatFilename(file);
            string choice = _input.ReadChar("Are you sure that you want to delete \"" + shown + "\" (this action might be irreversible) (Y/n)? ");
            if (choice.Length > 0)
                _log.Log();
            if (string.Equals(choice, "n", StringComparison.OrdinalIgnoreCase))
                return false;

            if (CanSudo())
                ResetFilePerms(file);

            bool trash = false;
            if (CanRun("trashcan"))
            {
                trash = true;
                TryDeleteFile("trashcan", file);
            }
            else if (CanRun("trash"))
            {
                trash = true;
                TryDeleteFile("trash", file);
            }

            // If it's still there, bypass trash and just get it gone!
            if (File.Exists(file))
            {
                if (trash)
                    _log.LogColor("LYELLOW", "Moving " + shown + " to trash failed. Attempting permanent deletion...");
                else
                    _log.Log("No trash configured. Deleting " + shown + " permanently...");
                TryDeleteFile("/bin/rm", file);
            }

            if (File.Exists(file))
            {
                _log.LogColor("RED", "All attempts to delete " + shown + " have failed!");
                return false;
            }
            _log.LogColor("LGREEN", shown + " deleted");
            return true;
        }

        // Runs "cmd file" as the user, then with sudo if that fails; error messages are hidden. True if the file is gone.
        private bool TryDeleteFile(string cmd, string file)
        {
            string line = ShellSyntax.Quote(cmd) + " " + ShellSyntax.Quote(file) + " 2>/dev/null";
            if (_runner.RunLine(RunMode.User, line) != 0)
                _runner.RunLine(RunMode.Root, line);
            return !File.Exists(file);
        }

        /// <summary>The l command: creates a playlist of the results. Bash: DoPlaylistCommand.</summary>
        /// <exception cref="RequireException">samba is needed and cannot be installed.</exception>
        private void DoPlaylistCommand(IReadOnlyList<string> args)
        {
            string title;
            if (args.Count > 0 && args[0] == "?")
            {
                _playlist.PlaylistHelp();
                return;
            }
            else if (args.Count > 0 && args[0].Length > 0)
            {
                title = args[0];
            }
            else
            {
                title = string.Join("-", _searchTerms);
            }

            // Sanity check
            if (title.Length == 0)
            {
                _log.LogError("Playlist title could not be inferred.");
                return;
            }

            _playlist.PlaylistTitle = title;

            // A mapping on the command line means that the playlist is for another computer
            bool both = _media.Setup == MediaConfig.SetupBoth;
            if ((args.Count < 2 || args[1].Length == 0) && _media.Setup != MediaConfig.SetupServer)
            {
                // With both, TITLE.m3u8 is the one for the other computers
                _playlist.PlaylistFile = _media.Playlists + "/" + title + (both ? ".local.m3u8" : ".m3u8");
                if (_playlist.CreateLocalPlaylist(_videos) == 0)
                    _log.Log("Playlist created for this computer: " + _playlist.PlaylistFile);
                if (!both)
                    return;
            }

            _playlist.PlaylistFile = _media.Playlists + "/" + title + ".m3u8";
            _log.LogVerbose("Playlist Title = " + _playlist.PlaylistTitle);
            _log.LogVerbose("Playlist File = " + _playlist.PlaylistFile);

            string drivemap = args.Count > 1 ? args[1] : string.Empty;
            if (drivemap.Length == 0)
                drivemap = _media.Map;

            if (drivemap.Length > 0)
            {
                _log.LogVerbose("Drive Mapping = " + drivemap);

                // drivemap = "path=(drive letter | UNC path | URL prefix)"
                string[] mapBits = SplitMapping(drivemap);
                if (mapBits.Length == 2)
                {
                    if (_media.Map != drivemap)
                    {
                        _media.Map = drivemap;
                        _log.Log("Drive mapping saved for this session.");
                    }
                    var map = new Dictionary<string, string> { [mapBits[0]] = mapBits[1] };
                    if (_playlist.CreatePlaylist(_videos, map) == 0)
                        _log.Log("Playlist created: " + _playlist.PlaylistWinFile);
                }
                else
                {
                    _log.LogError("Playlist drive mapping specified improperly.\n");
                    _log.LogVerbose("#mapBits=" + mapBits.Length.ToString(CultureInfo.InvariantCulture));
                    _log.LogVerbose("mapBits=" + string.Join(" ", mapBits));
                    DisplayPromptHelp();
                }
            }
            else if (both && !_playlist.HasShareMap())
            {
                _log.Log("No playlist for your other computers, because there's no share mapping. To find out how to make one: l ?");
            }
            else if (_playlist.CreatePlaylist(_videos) == 0)
            {
                // Attempt to create playlist using drive mapping config in Samba
                _log.Log("Playlist created: " + _playlist.PlaylistWinFile);
            }
        }

        // -------------------- Command line --------------------

        /// <summary>Parses the command line and sets up the search. Bash: ParseCLI.</summary>
        /// <returns>The exit status if the program must stop (-h: 0; the search folder is /: 1), or null.</returns>
        private int? ParseCli(IReadOnlyList<string> args)
        {
            _log.LogDebug("ParseCLI parameters: " + string.Join(" ", args));

            if (HasSudo())
            {
                _runParam = RunMode.Root;
                _log.Log(Colors.ColorText("GREEN", "Running with elevated privileges"));
            }

            string? mediaRoot = null;
            foreach (string p in args)
            {
                switch (p)
                {
                    case "-h":
                        PrintHelp();
                        return 0;
                    case "-f":
                        _props.DisplayFullPath = true;
                        break;
                    case "-F":
                        _props.DisplayFullPath = false;
                        break;
                    case "-i":
                        _interactive = true;
                        break;
                    case "-I":
                        _interactive = false;
                        break;
                    case "-r":
                        _searchSubs = true;
                        break;
                    case "-R":
                        _searchSubs = false;
                        break;
                    default:
                        if (p.StartsWith("-d=", StringComparison.Ordinal))
                            mediaRoot = p.Substring(3);
                        else if (Logger.LogParams.Contains(p))
                            break;
                        else if (p.StartsWith("-", StringComparison.Ordinal))
                            _log.Log("Warning: Invalid parameter: " + p);
                        else if (_searchTerms.Count == 0)
                            StartNewSearch(p);
                        else
                            AddSearchTerm(p);
                        break;
                }
            }

            // Bash bug fixed: the terms went into the history without spaces between them.
            if (_searchTerms.Count > 0)
                _input.PushHistory("s " + string.Join(" ", _searchTerms.Select(ShellSyntax.Quote)));

            // The search folder: -d=PATH (it must exist), else the repository if DRB_MEDIA_REPOSEARCH is true (if it
            // exists), else the current directory.
            string root;
            if (!string.IsNullOrEmpty(mediaRoot))
            {
                if (!Directory.Exists(Path.Combine(_workingDirectory, mediaRoot)))
                {
                    _log.LogError("The search folder does not exist: " + mediaRoot);
                    return 1;
                }
                root = mediaRoot == "." ? _workingDirectory : mediaRoot!;
            }
            else if (_media.RepoSearch)
            {
                // Unset counts as true (the default). DRB_MEDIA_REPO itself, not MediaConfig.Repo: its default (~/Videos)
                // is not a configured repository.
                string? repo = _config.Variable("DRB_MEDIA_REPO");
                if (string.IsNullOrEmpty(repo))
                {
                    _log.Log("Warning: DRB_MEDIA_REPO is not set. Searching the current directory.");
                    root = _workingDirectory;
                }
                else if (!Directory.Exists(repo))
                {
                    _log.Log("Warning: The media repository (DRB_MEDIA_REPO) does not exist: " + repo + ". Searching the current directory.");
                    root = _workingDirectory;
                }
                else
                {
                    root = repo!;
                }
            }
            else
            {
                root = _workingDirectory;
            }

            // Put the trailing slash right back on so that find works correctly
            if (!root.EndsWith("/", StringComparison.Ordinal))
                root += "/";
            _props.MediaRoot = root;

            // Never search (or reset the permissions of) the whole file system
            if (RealPath(root) == "/")
            {
                _log.LogError("The search folder is /. Set DRB_MEDIA_REPO to your media folder, or give the folder with -d=PATH.");
                return 1;
            }

            // Call it a recap or call it a warning...
            _log.Log("Searching " + (_searchSubs ? "recursively " : string.Empty) + "in: " + root);

            // Disable interactive mode if our output is being piped to another command. Bash bug fixed: IsInteractive was
            // called the wrong way round, and PS1 is never set in a script, so interactive mode never turned off.
            if (_outputRedirected)
            {
                _log.LogVerbose("Disabling interactive mode because either stdout has been redirected or we've been invoked in a non-login context.");
                _interactive = false;
            }

            _log.LogVerbose("Search Terms (ParseCLI) = " + Serialize(_searchTerms, ", "));
            return null;
        }

        // realpath -m: resolves . and .., and symbolic links of the parts that exist.
        private string RealPath(string path)
        {
            string resolved;
            if (_runner.RunRead(RunMode.User, out resolved, "realpath", "-m", "--", path) == 0 && resolved.Trim().Length > 0)
                return resolved.Trim();
            string full = Path.GetFullPath(path, _workingDirectory).TrimEnd('/');
            return full.Length > 0 ? full : "/";
        }

        // dirname: "." for a name without a path, "/" for a file in "/".
        private static string DirName(string file)
        {
            int slash = file.TrimEnd('/').LastIndexOf('/');
            if (slash < 0)
                return ".";
            return slash == 0 ? "/" : file.Substring(0, slash);
        }

        // Bash: tabs 4. It changes the tab stops of the terminal, so it runs only if the output is a terminal.
        private void SetTabs()
        {
            if (!_outputRedirected)
                _runner.Run(RunMode.User, "tabs", "4");
        }

        // -------------------- The variables of the x command --------------------

        private Dictionary<string, Variable> CreateVariables()
        {
            return new Dictionary<string, Variable>(StringComparer.Ordinal)
            {
                ["SEARCHTERMS"] = Variable.Array(() => _searchTerms, values => Replace(_searchTerms, values)),
                ["videos"] = Variable.Array(() => _videos, values => Replace(_videos, values)),
                ["interactive"] = Variable.Integer(() => _interactive, value => _interactive = value != 0),
                ["searchSubs"] = Variable.Integer(() => _searchSubs, value => _searchSubs = value != 0),
                ["displayURLs"] = Variable.Integer(() => _displayUrls, value => _displayUrls = value != 0),
                ["refreshResults"] = Variable.Integer(() => _refreshResults, value => _refreshResults = value != 0),
                ["displayResults"] = Variable.Integer(() => _displayResults, value => _displayResults = value != 0),
                ["showMenu"] = Variable.Integer(() => _showMenu, value => _showMenu = value != 0),
                ["menuMode"] = Variable.Integer(() => _menuMode, value => _menuMode = value),
                ["quit"] = Variable.Integer(() => _quit, value => _quit = value != 0),
                ["DISPLAY_FULL_PATH"] = Variable.Integer(() => _props.DisplayFullPath, value => _props.DisplayFullPath = value != 0),
                ["runParam"] = Variable.Text(() => _runParam == RunMode.Root ? "-r" : "-u",
                    value => _runParam = value == "-r" ? RunMode.Root : RunMode.User),
                ["MEDIA_ROOT"] = Variable.Text(() => _props.MediaRoot, value => _props.MediaRoot = value),
                ["DEBUG"] = Variable.Text(() => _log.Debug ? "1" : "0", value => _log.Debug = value == "1"),
                ["VERBOSE"] = Variable.Text(() => _log.Verbose ? "1" : "0", value => _log.Verbose = value == "1"),
                ["QUIET"] = Variable.Text(() => _log.Quiet ? "1" : "0", value => _log.Quiet = value == "1"),
                ["PLAYLIST_STRICT"] = Variable.Text(() => _playlist.PlaylistStrict ? "1" : string.Empty,
                    value => _playlist.PlaylistStrict = value.Length > 0),
                ["PLAYLIST_TITLE"] = Variable.Text(() => _playlist.PlaylistTitle, value => _playlist.PlaylistTitle = value),
                ["PLAYLIST_FILE"] = Variable.Text(() => _playlist.PlaylistFile, value => _playlist.PlaylistFile = value),
            };
        }

        private static void Replace(List<string> list, IReadOnlyList<string> values)
        {
            list.Clear();
            list.AddRange(values);
        }

        /// <summary>A program variable for the x command, with its Bash type (declare -a, -i or --).</summary>
        private sealed class Variable
        {
            private readonly Func<IReadOnlyList<string>> _get;
            private readonly Action<IReadOnlyList<string>> _set;
            private readonly string _flags;

            private Variable(string flags, Func<IReadOnlyList<string>> get, Action<IReadOnlyList<string>> set)
            {
                _flags = flags;
                _get = get;
                _set = set;
            }

            public bool IsArray => _flags == "-a";

            public static Variable Array(Func<List<string>> get, Action<IReadOnlyList<string>> set)
            {
                return new Variable("-a", () => get(), set);
            }

            public static Variable Integer(Func<bool> get, Action<int> set)
            {
                return new Variable("-i", () => new[] { get() ? "1" : "0" }, values => set(ToInteger(values[0])));
            }

            public static Variable Integer(Func<int> get, Action<int> set)
            {
                return new Variable("-i", () => new[] { get().ToString(CultureInfo.InvariantCulture) }, values => set(ToInteger(values[0])));
            }

            public static Variable Text(Func<string> get, Action<string> set)
            {
                return new Variable("--", () => new[] { get() }, values => set(values[0]));
            }

            // One value: a scalar, or element [0] of an array (as Bash assigns it).
            public void Set(string value)
            {
                if (IsArray)
                {
                    var values = _get().ToList();
                    if (values.Count == 0)
                        values.Add(value);
                    else
                        values[0] = value;
                    _set(values);
                }
                else
                {
                    _set(new[] { value });
                }
            }

            public void SetArray(IReadOnlyList<string> values)
            {
                _set(values);
            }

            // As declare -p writes it.
            public string Declare(string name)
            {
                IReadOnlyList<string> values = _get();
                if (!IsArray)
                    return "declare " + _flags + " " + name + "=" + DoubleQuote(values[0]);
                var elements = values.Select((value, i) => "[" + i.ToString(CultureInfo.InvariantCulture) + "]=" + DoubleQuote(value));
                return "declare -a " + name + "=(" + string.Join(" ", elements) + ")";
            }

            // Bash arithmetic of a plain value: a number, or 0 (an unset name).
            private static int ToInteger(string value)
            {
                int number;
                return int.TryParse(value.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) ? number : 0;
            }

            private static string DoubleQuote(string value)
            {
                var quoted = new StringBuilder("\"");
                foreach (char c in value)
                {
                    if (c == '"' || c == '\\' || c == '$' || c == '`')
                        quoted.Append('\\');
                    quoted.Append(c);
                }
                return quoted.Append('"').ToString();
            }
        }

        /// <summary>The properties of one file for <see cref="GetFileProps"/>. Bash: an element of _props.</summary>
        private sealed class FileProps
        {
            public FileProps(long duration, long size, string vInfo, int order)
            {
                Duration = duration;
                Size = size;
                VInfo = vInfo;
                Order = order;
            }

            public long Duration { get; }

            public long Size { get; }

            public string VInfo { get; }

            public int Order { get; }
        }
    }
}
