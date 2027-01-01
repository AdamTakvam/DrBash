using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;

namespace DrMedia.Lib
{
    /// <summary>
    /// The media module configuration: the DRB_MEDIA_* settings in media-scripts.conf, and the media data files.
    /// Port of media.lib/media-config.sh.
    /// </summary>
    public sealed class MediaConfig
    {
        /// <summary>A <see cref="Setup"/>: the videos are played on other computers.</summary>
        public const string SetupServer = "server";

        /// <summary>A <see cref="Setup"/>: the videos are played on this computer.</summary>
        public const string SetupWorkstation = "workstation";

        /// <summary>A <see cref="Setup"/>: the videos are played on this computer and on other ones.</summary>
        public const string SetupBoth = "both";

        private readonly Config _config;
        private readonly Logger _log;

        /// <summary>
        /// Adds the media settings, their defaults, and media-scripts.conf to the configuration, without reading the file.
        /// </summary>
        /// <param name="config">The Dr. Bash configuration.</param>
        /// <param name="log">The logger for the messages.</param>
        public MediaConfig(Config config, Logger log)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _log = log ?? throw new ArgumentNullException(nameof(log));

            string home = config.Variable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string repo = home + "/Videos";
            MediaConfigFile = Path.Combine(config.Data, "media-scripts.conf");
            config.AddConfigFile("DRB_MEDIA", MediaConfigFile, new Dictionary<string, string>
            {
                ["DRB_MEDIA_USER"] = Environment.UserName,
                ["DRB_MEDIA_GROUP"] = "users",
                ["DRB_MEDIA_REPO"] = repo,
                ["DRB_MEDIA_STAGING"] = repo + "/Staging",
                ["DRB_MEDIA_EXTS"] = "mp4 avi",
                ["DRB_MEDIA_COMPACT"] = "true",
                ["DRB_MEDIA_REPOSEARCH"] = "true",
                ["DRB_MEDIA_SETUP"] = SetupServer,
                ["DRB_MEDIA_PLAYER"] = "xdg-open",
                ["DRB_MEDIA_PLAYLISTS"] = repo + "/Playlists",
            });
        }

        /// <summary>Adds the media settings and sources media-scripts.conf, as media-config.sh does when it is loaded.</summary>
        /// <param name="config">The Dr. Bash configuration.</param>
        /// <param name="log">The logger for the messages.</param>
        public static MediaConfig Load(Config config, Logger log)
        {
            var media = new MediaConfig(config, log);
            media.SourceMediaConfigFile();
            return media;
        }

        /// <summary>The path of media-scripts.conf. Bash: MediaConfigFile (MEDIA_CONFIG_FILE).</summary>
        public string MediaConfigFile { get; }

        /// <summary>The user that owns new media files. Bash: ConfigGet_MEDIA_USER.</summary>
        public string User => _config.ConfigGet("MEDIA_USER");

        /// <summary>The group that owns new media files. Bash: ConfigGet_MEDIA_GROUP.</summary>
        public string Group => _config.ConfigGet("MEDIA_GROUP");

        /// <summary>The directory of the processed media files. Bash: ConfigGet_MEDIA_REPO.</summary>
        public string Repo => _config.ConfigGet("MEDIA_REPO");

        /// <summary>The directory of new media files before they are processed. Bash: ConfigGet_MEDIA_STAGING.</summary>
        public string Staging => _config.ConfigGet("MEDIA_STAGING");

        /// <summary>The extensions of media files, separated by spaces. Bash: ConfigGet_MEDIA_EXTS.</summary>
        public string Exts => _config.ConfigGet("MEDIA_EXTS");

        /// <summary>True to show media properties on one line. A value that is not a boolean is false. Bash: ConfigGet_MEDIA_COMPACT.</summary>
        public bool Compact => Config.ConfigEvalBool(_config.ConfigGet("MEDIA_COMPACT")) == true;

        /// <summary>True if findvideo searches the repository, not the current directory. Bash: ConfigGet_MEDIA_REPOSEARCH.</summary>
        public bool RepoSearch => Config.ConfigEvalBool(_config.ConfigGet("MEDIA_REPOSEARCH")) == true;

