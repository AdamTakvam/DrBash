using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;

namespace DrMedia.Lib
{
    /// <summary>
    /// Playlists for Windows clients, and the conversion of server paths to client paths. Port of media.lib/playlist.sh.
    /// </summary>
    /// <remarks>
    /// The Bash globals PLAYLIST_STRICT, PLAYLIST_TITLE, PLAYLIST_FILE and PLAYLIST_WINFILE are properties; the first three
    /// start from the environment. Bash passes the files and the mappings as array names; here they are collections.
    /// </remarks>
    public sealed class Playlist
    {
        /// <summary>The Samba configuration file. Bash: the confFile of _GetShareMap.</summary>
        public const string DefaultSambaConfigFile = "/etc/samba/smb.conf";

        private const string Ext = "m3u8";

        private static readonly Regex DriveLetterLine = new Regex(@"^# DriveLetter: (\\\\.*\S|[A-Za-z][A-Za-z0-9+.-]*://.*\S|[A-Z])", RegexOptions.CultureInvariant);
        private static readonly Regex PathLine = new Regex(@"^\s*path\s*=\s*(.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex UrlRoot = new Regex(@"^[A-Za-z][A-Za-z0-9+.-]*://", RegexOptions.CultureInvariant);
        private static readonly Regex DriveRoot = new Regex(@"^([A-Za-z]):?\\?$", RegexOptions.CultureInvariant);

        private readonly Logger _log;
        private readonly Config _config;
        private readonly Runner _runner;
        private readonly Input _input;

        /// <summary>Creates the playlist functions.</summary>
        /// <param name="log">The logger.</param>
        /// <param name="config">The configuration: HOME and the PLAYLIST_ variables.</param>
        /// <param name="runner">The runner, to install samba (Require) and to set the tab stops of the help.</param>
        /// <param name="input">The input, for the question before a playlist is overwritten.</param>
        /// <param name="sambaConfigFile">The Samba configuration file to read the drive letters from.</param>
        public Playlist(Logger log, Config config, Runner runner, Input input, string sambaConfigFile = DefaultSambaConfigFile)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            SambaConfigFile = sambaConfigFile ?? throw new ArgumentNullException(nameof(sambaConfigFile));
            RequirePackage = _runner.Require;
            PlaylistStrict = !string.IsNullOrEmpty(config.Variable("PLAYLIST_STRICT"));
            PlaylistTitle = config.Variable("PLAYLIST_TITLE") ?? string.Empty;
            PlaylistFile = config.Variable("PLAYLIST_FILE") ?? string.Empty;
        }

        /// <summary>The Samba configuration file that <see cref="GetShareMap"/> reads.</summary>
        public string SambaConfigFile { get; }

        /// <summary>Stop <see cref="CreatePlaylist"/> at a file without a mapping (otherwise the file is skipped). Bash: PLAYLIST_STRICT.</summary>
        public bool PlaylistStrict { get; set; }

        /// <summary>The title of the playlist. Empty: "playlist". Bash: PLAYLIST_TITLE.</summary>
        public string PlaylistTitle { get; set; }

        /// <summary>
        /// Where <see cref="CreatePlaylist"/> writes: a directory, or a file name ending in .m3u8 (in the default directory if it
        /// has no path). Empty: the default directory and the title. After a playlist is created, its full file name.
        /// Bash: PLAYLIST_FILE.
        /// </summary>
        public string PlaylistFile { get; set; }

        /// <summary>The client path of the playlist that was created last, or its server path if no mapping covers it. Bash: PLAYLIST_WINFILE.</summary>
        public string PlaylistWinFile { get; private set; } = string.Empty;

        // Installs a package (Runner.Require). Tests replace it, so that they do not install samba.
        internal Func<string[], int> RequirePackage { get; set; }

