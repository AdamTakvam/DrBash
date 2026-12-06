using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DrDotNet.Lib.Log;

namespace DrMedia.Lib.Dedupe
{
    /// <summary>The result of one check.</summary>
    public enum CheckOutcome
    {
        /// <summary>The files agree.</summary>
        Match,
        /// <summary>The files do not agree, or the check could not be done.</summary>
        NoMatch,
        /// <summary>The settings disable the check.</summary>
        Disabled,
        /// <summary>The check was not done, because an earlier check failed or the check does not apply.</summary>
        Skipped,
    }

    /// <summary>The result of one check on a pair of files.</summary>
    public sealed class CheckResult
    {
        /// <summary>Creates a check result.</summary>
        /// <param name="name">The check name, as shown in the report.</param>
        /// <param name="outcome">The result.</param>
        /// <param name="score">The similarity score (0 to 100), for checks that calculate one.</param>
        /// <param name="detail">The values that the check compared, or why it was not done.</param>
        public CheckResult(string name, CheckOutcome outcome, int? score = null, string? detail = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Outcome = outcome;
            Score = score;
            Detail = detail;
        }

        /// <summary>The check name, as shown in the report.</summary>
        public string Name { get; }

        /// <summary>The result.</summary>
        public CheckOutcome Outcome { get; }

        /// <summary>The similarity score (0 to 100), for checks that calculate one.</summary>
        public int? Score { get; }

        /// <summary>The values that the check compared, or why it was not done.</summary>
        public string? Detail { get; }

        /// <summary>The result as one report line, for example "Frames: Match(98) [start 98, end 99]".</summary>
        public override string ToString()
        {
            string result;
            switch (Outcome)
            {
                case CheckOutcome.Match:
                    result = "Match";
                    break;
                case CheckOutcome.NoMatch:
                    result = "No Match";
                    break;
                case CheckOutcome.Disabled:
                    result = "<disabled>";
                    break;
                default:
                    result = "<skipped>";
                    break;
            }
            if (Score != null)
                result += "(" + Score.Value.ToString(CultureInfo.InvariantCulture) + ")";
            if (!string.IsNullOrEmpty(Detail))
                result += " [" + Detail + "]";
            return Name + ": " + result;
        }
    }

    /// <summary>The results of all checks on a pair of files, and the decision.</summary>
    public sealed class DedupeReport
    {
        /// <summary>Creates a report.</summary>
        public DedupeReport(string file1, string file2, IEnumerable<CheckResult> checks, bool isDuplicate)
        {
            File1 = file1 ?? throw new ArgumentNullException(nameof(file1));
            File2 = file2 ?? throw new ArgumentNullException(nameof(file2));
            Checks = (checks ?? throw new ArgumentNullException(nameof(checks))).ToList().AsReadOnly();
            IsDuplicate = isDuplicate;
        }

        /// <summary>The first file.</summary>
        public string File1 { get; }

        /// <summary>The second file.</summary>
        public string File2 { get; }

        /// <summary>The result of each check, in the order that they were done.</summary>
        public IReadOnlyList<CheckResult> Checks { get; }

        /// <summary>True if the files are duplicates.</summary>
        public bool IsDuplicate { get; }

        /// <summary>The result of a check, or null if the report does not contain it.</summary>
        public CheckResult? this[string name] => Checks.FirstOrDefault(c => c.Name == name);

        /// <summary>The report as text, one line for each check.</summary>
        public override string ToString()
        {
            var text = new StringBuilder();
            text.Append("Dedupe: \"").Append(Path.GetFileName(File1)).Append("\" \"").Append(Path.GetFileName(File2)).Append('"').Append('\n');
            foreach (CheckResult check in Checks)
                text.Append(check.ToString()).Append('\n');
            text.Append("Decision: ").Append(IsDuplicate ? "Duplicate" : "Not a duplicate");
            return text.ToString();
        }

        /// <summary>
        /// The report as a journal entry. The message is the report text. The structured fields
        /// let journalctl find entries, for example: journalctl -t VideoDeduper DEDUPE_DECISION=duplicate
        /// </summary>
        public JournalEntry ToJournalEntry()
        {
            var entry = new JournalEntry(ToString(), JournalPriority.Informational)
                .SetField("DEDUPE_FILE1", Path.GetFullPath(File1))
                .SetField("DEDUPE_FILE2", Path.GetFullPath(File2))
                .SetField("DEDUPE_DECISION", IsDuplicate ? "duplicate" : "not_duplicate");

            foreach (CheckResult check in Checks)
            {
                string key = "DEDUPE_" + new string(check.Name.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
                entry.SetField(key, check.Outcome.ToString().ToLowerInvariant());
                if (check.Score != null)
                    entry.SetField(key + "_SCORE", check.Score.Value.ToString(CultureInfo.InvariantCulture));
            }
            return entry;
        }
    }
}
