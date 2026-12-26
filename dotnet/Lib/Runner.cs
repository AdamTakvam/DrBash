using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using DrDotNet.Lib.Log;

namespace DrDotNet.Lib
{
    /// <summary>The privileges for a command. Bash: the -u and -r options of Run.</summary>
    public enum RunMode
    {
        /// <summary>As root if the user can use sudo, otherwise as the user. Bash: no option.</summary>
        Auto,

        /// <summary>As the user. Bash: -u.</summary>
        User,

        /// <summary>As root with sudo. If the user cannot use sudo, as the user (with a verbose warning). Bash: -r.</summary>
        Root,
    }

    /// <summary>
    /// <see cref="Runner.Require"/> stopped the program. Bash: Require exits the script. The program must exit with <see cref="ExitCode"/>.
    /// </summary>
    public sealed class RequireException : Exception
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="exitCode">The exit status for the program.</param>
        /// <param name="message">The reason.</param>
        public RequireException(int exitCode, string message)
            : base(message)
        {
            ExitCode = exitCode;
        }

        /// <summary>The exit status for the program: 0 (-die and the package is missing), 1 (the installation failed) or 2 (no such package).</summary>
        public int ExitCode { get; }
    }

    /// <summary>
    /// Runs commands as the user or as root, finds commands, and installs packages. Port of lib/run.sh.
    /// </summary>
    /// <remarks>
    /// <para>The Bash file is run.sh, but a C# class cannot have a member with its own name (Run.Run), so the class is Runner.</para>
    /// <para>Only files can be found and run. Bash also runs shell functions, aliases and builtins, which a C# program does not have.</para>
    /// <para>Verbose mode writes the command to the standard error. Debug mode writes it and does not run it (status 0).</para>
    /// </remarks>
    public sealed class Runner
    {
        private const int XOk = 1;

        private static readonly string[] RootVariables =
        {
            "MEDIAUSER", "MEDIAGROUP", "HOME", "XDG_DATA_HOME", "XDG_CONFIG_HOME", "LANG", "LANGUAGE", "COLOR", "VERBOSE", "DEBUG", "QUIET",
        };

        private readonly Logger _log;
        private readonly Config _config;

        /// <summary>Creates a runner.</summary>
        /// <param name="log">The logger. Its Quiet, Verbose and Debug modes apply to the commands.</param>
        /// <param name="config">The configuration, for DRB_BIN, DRB_SRC and DRB_LIB.</param>
        public Runner(Logger log, Config config)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// Runs a command. Each argument goes to the command as it is: no quoting, splitting or expansion. The command uses the
        /// standard output and error of this program. In quiet mode, its standard output is discarded. Bash: Run.
        /// </summary>
        /// <param name="mode">The privileges.</param>
        /// <param name="command">The command: a name in the PATH, or a path (see <see cref="FindCmd"/>).</param>
        /// <param name="args">The arguments.</param>
        /// <returns>The exit status of the command, 98 if the command is not found, or 99 if the command is empty.</returns>
        public int Run(RunMode mode, string command, params string[] args)
        {
            string unused;
            return Execute(mode, command, args, read: false, out unused);
        }

        /// <summary>
        /// Runs a command and gives its standard output. Bash: $(Run ...). Unlike Bash, quiet mode does not discard the output
        /// that the caller reads.
        /// </summary>
        /// <param name="mode">The privileges.</param>
        /// <param name="output">The standard output of the command. Empty if it did not run.</param>
        /// <param name="command">The command.</param>
        /// <param name="args">The arguments.</param>
        /// <returns>The exit status of the command, 98 if the command is not found, or 99 if the command is empty.</returns>
        public int RunRead(RunMode mode, out string output, string command, params string[] args)
        {
            return Execute(mode, command, args, read: true, out output);
        }

        /// <summary>
        /// Runs a command line with bash -c, so pipes, redirections and expansions work. Bash: Run with the command on stdin.
        /// </summary>
        /// <param name="mode">The privileges.</param>
        /// <param name="line">The command line.</param>
        /// <returns>The exit status, or 99 if the line is empty.</returns>
        public int RunLine(RunMode mode, string line)
        {
            if (string.IsNullOrEmpty(line))
                return 99;
            bool root = UseRoot(mode);
            string unused;
            return Start(root, "bash", new[] { "-c", line }, read: false, out unused, isLine: true);
        }

        /// <summary>
        /// Makes sure that packages are installed. A missing package is installed with sudo apt-get. Bash: Require.
        /// </summary>
        /// <param name="packages">The package names. "-die" means: from here on, stop the program if a package is missing, and do not install it.</param>
        /// <returns>0, 99 if no package is given, or 98 if apt is not installed.</returns>
        /// <exception cref="RequireException">A package is missing and cannot be installed, or "-die" was given (Bash: exit).</exception>
        public int Require(params string[] packages)
        {
            if (packages == null || packages.Length == 0 || string.IsNullOrEmpty(packages[0]))
            {
                _log.LogError("No package name specified!");
                return 99;
            }
            if (FindInPath("apt") == null)
            {
                _log.LogError("apt is not installed!");
                return 98;
            }

            bool die = false;
            foreach (string package in packages)
            {
                if (package == "-die")
                {
                    die = true;
                    continue;
                }
                // Fixed bug: Bash used the name as a grep pattern (^$pkg/), so a name like libstdc++6 did not match itself.
                if (AptList("--installed").Any(line => line.StartsWith(package + "/", StringComparison.Ordinal)))
                    continue;

                if (die)
                {
                    _log.LogVerbose(package + " not installed. Aborting...");
                    throw new RequireException(0, package + " not installed.");
                }

                _log.Log("Updating packages. Please wait...");
                RunQuietly("sudo", "apt", "update");
                if (!AptList().Any(line => line.StartsWith(package + "/", StringComparison.Ordinal)))
                {
                    _log.LogError("Package " + package + " is not installed and does not exist in configured repositories.");
                    throw new RequireException(2, "Package " + package + " does not exist.");
                }
                _log.Log("Installing required package: " + package);
                if (RunQuietly("sudo", "apt-get", "install", "-y", package) != 0)
                    throw new RequireException(1, "Package " + package + " failed to install.");
            }
            return 0;
        }

        /// <summary>The same as <see cref="Require"/>. Bash: Requires.</summary>
        /// <param name="packages">The package names.</param>
        public int Requires(params string[] packages)
        {
            return Require(packages);
        }

        /// <summary>Tells if <see cref="Run"/> can find a command. Bash: CanRun.</summary>
        /// <param name="command">The command.</param>
        public bool CanRun(string? command)
        {
            return FindCmd(command) != null;
        }

        /// <summary>
        /// Finds an executable file. Text after a space in the name (parameters) is ignored. A command with a directory must
        /// be at that place. A name is looked for in the PATH, the current directory, DRB_BIN, DRB_SRC (with subdirectories),
        /// and DRB_LIB (also NAME.sh). A DRB_ variable that is not set is skipped. Bash: _Run_FindCmd.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>The path to run (a name in the PATH gives the full path, because sudo does not use our PATH), or null.</returns>
        public string? FindCmd(string? command)
        {
            if (string.IsNullOrEmpty(command))
                return null;

            int slash = command.LastIndexOf('/');
            string directory = slash < 0 ? string.Empty : command.Substring(0, slash + 1);
            string[] nameBits = command.Substring(slash + 1).Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string name = nameBits.Length > 0 ? nameBits[0] : string.Empty;
            string cmd = directory + name;
            _log.LogDebugError("FindCmd(): cmd = " + cmd);

            if (directory.Length > 0)
            {
                if (IsExecutable(cmd))
                    return cmd;
                _log.LogVerboseError("FindCmd() Error: The fully-qualified executable " + cmd + " does not exist!");
                return null;
            }
            if (name.Length == 0)
                return null;

            string? inPath = FindInPath(name);
            if (inPath != null)
                return inPath;

            if (IsExecutable("./" + name))
                return "./" + name;

            string? bin = _config.Variable("DRB_BIN");
            if (!string.IsNullOrEmpty(bin) && IsExecutable(bin + "/" + name))
                return bin + "/" + name;

            string? src = _config.Variable("DRB_SRC");
            if (!string.IsNullOrEmpty(src) && Directory.Exists(src))
            {
                string? match = FindInTree(src, name);
                if (match != null)
                {
                    _log.LogVerboseError("FindCmd(): The best last-ditch effort to find " + name + " is " + match + ". I hope we're right...");
                    return match;
                }
            }

            string? lib = _config.Variable("DRB_LIB");
            if (!string.IsNullOrEmpty(lib))
            {
                if (IsExecutable(lib + "/" + name))
                    return lib + "/" + name;
                if (IsExecutable(lib + "/" + name + ".sh"))
                    return lib + "/" + name + ".sh";
            }

            _log.LogVerboseError("FindCmd() Error: All efforts to locate the executable " + name + " have failed!");
            return null;
        }

        private int Execute(RunMode mode, string command, string[] args, bool read, out string output)
        {
            output = string.Empty;
            if (args == null)
                throw new ArgumentNullException(nameof(args));
            if (string.IsNullOrEmpty(command))
                return 99;

            bool root = UseRoot(mode);
            string? resolved = FindCmd(command);
            if (resolved == null)
            {
                _log.LogError("Run() Error: Command not found: " + command);
                return 98;
            }
            return Start(root, resolved, args, read, out output);
        }

        private bool UseRoot(RunMode mode)
        {
            switch (mode)
            {
                case RunMode.User:
                    return false;
                case RunMode.Root:
                    if (General.CanSudo())
                        return true;
                    _log.LogVerboseError("Run() Warning: Root-level execution requested by program, but user doesn't have sudo permissions. Attempting to execute command as user: "
                        + Environment.UserName + "...");
                    return false;
                default:
                    return General.HasSudo();
            }
        }

        private int Start(bool root, string file, IReadOnlyList<string> args, bool read, out string output, bool isLine = false)
        {
            output = string.Empty;
            var command = new List<string>();
            if (root && !isLine)
                command.Add("sudo");
            command.Add(file);
            command.AddRange(args);
            if (root && isLine)
                command[2] = "sudo " + command[2];

            if (root)
                _log.LogVerbose(Colors.ColorText("LRED", "Executing command with elevated privileges"));
            else
                _log.LogVerbose("Executing command with user privileges");

            _log.LogVerboseError("> " + string.Join(" ", command.Select(ShellSyntax.Quote)) + " ");
            if (_log.Debug)
            {
                _log.LogDebugError("Run(): Not executing " + command[0] + " because DEBUG mode is activated.");
                return 0;
            }

            // Not in the logged command: the variables make it unreadable.
            if (root && isLine)
                command[2] = "sudo env " + string.Concat(RootEnvironment(Environment.GetEnvironmentVariables()).Select(v => ShellSyntax.Quote(v) + " ")) + args[1];
            else if (root)
                command.InsertRange(1, new[] { "env" }.Concat(RootEnvironment(Environment.GetEnvironmentVariables())));

            var start = new ProcessStartInfo(command[0]) { UseShellExecute = false };
            for (int i = 1; i < command.Count; i++)
                start.ArgumentList.Add(command[i]);
            start.RedirectStandardOutput = read || _log.Quiet;

            try
            {
                using (Process process = Process.Start(start)!)
                {
                    if (start.RedirectStandardOutput)
                    {
                        string text = process.StandardOutput.ReadToEnd();
                        if (read)
                            output = text;
                    }
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
            catch (Win32Exception e)
            {
                _log.LogError("Run() Error: " + command[0] + ": " + e.Message);
                return 126;
            }
        }

        /// <summary>
        /// The variables that a command needs when it runs as root, as NAME=VALUE: the settings of Dr. Bash, HOME, language and
        /// logging mode. sudo resets the environment, and not every sudo has -E (sudo-rs does not). Bash: _Run_RootEnv.
        /// </summary>
        /// <param name="environment">The environment of this program.</param>
        internal static List<string> RootEnvironment(IDictionary environment)
        {
            return environment.Cast<DictionaryEntry>()
                .Select(entry => (Name: (string)entry.Key, Value: (string?)entry.Value))
                .Where(v => v.Name.StartsWith("DRB_", StringComparison.Ordinal) || v.Name.StartsWith("LC_", StringComparison.Ordinal) || RootVariables.Contains(v.Name))
                .OrderBy(v => v.Name, StringComparer.Ordinal)
                .Select(v => v.Name + "=" + v.Value)
                .ToList();
        }

        private static int RunQuietly(string file, params string[] args)
        {
            var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true };
            foreach (string arg in args)
                start.ArgumentList.Add(arg);
            using (Process process = Process.Start(start)!)
            {
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static IEnumerable<string> AptList(params string[] options)
        {
            var start = new ProcessStartInfo("apt") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("list");
            foreach (string option in options)
                start.ArgumentList.Add(option);
            using (Process process = Process.Start(start)!)
            {
                process.ErrorDataReceived += (sender, e) => { };
                process.BeginErrorReadLine();
                string text = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return text.Split('\n');
            }
        }

        /// <summary>The first executable file with the name in the PATH, as a full path. Bash: type -P.</summary>
        private static string? FindInPath(string name)
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string entry in path.Split(':'))
            {
                string candidate = Path.Combine(entry.Length == 0 ? Directory.GetCurrentDirectory() : entry, name);
                if (File.Exists(candidate) && IsExecutable(candidate))
                    return Path.GetFullPath(candidate);
            }
            return null;
        }

        /// <summary>The first executable regular file with the name under a directory. Bash: find DIR/ -executable -type f -name NAME | head -1.</summary>
        private static string? FindInTree(string root, string name)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                MatchCasing = MatchCasing.CaseSensitive,
            };
            foreach (string file in Directory.EnumerateFiles(root, name, options))
            {
                if (IsExecutable(file))
                    return file;
            }
            return null;
        }

        /// <summary>Tells if the current user may execute the path. Bash: [ -x PATH ].</summary>
        private static bool IsExecutable(string path)
        {
            return access(path, XOk) == 0;
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int access([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int mode);
    }
}
