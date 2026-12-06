using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DrDotNet.Lib.Log
{
    /// <summary>Writes entries to a text file.</summary>
    /// <remarks>
    /// Each entry starts with a line that has the time, the identifier, and the priority. The
    /// lines of the message and the structured fields follow, indented by two spaces:
    /// <code>
    /// 2026-11-29T10:15:00.123-07:00 VideoDeduper info
    ///   Dedupe: "movie1.mp4" "movie2.mp4"
    ///   Decision: Duplicate
    ///   DEDUPE_DECISION=duplicate
    /// </code>
    /// </remarks>
    public sealed class FileJournal : IJournal
    {
        private static readonly string[] PriorityNames =
            { "emerg", "alert", "crit", "err", "warning", "notice", "info", "debug" };

        private readonly string _identifier;

        /// <summary>Creates a journal writer.</summary>
        /// <param name="identifier">The name of the program, at the start of each entry.</param>
        /// <param name="path">The log file. The file and its directory are made if necessary.</param>
        public FileJournal(string identifier, string path)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new ArgumentException("An identifier is necessary.", nameof(identifier));
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A path is necessary.", nameof(path));
            _identifier = identifier;
            Path = System.IO.Path.GetFullPath(path);
        }

        /// <summary>The full path of the log file.</summary>
        public string Path { get; }

        /// <inheritdoc />
        public void Write(JournalEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));

            byte[] text = Encoding.UTF8.GetBytes(Format(entry, _identifier, DateTimeOffset.Now));
            try
            {
                string? directory = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                // One write of the full entry in append mode, so that the entries of two
                // programs that write at the same time do not mix.
                using var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(text, 0, text.Length);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new JournalException($"Cannot write to the log file {Path}: {ex.Message}", ex);
            }
        }

        /// <summary>Formats an entry as text.</summary>
        internal static string Format(JournalEntry entry, string identifier, DateTimeOffset time)
        {
            return time.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture)
                + " " + identifier + " " + PriorityNames[(int)entry.Priority] + "\n"
                + JournalText.Body(entry, "  ");
        }
    }
}
