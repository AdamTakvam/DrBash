using System;

namespace DrDotNet.Lib.Log
{
    /// <summary>Writes entries to a system log.</summary>
    public interface IJournal
    {
        /// <summary>Writes one entry.</summary>
        /// <exception cref="JournalException">The log did not accept the entry.</exception>
        void Write(JournalEntry entry);
    }

    /// <summary>A journal did not accept an entry.</summary>
    public sealed class JournalException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public JournalException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