        /// <summary>
        /// Where the videos are played: <see cref="SetupServer"/>, <see cref="SetupWorkstation"/> or <see cref="SetupBoth"/>.
        /// Any other value is server. Bash: ConfigGet_MEDIA_SETUP.
        /// </summary>
        public string Setup
        {
            get
            {
                string setup = _config.ConfigGet("MEDIA_SETUP").ToLowerInvariant();
                return setup == SetupWorkstation || setup == SetupBoth ? setup : SetupServer;
            }
        }

        /// <summary>The command that plays videos on this computer. It can have parameters (mpv --fs). Bash: ConfigGet_MEDIA_PLAYER.</summary>
        public string Player => _config.ConfigGet("MEDIA_PLAYER");

        /// <summary>
        /// The client path mapping for playlists: PATH=DRIVE_LETTER|UNC|URL. Bash: ConfigGet_MEDIA_MAP.
        /// Setting it changes it only for this program. Bash: ConfigSet_MEDIA_MAP.
        /// </summary>
        public string Map
        {
            get => _config.ConfigGet("MEDIA_MAP");
            set => _config.ConfigSet("MEDIA_MAP", value, temporary: true);
        }

        /// <summary>
        /// The directory for playlists. Bash: ConfigGet_MEDIA_PLAYLISTS.
        /// Setting it changes it only for this program. Bash: ConfigSet_MEDIA_PLAYLISTS.
        /// </summary>
        public string Playlists
        {
            get => _config.ConfigGet("MEDIA_PLAYLISTS");
            set => _config.ConfigSet("MEDIA_PLAYLISTS", value, temporary: true);
        }

        /// <summary>The abbreviations for media-fixname. Bash: FILE_ABBR.</summary>
        public string FileAbbr => DataFile("media-fixtitle-abbr.shdata");

        /// <summary>The filler words for media-fixname. Bash: FILE_FILLER.</summary>
        public string FileFiller => DataFile("media-fixtitle-filler.shdata");

        /// <summary>The trim patterns for media-fixname. Bash: FILE_PATTERNS.</summary>
        public string FilePatterns => DataFile("media-fixtitle-patterns.shdata");

        /// <summary>The deletion patterns for media-fixname. Bash: FILE_DELETE.</summary>
        public string FileDelete => DataFile("media-fixtitle-delete.shdata");

        /// <summary>The tag fixes for media-fixname. Bash: FILE_TAGS.</summary>
        public string FileTags => DataFile("media-fixtags-tagfixes.shdata");

        /// <summary>The automatic tags for media-fixname. Bash: FILE_AUTOTAGS.</summary>
        public string FileAutoTags => DataFile("media-fixtags-autotags.shdata");

        /// <summary>
        /// Sources media-scripts.conf. If it cannot be read, an error is logged, and the defaults stay. Bash: SourceMediaConfigFile.
        /// </summary>
        public void SourceMediaConfigFile()
        {
            if (Config.CanRead(MediaConfigFile))
            {
                _config.Source(MediaConfigFile);
                return;
            }
            _log.LogError("Configuration file does not exist or is not readable: " + MediaConfigFile + "\n" +
                "Note: The location of the configuration file can be controlled via the DRB_DATA environment variable.\n" +
                "\n" +
                "\t2. To suppress this warning, just create an empty file at that location.\n");
        }