        /// <summary>Writes the help for playlists and drive mappings. Bash: PlaylistHelp.</summary>
        public void PlaylistHelp()
        {
            SetTabs();
            string home = _config.Variable("HOME") ?? string.Empty;
            _log.LogUnderline("PlayList Help:", false, "#");
            _log.Log("In order to generate a Windows Media Player playlist, it is necessary to have a mapping between the path to the media files on this computer and how they are mapped on the Windows computer where you wish to view the media.");
            _log.Log("Unfortunately, creation of playlists for Mac and Linux clients is not currently supported.");
            _log.Log("To create the mapping, you need sudo permissions on this server.");
            _log.Log();
            _log.LogTable(Logger.Header("IMPORTANT:") + "\tThis help is generated by a library. The application showing you this likely has its own way of specifying drive mappings.\n" +
                "  \tThe method described here is in addition to the method used by the application. Normally, you'll want to choose one or the other, not both.");
            _log.Log();
            _log.Log(Logger.Header("Usage:") + " CreatePlaylist FILES [MAPPINGS]");
            _log.Log();
            _log.LogHeader("Parameters:");
            _log.LogTable("\tFILES\tThe name of an array defined in the caller's scope containing a list of files to include in the playlist.\n" +
                "  \tMAPPINGS\t(optional) The name of an associative array (declare -A) containing a mapping of paths to drive letters.");
            _log.Log();
            _log.LogHeader("Environment Variables:");
            _log.LogTable("\tPLAYLIST_STRICT\tSet to any value to have playlist generation be cancelled if a file is encountered for which there is no mount path (default: skip that file)\n" +
                "  \tPLAYLIST_TITLE\tThe name/title of the playlist\n" +
                "  \tPLAYLIST_FILE\tThe fully-qualified file name to save the playlist as (without extension). \n" +
                "  \t\tIf not specified, the path will be assumed to be: " + home + "/Videos/Playlists\n" +
                "  \t\tIf not specified, the file name will be $PLAYLIST_TITLE.m3u8.\n" +
                "  \t\tNote: This value will be replaced with the fully-qualified file name of the new playlist once generated.");
            _log.Log();
            _log.LogHeader("Document mapping:");
            _log.Log("1. Run: sudo vim /etc/samba/smb.conf");
            _log.Log("2. Scroll to the last section in the file where the shares are defined.");
            _log.Log("3. On the line immediately above the share name (in square braces), add a comment:");
            _log.Log("\t# DriveLetter: [letter]");
            _log.Log("   or, if your clients don't map drives: # DriveLetter: \\\\[server]\\[share]");
            _log.Log("4. Repeat for all volumes you have mapped");
            _log.Log();
            _log.LogHeader("Example:");
            _log.Log("\t# DriveLetter: Z");
            _log.Log("\t[media]");
            _log.Log("\tpath = /var/media");
            _log.Log();
            _log.LogHeader("Notes:");
            _log.Log("\t* If you have multiple clients that you want to make playlists for, it is necessary that they all map the same shares to the same drives.");
            _log.Log("\t* This is a last-ditch help message coming to you from a library. Whichever script you ran this from has the ability to specify share mappings in any way it wants to, but evidently chose not to. So if this seems prohibitively rigid to you, take it up with the people who wrote the script you're using.");
        }

        /// <summary>
        /// Reads the client paths of the Samba shares: a "# DriveLetter: Z" comment applies to the next "path =" line. In place
        /// of the drive letter, it can have a UNC path (\\server\share) or a URL.
        /// Writes each mapping. Bash: _GetShareMap.
        /// </summary>
        /// <remarks>Bash bug fixed: spaces at the end of a path line were part of the path.</remarks>
        /// <param name="pathMap">Receives the mappings: server path → drive letter.</param>
        /// <returns>0 if there is a mapping, 1 if there is none (or no Samba configuration file), or 99 if no map is given.</returns>
        public int GetShareMap(IDictionary<string, string>? pathMap)
        {
            if (pathMap == null)
                return 99;

            if (File.Exists(SambaConfigFile))
            {
                string currentDrive = string.Empty;
                foreach (string line in File.ReadLines(SambaConfigFile))
                {
                    Match drive = DriveLetterLine.Match(line);
                    Match path = PathLine.Match(line);
                    if (drive.Success)
                    {
                        _log.LogVerbose("Found drive letter in " + SambaConfigFile + ": " + drive.Groups[1].Value);
                        currentDrive = drive.Groups[1].Value;
                    }
                    else if (path.Success)
                    {
                        string value = path.Groups[1].Value.TrimEnd();
                        _log.LogVerbose("Found path in " + SambaConfigFile + ": " + value);
                        if (currentDrive.Length > 0)
                        {
                            pathMap[value] = currentDrive;
                            currentDrive = string.Empty;
                        }
                    }
                }

                foreach (KeyValuePair<string, string> map in pathMap)
                    _log.Log("Drive Mapping: " + map.Value + " = " + map.Key);
            }

            return pathMap.Count == 0 ? 1 : 0;
        }

