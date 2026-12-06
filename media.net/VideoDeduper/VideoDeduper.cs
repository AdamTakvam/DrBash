using System;
using System.Collections.Generic;
using System.IO;
using DrMedia.Lib.Dedupe;
using DrDotNet.Lib.Log;
using DrMedia.Lib.Video;

namespace DrMedia.VideoDeduper
{
    /// <summary>The command-line interface. All of the logic is in the DrMedia libraries.</summary>
    internal static class Program
    {
        private const string AppName = "VideoDeduper";

        // Exit codes, so that scripts can use the result.
        private const int ExitDuplicate = 0;
        private const int ExitNotDuplicate = 1;
        private const int ExitUsage = 2;
        private const int ExitError = 3;

        private static int Main(string[] args)
        {
            bool quiet = false;
            string settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            var files = new List<string>();
            bool endOfOptions = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (endOfOptions || !arg.StartsWith("-", StringComparison.Ordinal) || arg == "-")
                {
                    files.Add(arg);
                    continue;
                }
                switch (arg)
                {
                    case "--":
                        endOfOptions = true;
                        break;
                    case "-h":
                    case "--help":
                        PrintHelp();
                        return ExitDuplicate;
                    case "-q":
                    case "--quiet":
                        quiet = true;
                        break;
                    case "-c":
                    case "--config":
                        if (++i >= args.Length)
                            return UsageError("Option " + arg + " needs a file name.");
                        settingsPath = args[i];
                        break;
                    default:
                        return UsageError("Unknown option: " + arg);
                }
            }
            if (files.Count != 2)
                return UsageError("Give exactly two files.");

            IJournal journal = Journal.Open(AppName);
            DedupeReport report;
            try
            {
                DedupeSettings settings = DedupeSettings.Load(settingsPath);
                report = new DuplicateDetector(settings).Compare(files[0], files[1]);
            }
            catch (SettingsException ex)
            {
                return UsageError(ex.Message);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FileNotFoundException)
            {
                return UsageError(ex.Message);
            }
            catch (Exception ex) when (ex is MediaToolException || ex is IOException)
            {
                Console.Error.WriteLine($"{AppName}: {ex.Message}");
                WriteJournal(journal, new JournalEntry(
                    $"Dedupe: \"{Path.GetFileName(files[0])}\" \"{Path.GetFileName(files[1])}\"\nError: {ex.Message}",
                    JournalPriority.Error));
                return ExitError;
            }

            if (!quiet)
                Console.WriteLine(report.ToString());
            WriteJournal(journal, report.ToJournalEntry());
            return report.IsDuplicate ? ExitDuplicate : ExitNotDuplicate;
        }

        private static void WriteJournal(IJournal journal, JournalEntry entry)
        {
            try
            {
                journal.Write(entry);
            }
            catch (JournalException ex)
            {
                // The comparison result is still correct, so only warn.
                Console.Error.WriteLine($"{AppName}: warning: {ex.Message}");
            }
        }

        private static int UsageError(string message)
        {
            Console.Error.WriteLine($"{AppName}: {message}");
            Console.Error.WriteLine($"Try '{AppName} --help' for more information.");
            return ExitUsage;
        }

        private static void PrintHelp()
        {
            Console.WriteLine($@"Decides if two video files are duplicates, and writes the results to the system log.

Usage: {AppName} [OPTIONS] FILE1 FILE2

Options:
  -c, --config FILE   Read settings from FILE instead of appsettings.json next to the program.
  -q, --quiet         Do not write the report to standard output.
  -h, --help          Show this help.

Checks, in this order (the first that fails stops the comparison):
  Sanity        Both files have video, both or neither have audio, both are at least 2 minutes long.
  Prechecks     Size, runtime, frame rate, aspect ratio, video codec, and bit rate (see the settings file).
  Frames        Frames at 1:00 from the start and from the end are compared with SSIM (score 0-100),
                with a search of about 1 second in file 2 for the best-aligned frame.
  Audio         10 seconds of audio from the middle are compared with Chromaprint fingerprints (score 0-100).

Exit status:
  0  The files are duplicates.
  1  The files are not duplicates.
  2  Usage or settings error.
  3  A file cannot be read.

Log:
  If the {Journal.LogPathVariable} environment variable is set, the results go to that file (or to
  {Journal.DefaultLogFileName} in that directory). If not, they go to the system log: the systemd journal on
  Linux (see them with: journalctl -t {AppName}), or the Application event log on Windows. On other
  systems, or if the system log does not accept them, they go to {Journal.DefaultLogFileName} in the home directory.");
        }
    }
}