        /// <summary>
        /// Tells if the extension of a file is one of <see cref="Exts"/>. Case does not matter, and a dot before an
        /// extension in the list is permitted. Bash: IsMediaFile.
        /// </summary>
        /// <param name="file">The file name.</param>
        public bool IsMediaFile(string file)
        {
            if (file == null)
                throw new ArgumentNullException(nameof(file));
            int dot = file.LastIndexOf('.');
            if (dot < 0)
                return false;
            string extension = file.Substring(dot + 1).ToLowerInvariant();
            foreach (string listed in Exts.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string listedExtension = listed.StartsWith(".", StringComparison.Ordinal) ? listed.Substring(1) : listed;
                if (extension == listedExtension.ToLowerInvariant())
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Tells if a rename from <paramref name="current"/> to <paramref name="newName"/> would overwrite a different file. Bash: NameTaken.
        /// </summary>
        /// <remarks>
        /// On a case-insensitive file system (for example a Windows share), the new name is found with any spelling, and the
        /// same-file check does not always see that it is the same file. Thus, for a rename that only changes the case,
        /// only a directory entry with exactly the new spelling counts as a different file.
        /// </remarks>
        /// <param name="current">The current file name.</param>
        /// <param name="newName">The new file name.</param>
        public static bool NameTaken(string current, string newName)
        {
            if (current == null)
                throw new ArgumentNullException(nameof(current));
            if (newName == null)
                throw new ArgumentNullException(nameof(newName));

            if (!File.Exists(newName) && !Directory.Exists(newName))
                return false;
            if (SameFile(current, newName))
                return false;
            if (string.Equals(current, newName, StringComparison.OrdinalIgnoreCase))
            {
                string directory = Path.GetDirectoryName(newName) ?? string.Empty;
                string name = Path.GetFileName(newName);
                bool listed = false;
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory.Length > 0 ? directory : "."))
                {
                    if (Path.GetFileName(entry) == name)
                        listed = true;
                }
                if (!listed)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Reads a data file with one entry on each line. Empty lines, and lines that start with # (after spaces), are skipped.
        /// Bash: ReadDataFile.
        /// </summary>
        /// <param name="path">The data file.</param>
        public static IReadOnlyList<string> ReadDataFile(string path)
        {
            var entries = new List<string>();
            foreach (string line in File.ReadAllLines(path))
            {
                string trimmed = line.TrimStart();
                if (trimmed.Length > 0 && !trimmed.StartsWith("#", StringComparison.Ordinal))
                    entries.Add(line);
            }
            return entries;
        }

        /// <summary>
        /// The abbreviations that media titles show in capitals, exactly as written (TX for Texas). Bash: ConfigFile_ABBR.
        /// </summary>
        /// <returns>The entries, or null if the file is missing or cannot be read (the error is logged).</returns>
        public IReadOnlyList<string>? ConfigFileAbbr()
        {
            return ReadConfigFile(FileAbbr, "abbr");
        }

        /// <summary>The filler words (a, in, to) that media titles show in lower case. Bash: ConfigFile_FILLER.</summary>
        /// <returns>The entries, or null if the file is missing or cannot be read (the error is logged).</returns>
        public IReadOnlyList<string>? ConfigFileFiller()
        {
            return ReadConfigFile(FileFiller, "filler");
        }

        /// <summary>
        /// The trim patterns: extended regular expressions. Text that matches one is removed from the title only. Bash: ConfigFile_PATTERNS.
        /// </summary>
        /// <returns>The entries, or null if the file is missing or cannot be read (the error is logged).</returns>
        public IReadOnlyList<string>? ConfigFilePatterns()
        {
            return ReadConfigFile(FilePatterns, "patterns");
        }

        /// <summary>
        /// The deletion patterns: extended regular expressions for the full file name. A file that matches one is marked
        /// for deletion. A pattern that matches an empty string would match each file, so it is logged and removed.
        /// Bash: ConfigFile_DELETE.
        /// </summary>
        /// <returns>The entries, or null if the file is missing or cannot be read (the error is logged).</returns>
        public IReadOnlyList<string>? ConfigFileDelete()
        {
            IReadOnlyList<string>? patterns = ReadConfigFile(FileDelete, "delete");
            if (patterns == null)
                return null;

            var kept = new List<string>();
            foreach (string pattern in patterns)
            {
                if (MatchesEmpty(pattern))
                    _log.LogError("Ignoring deletion pattern that would match every file: " + pattern);
                else
                    kept.Add(pattern);
            }
            return kept;
        }

        /// <summary>
        /// The tag fixes: a pattern of a mistaken tag, and its correct tag. If the file does not exist, a default file is made.
        /// The file declares a Bash associative array: declare -A tagfixes=([regex]='replacement' ...); the old format
        /// (only the parentheses) still reads. Bash: ConfigFile_TAGFIXES.
        /// </summary>
        /// <returns>The tag fixes, or null if the file is not a valid associative array (the error is logged).</returns>
        public IReadOnlyDictionary<string, string>? ConfigFileTagFixes()
        {
            return ReadArrayFile(FileTags, "tagfixes", "Tag Fixes",
                "# Set of replacement patterns used to normalize media tags.\ndeclare -A tagfixes=(\n  [favorite]='fav'\n)\n");
        }

        /// <summary>
        /// The automatic tags: a title pattern (case does not matter), and the tag that a matching title gets.
        /// If the file does not exist, a default file is made. Bash: ConfigFile_AUTOTAGS.
        /// </summary>
        /// <returns>The automatic tags, or null if the file is not a valid associative array (the error is logged).</returns>
        public IReadOnlyDictionary<string, string>? ConfigFileAutoTags()
        {
            return ReadArrayFile(FileAutoTags, "autotags", "Autotags",
                "# Set of words or regex patterns that, if found in a media title, add the tag given as the value.\ndeclare -A autotags=(\n)\n");
        }

        private string DataFile(string name)
        {
            return Path.Combine(_config.Data, name);
        }

        // The data files assign one variable (name=( ... ) or declare -A name=( ... )). A file in the old format (one entry
        // per line, or only the parentheses of a dictionary) still reads; only Bash converts it.
        private IReadOnlyList<string>? ReadConfigFile(string path, string name)
        {
            if (!File.Exists(path))
            {
                _log.LogError("Configuration file not found: " + path);
                return null;
            }
            if (!Config.CanRead(path))
            {
                _log.LogError("Configuration file cannot be read: " + path);
                return null;
            }

            string text = File.ReadAllText(path);
            if (!ShellSyntax.HasArrayAssignment(text, name))
                return ReadDataFile(path);

            var errors = new List<string>();
            IReadOnlyList<string>? list = ShellSyntax.ParseArrayAssignment(text, name, _config.Variable, errors);
            if (list == null)
            {
                _log.LogError("Configuration file is not a valid list: " + path);
                foreach (string error in errors)
                    _log.LogError(path + ": " + error);
            }
            return list;
        }

        private IReadOnlyDictionary<string, string>? ReadArrayFile(string path, string name, string title, string defaultText)
        {
            if (!File.Exists(path))
            {
                _log.LogVerbose(title + " file does not exist. Creating default...");
                File.WriteAllText(path, defaultText);
            }

            var errors = new List<string>();
            string text = File.ReadAllText(path);
            IReadOnlyDictionary<string, string>? array = ShellSyntax.HasArrayAssignment(text, name)
                ? ShellSyntax.ParseAssociativeArrayAssignment(text, name, _config.Variable, errors)
                : ShellSyntax.ParseAssociativeArray(text, _config.Variable, errors);
            if (array == null)
            {
                _log.LogError(title + " file is not a valid associative array: " + path);
                foreach (string error in errors)
                    _log.LogError(path + ": " + error);
                return null;
            }
            _log.LogVerbose(title + ": " + array.Count);
            return array;
        }

        // Bash: grep -Eq PATTERN <<< "". An invalid pattern does not match.
        private static bool MatchesEmpty(string pattern)
        {
            try
            {
                return ExtendedRegex.IsMatch(string.Empty, pattern);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        // Bash: [ FILE1 -ef FILE2 ]. True if both names are the same file (the same device and inode).
        private static bool SameFile(string first, string second)
        {
            var start = new ProcessStartInfo("stat")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (string argument in new[] { "-L", "--format=%d:%i", "--", first, second })
                start.ArgumentList.Add(argument);

            try
            {
                using (Process? process = Process.Start(start))
                {
                    if (process == null)
                        return false;
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        return false;
                    string[] ids = output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    return ids.Length == 2 && ids[0] == ids[1];
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }
    }
}
