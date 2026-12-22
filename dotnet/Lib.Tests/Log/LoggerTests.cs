using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Xunit;

using DrDotNet.Lib.Log;

namespace DrDotNet.Lib.Tests.Log
{
    // Expected values come from the Bash functions in lib/logging.sh, unless a test says that it checks a fixed bug
    // or a difference of the port. The files in Expected/ are the Bash output, captured on Debian.
    public class LoggerTests
    {
        private const string E = "\u001b";
        private const string Red = E + "[0;31m";
        private const string Purple = E + "[0;35m";
        private const string LightGreen = E + "[1;32m";
        private const string White = E + "[1;37m";
        private const string None = E + "[0m";

        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly RecordingJournal _journal = new RecordingJournal();
        private readonly Logger _log;

        public LoggerTests()
        {
            _log = new Logger(_out, _err, _journal);
        }

        private string Out => _out.ToString();

        private string Err => _err.ToString();

        // -------------------- Constructor --------------------

        [Fact]
        public void Constructor_RequiresTheWriters()
        {
            Assert.Throws<ArgumentNullException>(() => new Logger(null!, _err));
            Assert.Throws<ArgumentNullException>(() => new Logger(_out, null!));
        }

        [Fact]
        public void ForConsole_WritesToTheConsole()
        {
            Logger log = Logger.ForConsole("DrDotNet.Tests");
            Assert.Same(Console.Out, log.Output);
            Assert.Same(Console.Error, log.Error);
        }

        // -------------------- Log --------------------

        [Fact]
        public void Log_WritesTheMessageAndALineBreak()
        {
            _log.Log("This is a test");
            Assert.Equal("This is a test\n", Out);
            Assert.Equal(string.Empty, Err);
        }

        [Fact]
        public void Log_WithoutAMessage_WritesALineBreak()
        {
            _log.Log();
            Assert.Equal("\n", Out);
        }

        [Fact]
        public void Log_KeepsHyphensAndLineBreaks()
        {
            _log.Log("-----------");
            _log.Log("This\nis\na\ntest");
            Assert.Equal("-----------\nThis\nis\na\ntest\n", Out);
        }

        [Fact]
        public void Log_DoesNotInterpretBackslashes()
        {
            // Port difference: Bash interprets escape sequences unless -l is given, so Z:\a.mp4 contains a bell character.
            _log.Log(@"Z:\a.mp4");
            Assert.Equal("Z:\\a.mp4\n", Out);
        }

        [Fact]
        public void Log_NoNewline_WritesOnlyTheMessage()
        {
            _log.Log("x", LogFormat.NoNewline);
            _log.Log("", LogFormat.NoNewline);
            Assert.Equal("x", Out);
        }

        [Fact]
        public void Log_Right_AlignsTheMessageInTheColumns()
        {
            _log.Columns = 10;
            _log.Log("abc", LogFormat.Right);
            _log.Log("abc", LogFormat.RightNoNewline);
            _log.Log("", LogFormat.Right);
            _log.Log("", LogFormat.RightNoNewline);
            _log.Log("longer than ten", LogFormat.Right);
            Assert.Equal("       abc\n       abc\nlonger than ten\n", Out);
        }

        [Fact]
        public void Log_Right_WithoutColumns_DoesNotAlign()
        {
            _log.Log("abc", LogFormat.Right);
            Assert.Equal("abc\n", Out);
        }

        [Fact]
        public void Log_PutsTheTitleThenTheStackBeforeTheMessage_AllInTheColor()
        {
            _log.Log("msg", color: "RED", title: "T", stack: "S");
            Assert.Equal(Red + "T: S | msg" + None + "\n", Out);
        }

        [Fact]
        public void Log_WithAColor_KeepsTheTextInsideTheColor()
        {
            _log.Log("This is a test", LogFormat.NoNewline, "WHITE");
            Assert.Equal(White + "This is a test" + None, Out);
        }

        [Fact]
        public void Log_EmptyMessageWithAColor_WritesNoColor()
        {
            // Fixed bug: Bash wrote the color code without the NONE code, so the color did not end.
            _log.Log("", color: "RED");
            Assert.Equal("\n", Out);
        }

