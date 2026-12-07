using System;
using System.Diagnostics;
using System.IO;

namespace DrDotNet.Lib
{
    /// <summary>
    /// Checks for the user and the terminal. Port of lib/general.sh.
    /// </summary>
    /// <remarks>
    /// Not ported, because they are for Bash scripts only: IsSourced, RunMain and the "unset CDPATH".
    /// </remarks>
    public static class General
    {
        /// <summary>Tells if the current user can use sudo: the user is in the group sudo or root. Bash: HasSudo.</summary>
        public static bool HasSudo()
        {
            string groups = " " + ReadGroups() + " ";
            return groups.Contains(" sudo ", StringComparison.Ordinal) || groups.Contains(" root ", StringComparison.Ordinal);
        }

        /// <summary>The same as <see cref="HasSudo"/>. Bash: CanSudo.</summary>
        public static bool CanSudo()
        {
            return HasSudo();
        }

        /// <summary>Tells if the current user is root. Bash: IsRoot.</summary>
        public static bool IsRoot()
        {
            return Environment.UserName == "root";
        }

        /// <summary>Tells if the standard output goes to a file or a pipe, not to a terminal. Bash: IsRedirected.</summary>
        public static bool IsRedirected()
        {
            return IsPiped();
        }

        /// <summary>Tells if the standard output goes to a file or a pipe, not to a terminal. Bash: IsPiped.</summary>
        public static bool IsPiped()
        {
            return Console.IsOutputRedirected;
        }

        /// <summary>
        /// Tells if a user runs the program in a terminal: the output is not piped and PS1 is set. Bash: IsInteractive.
        /// </summary>
        /// <remarks>
        /// As in Bash, PS1 is an environment variable here. The shell sets PS1 but normally does not export it, so a program
        /// does not see it, and this is false.
        /// </remarks>
        public static bool IsInteractive()
        {
            return !IsPiped() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PS1"));
        }

        /// <summary>
        /// Gives the directory of the running program, after symbolic links are resolved. Bash: GetExecPath (the directory
        /// of the script).
        /// </summary>
        /// <returns>The full path of the directory, or null if it does not exist (Bash: status 98).</returns>
        public static string? GetExecPath()
        {
            string? path = Environment.ProcessPath;
            if (string.IsNullOrEmpty(path))
                return null;
            FileSystemInfo? target = File.ResolveLinkTarget(path, returnFinalTarget: true);
            string? directory = Path.GetDirectoryName(target != null ? target.FullName : Path.GetFullPath(path));
            return directory != null && Directory.Exists(directory) ? directory : null;
        }

        private static string ReadGroups()
        {
            var start = new ProcessStartInfo("id", "-nG")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            try
            {
                using (Process process = Process.Start(start)!)
                {
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    return output.Trim();
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return string.Empty;
            }
        }
    }
}
