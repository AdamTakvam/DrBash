using System.Text;

namespace DrDotNet.Lib.Log
{
    /// <summary>Formats an entry as text, for logs that do not keep structured fields.</summary>
    internal static class JournalText
    {
        /// <summary>
        /// The lines of the message, then one "NAME=value" line for each field. Each line has the
        /// prefix, and ends with a line break.
        /// </summary>
        public static string Body(JournalEntry entry, string prefix = "")
        {
            var text = new StringBuilder();
            foreach (string line in entry.Message.Replace("\r\n", "\n").Split('\n'))
                text.Append(prefix).Append(line).Append('\n');

            // A line break in a field value would look like the start of a different line.
            foreach (var field in entry.Fields)
                text.Append(prefix).Append(field.Key).Append('=').Append(field.Value.Replace("\n", "\\n")).Append('\n');

            return text.ToString();
        }
    }
}
