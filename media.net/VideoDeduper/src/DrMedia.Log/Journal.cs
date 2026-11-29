using System;
using System.IO;

namespace DrMedia.Log
{
    /// <summary>Selects the log for the current system.</summary>
    public static class Journal
    {
        /// <summary>
        /// The environment variable with the location of the log. It can be a file, or a
        /// directory for <see cref="DefaultLogFileName"/>. If it is set, the log is this file on
        /// all systems.
        /// </summary>
        public const string LogPathVariable = "DRMEDIA_LOG";

        /// <summary>The name of the log file if it is not in the system log.</summary>
        public const string DefaultLogFileName = "DRMEDIA.log";

        /// <summary>
        /// Opens the log for the current system:
        /// <list type="number">
        /// <item>If DRMEDIA_LOG is set, the file in that location.</item>
        /// <item>If not, the system log: the systemd journal on Linux, and the Application
        /// event log on Windows.</item>
        /// <item>If the system does not have a log of these types, or if the system log does not
        /// accept an entry, DRMEDIA.log in the home directory.</item>
        /// </list>
        /// </summary>
        /// <param name="identifier">The name of the program, which each entry shows.</param>
        public static IJournal Open(string identifier)
        {
            return Open(identifier, Environment.GetEnvironmentVariable(LogPathVariable),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), OpenSystemLog(identifier));
        }

        internal static IJournal Open(string identifier, string? logPath, string homeDirectory, IJournal? systemLog)
        {
            if (!string.IsNullOrWhiteSpace(logPath))
            {
                // A directory (that exists, or that ends with a separator) gets the default file name.
                if (Directory.Exists(logPath) || Path.EndsInDirectorySeparator(logPath))
                    logPath = Path.Combine(logPath, DefaultLogFileName);
                return new FileJournal(identifier, logPath);
            }

            var file = new FileJournal(identifier, Path.Combine(homeDirectory, DefaultLogFileName));
            return systemLog == null ? (IJournal)file : new FallbackJournal(systemLog, file);
        }

        private static IJournal? OpenSystemLog(string identifier)
        {
            if (OperatingSystem.IsLinux())
                return new SystemdJournal(identifier);
            if (OperatingSystem.IsWindows())
                return new WindowsEventLog(identifier);
            return null;
        }
    }

    /// <summary>Writes to a second journal if the first does not accept an entry.</summary>
    internal sealed class FallbackJournal : IJournal
    {
        public FallbackJournal(IJournal primary, IJournal fallback)
        {
            Primary = primary ?? throw new ArgumentNullException(nameof(primary));
            Fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
        }

        public IJournal Primary { get; }

        public IJournal Fallback { get; }

        public void Write(JournalEntry entry)
        {
            try
            {
                Primary.Write(entry);
            }
            catch (JournalException primaryError)
            {
                try
                {
                    Fallback.Write(entry);
                }
                catch (JournalException fallbackError)
                {
                    throw new JournalException(primaryError.Message + " " + fallbackError.Message, fallbackError);
                }
            }
        }
    }
}
