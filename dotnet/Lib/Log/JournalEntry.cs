using System;
using System.Collections.Generic;

namespace DrDotNet.Lib.Log
{
    /// <summary>Message priorities, from the syslog standard (RFC 5424). Lower numbers are more severe.</summary>
    public enum JournalPriority
    {
        /// <summary>The system is unusable.</summary>
        Emergency = 0,
        /// <summary>Action must be taken immediately.</summary>
        Alert = 1,
        /// <summary>Critical condition.</summary>
        Critical = 2,
        /// <summary>Error condition.</summary>
        Error = 3,
        /// <summary>Warning condition.</summary>
        Warning = 4,
        /// <summary>Normal, but significant, condition.</summary>
        Notice = 5,
        /// <summary>Informational message.</summary>
        Informational = 6,
        /// <summary>Debug message.</summary>
        Debug = 7,
    }

    /// <summary>
    /// One entry for the system journal: a message (which can have more than one line),
    /// a priority, and optional structured fields that journalctl can filter on
    /// (for example: journalctl DEDUPE_DECISION=duplicate).
    /// </summary>
    public sealed class JournalEntry
    {
        private readonly Dictionary<string, string> _fields = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Creates a journal entry.</summary>
        /// <param name="message">The message text. It can contain line breaks.</param>
        /// <param name="priority">The message priority.</param>
        public JournalEntry(string message, JournalPriority priority = JournalPriority.Informational)
        {
            Message = message ?? throw new ArgumentNullException(nameof(message));
            Priority = priority;
        }

        /// <summary>The message text.</summary>
        public string Message { get; }

        /// <summary>The message priority.</summary>
        public JournalPriority Priority { get; }

        /// <summary>The structured fields, in addition to the message and the priority.</summary>
        public IReadOnlyDictionary<string, string> Fields => _fields;

        /// <summary>Adds or replaces a structured field.</summary>
        /// <param name="name">
        /// The field name. journald permits only upper-case letters, digits, and underscores,
        /// and the name must not start with an underscore or a digit (those names are reserved or invalid).
        /// </param>
        /// <param name="value">The field value. It can contain line breaks.</param>
        /// <returns>This entry, so that calls can be chained.</returns>
        public JournalEntry SetField(string name, string value)
        {
            if (!IsValidFieldName(name))
                throw new ArgumentException($"Not a valid journal field name: '{name}'", nameof(name));
            if (name == "MESSAGE" || name == "PRIORITY")
                throw new ArgumentException($"Field '{name}' is set from the constructor.", nameof(name));

            _fields[name] = value ?? throw new ArgumentNullException(nameof(value));
            return this;
        }

        private static bool IsValidFieldName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 64)
                return false;
            if (name[0] == '_' || char.IsDigit(name[0]))
                return false;
            foreach (char c in name)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok)
                    return false;
            }
            return true;
        }
    }
}