        /// <summary>Tells if the Samba configuration has a mapping, without writing anything.</summary>
        public bool HasShareMap()
        {
            return File.Exists(SambaConfigFile) && File.ReadLines(SambaConfigFile).Any(line => DriveLetterLine.IsMatch(line));
        }

        /// <summary>Tells if a client root is a URL (https://server/videos), not a drive letter or a UNC path. Bash: IsUrlRoot.</summary>
        /// <param name="root">The client root.</param>
        public static bool IsUrlRoot(string? root)
        {
            return root != null && UrlRoot.IsMatch(root);
        }

        /// <summary>
        /// Installs samba if a client root is a drive letter or a UNC path: a client reaches those only through a Samba share.
        /// Bash: RequireSamba.
        /// </summary>
        /// <param name="roots">The client roots of the mappings in use.</param>
        /// <exception cref="RequireException">samba cannot be installed (Bash: the script exits).</exception>
        public void RequireSamba(IEnumerable<string> roots)
        {
            if (roots == null)
                return;
            if (roots.Any(root => !IsUrlRoot(root)))
                RequirePackage(new[] { "samba" });
        }

        /// <summary>
        /// Converts a path on this server to the path that a client uses for the same file. A mapping covers a file if the
        /// file is in its folder (at a folder boundary; "/" covers all files). Bash: GetWinPath.
        /// </summary>
        /// <remarks>Bash took the first mapping in the (random) order of the associative array; the port takes the longest
        /// server path that covers the file, so that the result does not change from run to run.</remarks>
        /// <param name="shareMap">Server paths → client roots. A client root is a drive letter (Z, Z: or Z:\), a UNC path
        /// (\\server\share) or a URL (https://server/videos).</param>
        /// <param name="linuxPath">The server path of the file.</param>
        /// <param name="winPath">The client path: Z:\sub\a.mp4, \\server\share\sub\a.mp4 or https://server/videos/sub/a.mp4. Empty if none.</param>
        /// <returns>0, 1 if no mapping covers the file, or 99 if no map is given.</returns>
        public static int GetWinPath(IReadOnlyDictionary<string, string>? shareMap, string? linuxPath, out string winPath)
        {
            winPath = string.Empty;
            if (shareMap == null)
                return 99;
            string file = linuxPath ?? string.Empty;

            string? bestRoot = null;
            string target = string.Empty;
            foreach (KeyValuePair<string, string> map in shareMap)
            {
                string root = map.Key.EndsWith("/", StringComparison.Ordinal) ? map.Key.Substring(0, map.Key.Length - 1) : map.Key;
                if (!file.StartsWith(root + "/", StringComparison.Ordinal))
                    continue;
                if (bestRoot == null || root.Length > bestRoot.Length)
                {
                    bestRoot = root;
                    target = map.Value;
                }
            }
            if (bestRoot == null)
                return 1;

            string rest = file.Substring(bestRoot.Length + 1);
            Match drive = DriveRoot.Match(target);
            if (IsUrlRoot(target))
                winPath = (target.EndsWith("/", StringComparison.Ordinal) ? target.Substring(0, target.Length - 1) : target) + "/" + rest;
            else if (drive.Success)
                winPath = drive.Groups[1].Value + ":\\" + rest.Replace('/', '\\');
            else
                winPath = (target.EndsWith("\\", StringComparison.Ordinal) ? target.Substring(0, target.Length - 1) : target) + "\\" + rest.Replace('/', '\\');
            return 0;
        }