        [Fact]
        public void Log_Quiet_WritesNothing()
        {
            _log.Quiet = true;
            _log.Log("x");
            Assert.Equal(string.Empty, Out);
        }

        [Fact]
        public void LogLiteral_WritesTheMessage()
        {
            _log.LogLiteral(@"This is a test\n");
            _log.LogLiteral(@"This is a test\b", noNewline: true);
            Assert.Equal("This is a test\\n\nThis is a test\\b", Out);
        }

        // -------------------- Errors, verbose and debug --------------------

        [Fact]
        public void LogError_WritesARedErrorToStandardError()
        {
            _log.LogError("boom");
            Assert.Equal(Red + "Error: boom" + None + "\n", Err);
            Assert.Equal(string.Empty, Out);
        }

        [Fact]
        public void LogError_MessageWithTheLetterL_IsRed()
        {
            // Fixed bug: Bash did not color a message if its first argument contained the letter l.
            _log.LogError("help");
            Assert.Equal(Red + "Error: help" + None + "\n", Err);
        }

        [Fact]
        public void LogError_Debug_ShowsTheCaller()
        {
            _log.Debug = true;
            _log.LogError("boom");
            Assert.Matches(@"^\u001b\[0;31mError: LoggerTests\.cs\.LogError_Debug_ShowsTheCaller\(\):\d+ \| boom\u001b\[0m\n$", Err);
        }

        [Fact]
        public void LogError_Quiet_StillWrites()
        {
            // Fixed bug: Bash quiet mode also stopped the errors, but the help says that stderr stays active.
            _log.LogEnableQuiet();
            _log.LogError("boom");
            Assert.Contains("boom", Err);
        }

        [Fact]
        public void LogErrorCovert_WritesTheMessageAsItIs()
        {
            _log.LogErrorCovert("raw", LogFormat.NoNewline);
            Assert.Equal("raw", Err);
        }

        [Fact]
        public void LogVerbose_WritesOnlyInVerboseMode()
        {
            _log.LogVerbose("hidden");
            Assert.Equal(string.Empty, Out);

            _log.Verbose = true;
            _log.LogVerbose("vmsg");
            Assert.Equal(Purple + "Verbose: vmsg" + None + "\n", Out);
        }

        [Fact]
        public void LogVerbose_Debug_ShowsTheCaller()
        {
            _log.Verbose = true;
            _log.Debug = true;
            _log.LogVerbose("vmsg");
            Assert.Matches(@"Verbose: LoggerTests\.cs\.LogVerbose_Debug_ShowsTheCaller\(\):\d+ \| vmsg", Out);
        }

        [Fact]
        public void LogVerboseError_WritesToStandardErrorOnlyInVerboseMode()
        {
            _log.LogVerboseError("hidden");
            _log.Verbose = true;
            _log.LogVerboseError("This is a test");
            Assert.Equal("This is a test\n", Err);
            Assert.Equal(string.Empty, Out);
        }

        [Fact]
        public void LogDebug_WritesOnlyInDebugMode_WithTheCaller()
        {
            _log.LogDebug("hidden");
            Assert.Equal(string.Empty, Out);

            _log.Debug = true;
            _log.LogDebug("dmsg");
            Assert.Matches(@"^\u001b\[1;32mDebug: LoggerTests\.cs\.LogDebug_WritesOnlyInDebugMode_WithTheCaller\(\):\d+ \| dmsg\u001b\[0m\n$", Out);
        }

        [Fact]
        public void LogDebugError_WritesToStandardErrorOnlyInDebugMode()
        {
            _log.LogDebugError("hidden");
            _log.Debug = true;
            _log.LogDebugError("This is a test");
            Assert.Equal("This is a test\n", Err);
        }

        // -------------------- Tables --------------------

        [Fact]
        public void LogTable_FormatsTheTextAsATable()
        {
            _log.LogTable("a\tbb\tc\n\tCode\tColor");
            Assert.Equal("a  bb    c\n   Code  Color\n", Out);
        }

        [Fact]
        public void LogTable_Quiet_WritesNothing()
        {
            _log.Quiet = true;
            _log.LogTable("a\tb");
            Assert.Equal(string.Empty, Out);
        }