        /// <summary>
        /// Writes a playlist (.m3u8, UTF-8 with a byte order mark, CRLF line ends) with the client paths of the files.
        /// Sets <see cref="PlaylistFile"/> and <see cref="PlaylistWinFile"/>. Bash: CreatePlaylist.
        /// </summary>
        /// <remarks>
        /// <para>The playlist is written in one step, after all paths are converted. Bash bugs fixed: with PLAYLIST_STRICT, a
        /// file without a mapping left a partial playlist; with no file on a mapped share, an existing playlist that the user
        /// chose to overwrite was deleted.</para>
        /// <para>The overwrite question goes to the standard error (<see cref="Input.ReadChar"/>); Bash wrote it to the standard output.</para>
        /// </remarks>
        /// <param name="files">The media files (server paths).</param>
        /// <param name="shareMap">Server paths → client roots (see <see cref="GetWinPath"/>). Null: the drive letters in the
        /// Samba configuration (<see cref="GetShareMap"/>).</param>
        /// <returns>0 if the playlist is created; 1 if there is no mapping in the Samba configuration (the help is written), no
        /// file is on a mapped share, or the file cannot be written; 2 if the user does not overwrite the playlist, or
        /// <see cref="PlaylistStrict"/> is set and a file has no mapping; 20 if the map is empty; 99 if no files are given.</returns>
        /// <exception cref="RequireException">samba is needed and cannot be installed.</exception>
        public int CreatePlaylist(IReadOnlyList<string>? files, IReadOnlyDictionary<string, string>? shareMap = null)
        {
            if (files == null)
                return 99;

            if (shareMap == null)
            {
                var samba = new Dictionary<string, string>();
                if (GetShareMap(samba) != 0)
                {
                    PlaylistHelp();
                    return 1;
                }
                shareMap = samba;
            }

            if (shareMap.Count == 0)
            {
                _log.LogError(Colors.ColorText("LRED", "FATAL: No drive mapping could be inferred through any available means."));
                return 20;
            }

            RequireSamba(shareMap.Values);

            foreach (KeyValuePair<string, string> map in shareMap)
                _log.LogVerbose(map.Key + " → " + map.Value);

            string title = string.IsNullOrEmpty(PlaylistTitle) ? "playlist" : PlaylistTitle;
            string outFile;
            if (!GetPlaylistFile(title, out outFile))
                return 2;

            var playlist = new StringBuilder();
            playlist.Append("#EXTM3U\r\n");
            playlist.Append('#').Append(title).Append('.').Append(Ext).Append("\r\n");
            bool fileAdded = false;
            foreach (string file in files)
            {
                string winPath;
                if (GetWinPath(shareMap, file, out winPath) == 0)
                {
                    playlist.Append(winPath).Append("\r\n");
                    fileAdded = true;
                }
                else
                {
                    _log.LogError(Colors.ColorText("LRED", "File " + file + " is in a location with no mapping from Windows clients [skipping]"));
                    if (PlaylistStrict)
                        return 2;
                }
            }

            if (!fileAdded)
            {
                _log.LogError("The playlist failed to be created because none of the selected files are on Windows-mapped shares.");
                return 1;
            }

            if (!WritePlaylist(outFile, playlist.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
                return 1;

            PlaylistFile = outFile;
            string winFile;
            PlaylistWinFile = GetWinPath(shareMap, outFile, out winFile) == 0 ? winFile : outFile;
            return 0;
        }

        /// <summary>
        /// Creates a playlist for this computer (VLC, mpv and so on): the files as they are, UTF-8 without a byte order mark. It
        /// needs no mapping and no Samba. Sets <see cref="PlaylistFile"/>. Bash: CreateLocalPlaylist.
        /// </summary>
        /// <param name="files">The media files.</param>
        /// <returns>0 if the playlist is created; 1 if it cannot be written; 2 if the user does not overwrite the playlist;
        /// 99 if no files are given.</returns>
        public int CreateLocalPlaylist(IReadOnlyList<string>? files)
        {
            if (files == null)
                return 99;
            string outFile;
            if (!GetPlaylistFile(string.IsNullOrEmpty(PlaylistTitle) ? "playlist" : PlaylistTitle, out outFile))
                return 2;
            if (!WritePlaylist(outFile, LocalPlaylist(files), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                return 1;
            PlaylistFile = outFile;
            return 0;
        }

        /// <summary>
        /// Plays media files on this computer, and does not wait for the player. More than one file plays as a (temporary)
        /// playlist. Bash: WatchMedia.
        /// </summary>
        /// <param name="files">The media files.</param>
        /// <param name="player">The command of the player. It can have parameters.</param>
        /// <returns>0 if the player is started; 1 if there is no screen, no player, or no place for the playlist; 99 if no files are given.</returns>
        public int WatchMedia(IReadOnlyList<string>? files, string player)
        {
            if (files == null || files.Count == 0)
                return 99;
            if (string.IsNullOrEmpty(_config.Variable("DISPLAY")) && string.IsNullOrEmpty(_config.Variable("WAYLAND_DISPLAY")))
            {
                _log.LogError("There's no screen here to watch anything on. If you're connected with SSH, make a playlist (l) and play that on your own computer.");
                return 1;
            }

            string[] command = (player ?? string.Empty).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (command.Length == 0 || !_runner.CanRun(command[0]))
            {
                _log.LogError("The media player " + (command.Length == 0 ? string.Empty : command[0]) +
                    " is not installed. Choose another one with: drbashctl media DRB_MEDIA_PLAYER COMMAND");
                return 1;
            }

            string media = files[0];
            if (files.Count > 1)
            {
                string dir = _config.Variable("XDG_RUNTIME_DIR") ?? string.Empty;
                if (!Directory.Exists(dir))
                    dir = Directory.CreateTempSubdirectory("findvideo").FullName;
                media = Path.Combine(dir, "findvideo." + Ext);
                if (!WritePlaylist(media, LocalPlaylist(files), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                    return 1;
            }

            // Its own session, so that it stays open after the program, and keeps its messages off the prompt
            _log.LogVerbose("Starting: " + string.Join(" ", command) + " " + media);
            string line = "setsid -f " + string.Join(" ", command.Append(media).Select(ShellSyntax.Quote)) + " </dev/null >/dev/null 2>&1";
            return _runner.RunLine(RunMode.User, line) == 0 ? 0 : 1;
        }

        private static string LocalPlaylist(IEnumerable<string> files)
        {
            return "#EXTM3U\n" + string.Concat(files.Select(file => file + "\n"));
        }

        // The file name of the new playlist. Asks before it overwrites one: false if the user says no. Bash: _GetPlaylistFile.
        private bool GetPlaylistFile(string title, out string outFile)
        {
            string defaultPath = (_config.Variable("HOME") ?? string.Empty) + "/Videos/Playlists";
            if (string.IsNullOrEmpty(PlaylistFile))
                outFile = defaultPath + "/" + title + "." + Ext;
            else if (PlaylistFile.EndsWith("." + Ext, StringComparison.Ordinal))
                outFile = PlaylistFile.Contains('/', StringComparison.Ordinal) ? PlaylistFile : defaultPath + "/" + PlaylistFile;
            else
                outFile = PlaylistFile + "/" + title + "." + Ext;

            _log.LogVerbose("Attempting to write: " + outFile);

            // Don't silently overwrite an older playlist file
            if (File.Exists(outFile) || Directory.Exists(outFile))
            {
                string overwrite = _input.ReadChar(outFile + " exists! Overwrite [y/N]? ");
                _log.Log();
                if (!string.Equals(overwrite, "y", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private bool WritePlaylist(string outFile, string text, Encoding encoding)
        {
            try
            {
                string? outDir = Path.GetDirectoryName(outFile);
                if (!string.IsNullOrEmpty(outDir))
                    Directory.CreateDirectory(outDir);
                File.WriteAllText(outFile, text, encoding);
            }
            catch (UnauthorizedAccessException)
            {
                _log.LogError("Playlist creation failed: You don't have write permission to the playlist directory.");
                return false;
            }
            catch (IOException)
            {
                _log.LogError("There was an error writing the playlist file... Directory permissions seem fine. I don't know what's wrong!");
                try
                {
                    if (File.Exists(outFile))
                        File.Delete(outFile);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
                return false;
            }
            return true;
        }

        // Bash: tabs 4. It changes the tab stops of the terminal, so it runs only if the output is a terminal.
        private void SetTabs()
        {
            if (!Console.IsOutputRedirected)
                _runner.Run(RunMode.User, "tabs", "4");
        }
    }
}