        [Fact]
        public void LogTableError_WritesToStandardError_AlsoInQuietMode()
        {
            _log.Quiet = true;
            _log.LogTableError("log\ttable\ttest");
            Assert.Equal("log  table  test\n", Err);
        }

        [Fact]
        public void LogTable_EmptyText_WritesAnEmptyLine()
        {
            // Bash: Log "" writes a line break, and FormatTable keeps the empty line.
            _log.LogTable("");
            Assert.Equal("\n", Out);
        }

        [Fact]
        public void LogTable_WrapsToTheColumns()
        {
            _log.Columns = 20;
            _log.LogTable("ab\tone two three four five six seven");
            Assert.Equal("ab  one two three four\n    five six seven\n", Out);
        }

        [Fact]
        public void FormatTable_AlignsTheColumns()
        {
            // As column -t: two spaces between columns, empty cells keep their place.
            // A row's last cell is not filled and does not count in the widths.
            Assert.Equal(
                "a             bb    c\n" +
                "              Code  Color\n" +
                "longer value  x\n" +
                "\n" +
                "z                   y",
                Logger.FormatTable("a\tbb\tc\n\tCode\tColor\nlonger value\tx\n\nz\t\ty"));
        }

        [Fact]
        public void FormatTable_ColorsAndAccentsDoNotCountInTheWidth()
        {
            Assert.Equal(
                White + "Usage:" + None + "  x  desc\n" +
                "        A  B\n" +
                "ab      c",
                Logger.FormatTable(White + "Usage:" + None + "\tx\tdesc\n  \tA\tB\nab\tc"));
            Assert.Equal("é   x\nab  y", Logger.FormatTable("é\tx\nab\ty"));
        }

        [Fact]
        public void FormatTable_EmptyText_GivesEmptyRows()
        {
            Assert.Equal(string.Empty, Logger.FormatTable(""));
            Assert.Equal("\n\n", Logger.FormatTable("\n\n"));
        }

        [Fact]
        public void FormatTable_BlankRows_AreEmptyLines()
        {
            // A row of only spaces and tabs is an empty line, and it does not count in the widths.
            Assert.Equal("  x\n\n\n  y", Logger.FormatTable("\tx\n  \n \t \n\ty"));
        }

        [Fact]
        public void FormatTable_TrailingTab_DoesNotStartACell()
        {
            // Bash: mapfile -d $'\t'. "longer\t" has one cell, its last, so it does not count in the widths.
            Assert.Equal("a  b\nlonger", Logger.FormatTable("a\tb\nlonger\t"));
        }

        [Fact]
        public void FormatTable_WrapsTheLastCellAtWords()
        {
            Assert.Equal(
                "-f  Display the full\n" +
                "    path to media files.\n" +
                "-h  Help.",
                Logger.FormatTable("-f\tDisplay the full path to media files.\n-h\tHelp.", 21));
        }

        [Fact]
        public void FormatTable_WrapsAShortRowFromWhereItsLastCellStarts()
        {
            Assert.Equal(
                "a       b  c\n" +
                "Usage:  one two three four\n" +
                "        five six",
                Logger.FormatTable("a\tb\tc\nUsage:\tone two three four five six", 28));
        }

        [Fact]
        public void FormatTable_NoWidth_Wraps80()
        {
            string words = string.Join(" ", Enumerable.Repeat("word", 20));
            Assert.Equal(
                "x  " + string.Join(" ", Enumerable.Repeat("word", 15)) + "\n" +
                "   " + string.Join(" ", Enumerable.Repeat("word", 5)),
                Logger.FormatTable("x\t" + words));
        }

        [Fact]
        public void FormatTable_HangingIndent_PastListMarkersAndLeadingSpaces()
        {
            // "-h" is not a list marker: a marker needs a space after it.
            Assert.Equal(
                "x  - one two three four\n" +
                "     five\n" +
                "x  1. one two three\n" +
                "      four five\n" +
                "x    one two three four\n" +
                "     five\n" +
                "x  -h one two three\n" +
                "   four five",
                Logger.FormatTable(
                    "x\t- one two three four five\nx\t1. one two three four five\nx\t  one two three four five\nx\t-h one two three four five", 23));
        }

        [Fact]
        public void FormatTable_RunsOfSpaces_StayInALine_AndGoAtABreak()
        {
            Assert.Equal("x  one two three four\n   six   seven", Logger.FormatTable("x\tone two three four  six   seven", 23));
        }

        [Fact]
        public void FormatTable_LongWord_GetsALineOfItsOwn()
        {
            Assert.Equal("x  a\n   abcdefghijklmnopqrstuvwxyz\n   b", Logger.FormatTable("x\ta abcdefghijklmnopqrstuvwxyz b", 10));
        }

        [Fact]
        public void FormatTable_NarrowTerminal_WrapsAt20()
        {
            Assert.Equal(
                "abcdefghij  one two three four\n" +
                "            five six",
                Logger.FormatTable("abcdefghij\tone two three four five six", 5));
        }

        [Fact]
        public void LogTableLiteral_AlignsTheRightColumn()
        {
            // Fixed bugs: Bash made the left column too narrow, aligned the right column on the right,
            // and compared the row counts as text. Bash gave "ab   1", "abcde2", "x    3", "     4".
            _log.LogTableLiteral(new[] { "ab", "abcde", "x" }, new[] { "1", "2", "3", "4" });
            Assert.Equal("ab    1\nabcde 2\nx     3\n      4\n", Out);
        }

        [Fact]
        public void LogTableLiteral_UsesTheGivenWidth()
        {
            _log.LogTableLiteral(new[] { "a", "bb" }, new[] { "1" }, 4);
            Assert.Equal("a   1\nbb  \n", Out);
        }

        [Fact]
        public void LogTableLiteral_Quiet_WritesNothing()
        {
            _log.Quiet = true;
            _log.LogTableLiteral(new[] { "a" }, new[] { "1" });
            Assert.Equal(string.Empty, Out);
        }

        [Fact]
        public void LogTableLiteral_RequiresTheColumns()
        {
            Assert.Throws<ArgumentNullException>(() => _log.LogTableLiteral(null!, new string[0]));
            Assert.Throws<ArgumentNullException>(() => _log.LogTableLiteral(new string[0], null!));
        }

        // -------------------- Colors and headers --------------------

        [Fact]
        public void LogColor_WritesTheMessageInTheColor()
        {
            // Fixed bug: Bash added a space after the message.
            _log.LogColor("BLUE", "c");
            Assert.Equal(E + "[0;34mc" + None + "\n", Out);
        }

        [Fact]
        public void LogColor_EmptyColor_UsesNc()
        {
            _log.LogColor("", "c", LogFormat.NoNewline);
            Assert.Equal(None + "c" + None, Out);
        }

        [Fact]
        public void LogColorCSB_WritesTheMessageInTheFont()
        {
            _log.LogColorCSB(31, 1, 40, "hi");
            Assert.Equal(E + "[1;31;40mhi" + None + "\n", Out);
        }

        [Fact]
        public void LogHeader_WritesTheMessageInWhite()
        {
            _log.LogHeader("H");
            _log.LogHeader("");
            Assert.Equal(White + "H" + None + "\n", Out);
        }

        [Fact]
        public void Header_GivesTheTextInWhite()
        {
            Assert.Equal(White + "H" + None, Logger.Header("H"));
            Assert.Equal(White + "H" + None, Logger.Bold("H"));
            Assert.Equal(string.Empty, Logger.Header(""));
        }

        [Fact]
        public void LogHeaderError_WritesAnErrorWithTheMessageInWhite()
        {
            // Fixed bug: Bash wrote "--" in place of the message.
            _log.LogHeaderError("he");
            Assert.Equal(Red + "Error: " + White + "he" + None + None + "\n", Err);
        }

        [Fact]
        public void LogQuote_WritesTheMessageAsAQuote()
        {
            _log.LogQuote("q");
            Assert.Equal(" | q\n", Out);
        }

        [Fact]
        public void LogRight_AlignsTheMessageOnTheRight()
        {
            _log.Columns = 6;
            _log.LogRight("abc");
            _log.LogRight("abc", noNewline: true);
            Assert.Equal("   abc\n   abc", Out);
        }

        [Fact]
        public void LogUnderline_WritesTheMessageAndAnUnderline()
        {
            _log.LogUnderline("Title", underline: "#");
            _log.LogUnderline("Ab");
            Assert.Equal("\nTitle\n#####\n\nAb\n==\n", Out);
        }

        [Fact]
        public void LogUnderline_Centered_PutsTheMessageInTheCenter()
        {
            _log.Columns = 15;
            _log.LogUnderline("Title", centered: true, underline: "");
            Assert.Equal("\n     Title\n=====\n", Out);
        }

        [Fact]
        public void LogUnderline_EmptyMessageOrQuiet_WritesNothing()
        {
            _log.LogUnderline("");
            _log.LogUnderline("", centered: true);
            _log.Quiet = true;
            _log.LogUnderline("Title");
            Assert.Equal(string.Empty, Out);
        }

        // -------------------- Verbosity --------------------

        [Fact]
        public void LogEnableVerbose_SetsVerboseOneTime()
        {
            Assert.False(_log.LogVerboseEnabled());
            _log.LogEnableVerbose();
            _log.LogEnableVerbose();
            Assert.True(_log.LogVerboseEnabled());
            Assert.Equal(Purple + "Verbose: Verbose logging enabled" + None + "\n", Out);
        }

        [Fact]
        public void LogEnableDebug_SetsDebugAndVerbose()
        {
            _log.LogEnableDebug();
            Assert.True(_log.LogDebugEnabled());
            Assert.True(_log.LogVerboseEnabled());
            Assert.Matches(@"Verbose: LoggerTests\.cs\.LogEnableDebug_SetsDebugAndVerbose\(\):\d+ \| Verbose logging enabled", Out);
            Assert.Matches(@"Debug: LoggerTests\.cs\.LogEnableDebug_SetsDebugAndVerbose\(\):\d+ \| Debug logging enabled", Out);
        }

        [Fact]
        public void LogEnableQuiet_ClearsVerboseAndDebug_AndBlocksThem()
        {
            _log.LogEnableDebug();
            _log.LogEnableQuiet();
            Assert.True(_log.LogQuietEnabled());
            Assert.False(_log.LogVerboseEnabled());
            Assert.False(_log.LogDebugEnabled());

            _log.LogEnableVerbose();
            _log.LogEnableDebug();
            Assert.False(_log.Verbose);
            Assert.False(_log.Debug);
        }

        // -------------------- Parameters --------------------

        [Fact]
        public void LogParamsHelp_GivesTheHelpLines()
        {
            Assert.Equal(
                "\t-v\tVerbose output\n" +
                "\t-vv\tDebug mode (implies -v)\n" +
                "\t-q\tQuiet: Suppresses all output (overrides -v and -vv)",
                Logger.LogParamsHelp());
        }

        [Fact]
        public void LogParamsHelp_LeavesOutTheDisabledFlags()
        {
            // Fixed bug: in Bash, LogParamsHelp -vv=0 fails with "Unknown parameter".
            Assert.Equal("\t-v\tVerbose output\n\t-q\tQuiet: Suppresses all output (overrides -v and -vv)",
                Logger.LogParamsHelp(debug: false));
            Assert.Equal(string.Empty, Logger.LogParamsHelp(false, false, false));
        }

        [Fact]
        public void LogParamsCase_GivesTheCasePattern()
        {
            // Bash adds a space at the end, which a case statement ignores.
            Assert.Equal("-vv | -v | -q", Logger.LogParamsCase());
            Assert.Equal(new[] { "-vv", "-v", "-q" }, Logger.LogParams);
        }

        [Theory]
        [InlineData(new[] { "-v" }, false, true, false)]
        [InlineData(new[] { "-vv" }, false, true, true)]
        [InlineData(new[] { "-q" }, true, false, false)]
        [InlineData(new[] { "-v", "-q" }, true, false, false)]
        [InlineData(new[] { "-q", "-vv" }, true, false, false)]
        [InlineData(new[] { "file", "-x", "--", "-V" }, false, false, false)]
        public void ParseCli_SetsTheModesFromTheFlags(string[] args, bool quiet, bool verbose, bool debug)
        {
            _log.ParseCli(args);
            Assert.Equal(quiet, _log.Quiet);
            Assert.Equal(verbose, _log.Verbose);
            Assert.Equal(debug, _log.Debug);
        }

        [Fact]
        public void ParseCli_RequiresTheArguments()
        {
            Assert.Throws<ArgumentNullException>(() => _log.ParseCli(null!));
        }

        // -------------------- Color display --------------------

        [Fact]
        public void PrintColorHelp_MatchesBash()
        {
            _log.PrintColorHelp();
            Assert.Equal(Expected("PrintColorHelp.txt"), Out);
        }

        [Fact]
        public void ShowAllFontStyles_MatchesBash()
        {
            _log.ShowAllFontStyles();
            Assert.Equal(Expected("ShowAllFontStyles.txt"), Out);
        }

        [Fact]
        public void ShowColors_WritesEveryNameInOrder()
        {
            _log.ShowColors(printInColor: false);
            Assert.Equal(string.Join("\n", Colors.Names) + "\n", Out);
        }

        [Fact]
        public void ShowColors_InColor_WritesEachNameInItsColor()
        {
            _log.ShowColors(prettyColorsOnly: true);
            string[] lines = Out.TrimEnd('\n').Split('\n');
            Assert.Equal(43, lines.Length);
            Assert.Equal(Red + "RED" + None, lines[0]);
        }

        [Fact]
        public void GetPrettyColors_LeavesOutBlackAndTheResets()
        {
            IReadOnlyList<string> names = Logger.GetPrettyColors();
            Assert.DoesNotContain("BLACK", names);
            Assert.DoesNotContain("NC", names);
            Assert.DoesNotContain("NONE", names);
            Assert.Contains("DEFAULT", names);
            Assert.Equal(43, names.Count);
        }

        // -------------------- Journal --------------------

        [Fact]
        public void Journal_WritesAnInformationalEntry()
        {
            _log.Journal("info");
            _log.JournalError("bad");
            _log.Journal("");
            Assert.Equal(2, _journal.Entries.Count);
            Assert.Equal("info", _journal.Entries[0].Message);
            Assert.Equal(JournalPriority.Informational, _journal.Entries[0].Priority);
            Assert.Equal("bad", _journal.Entries[1].Message);
            Assert.Equal(JournalPriority.Error, _journal.Entries[1].Priority);
            Assert.Equal(string.Empty, Out + Err);
        }

        [Fact]
        public void Journal_Debug_LogsTheEntry()
        {
            _log.Debug = true;
            _log.Journal("info");
            Assert.Contains("Writing to the journal (Informational): info", Out);
        }

        [Fact]
        public void Journal_WithoutAJournal_DoesNothing()
        {
            var log = new Logger(_out, _err);
            log.Journal("info");
            log.JournalError("bad");
            Assert.Equal(string.Empty, Out + Err);
        }

        [Fact]
        public void Journal_Failure_WritesTheReasonToStandardError()
        {
            _journal.Fail = true;
            _log.Journal("info");
            Assert.Equal("journal is down\n", Err);
        }

        [Fact]
        public void LogTee_WritesToTheOutputAndTheJournal()
        {
            _log.LogTee("both");
            Assert.Equal("both\n", Out);
            Assert.Equal("both", _journal.Entries[0].Message);
        }

        [Fact]
        public void LogErrorTee_WritesToStandardErrorAndTheJournal()
        {
            _log.LogErrorTee("both");
            Assert.Equal(Red + "Error: both" + None + "\n", Err);
            Assert.Equal(JournalPriority.Error, _journal.Entries[0].Priority);
        }

        // -------------------- Internal --------------------

        [Fact]
        public void GetCaller_GivesFileMemberAndLine()
        {
            Assert.Equal("Program.cs.Main():12", Logger.GetCaller("/src/app/Program.cs", "Main", 12));
        }

        [Fact]
        public void DisplayWidth_DoesNotCountColorSequences()
        {
            Assert.Equal(6, Logger.DisplayWidth(White + "Usage:" + None));
            Assert.Equal(1, Logger.DisplayWidth("é"));
        }

        private static string Expected(string name)
        {
            return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Log", "Expected", name));
        }

        private sealed class RecordingJournal : IJournal
        {
            public List<JournalEntry> Entries { get; } = new List<JournalEntry>();

            public bool Fail { get; set; }

            public void Write(JournalEntry entry)
            {
                if (Fail)
                    throw new JournalException("journal is down");
                Entries.Add(entry);
            }
        }
    }
}
