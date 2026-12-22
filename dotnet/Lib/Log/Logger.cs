using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DrDotNet.Lib.Log
{
    /// <summary>How a message is written. Bash: the -n, -l, -ln, -lr and -lrn options of Log.</summary>
    /// <remarks>
    /// C# does not interpret escape sequences when it writes a message (the compiler already did that for
    /// string literals). Thus the literal options (-l) of Bash are the same as the options without -l.
    /// </remarks>
    public enum LogFormat
    {
        /// <summary>The message, then a line break. Bash: no option, or -l.</summary>
        Line,

        /// <summary>The message only. Bash: -n or -ln.</summary>
        NoNewline,

        /// <summary>The message, aligned on the right in <see cref="Logger.Columns"/> characters, then a line break. Bash: -lr.</summary>
        Right,

        /// <summary>The message, aligned on the right, without a line break. Bash: -lrn.</summary>
        RightNoNewline,
    }

    /// <summary>
    /// Writes messages to the console and to the system journal. Port of lib/logging.sh.
    /// </summary>
    /// <remarks>
    /// <para>The Bash globals QUIET, VERBOSE, DEBUG and COLUMNS are the properties of an instance.</para>
    /// <para>Quiet mode stops the output to <see cref="Output"/> only. Errors and the journal stay on.</para>
    /// <para>The Bash functions that are used inline, in $(...), give their text as a return value here
    /// (for example <see cref="Header"/> and <see cref="LogParamsHelp"/>).</para>
    /// </remarks>
    public sealed class Logger
    {
        /// <summary>The command-line flags that <see cref="ParseCli"/> uses. Bash: LOGPARAMS.</summary>
        public static readonly IReadOnlyList<string> LogParams = new[] { "-vv", "-v", "-q" };

        private static readonly Regex AnsiSequence = new Regex(@"\u001b\[[0-9;?]*[A-Za-z]", RegexOptions.CultureInvariant);

        // Bash: FormatTable. Leading spaces and a list marker, for the hanging indent of a wrapped cell.
        private static readonly Regex ListMarker = new Regex(@"^ *(([-*+]|[0-9]+[.)]) +)?", RegexOptions.CultureInvariant);

        // Bash: FormatTable. The width without a terminal (tput cols), and the narrowest that a wrapped cell gets.
        private const int DefaultTableWidth = 80;
        private const int MinimumWrapWidth = 20;

        private readonly IJournal? _journal;

        /// <summary>Creates a logger.</summary>
        /// <param name="output">The standard output.</param>
        /// <param name="error">The standard error.</param>
        /// <param name="journal">The system journal, or null for none.</param>
        /// <param name="columns">The width of the terminal, for the messages that are aligned on the right (0 for no alignment) and for tables (0 for 80).</param>
        public Logger(TextWriter output, TextWriter error, IJournal? journal = null, int columns = 0)
        {
            Output = output ?? throw new ArgumentNullException(nameof(output));
            Error = error ?? throw new ArgumentNullException(nameof(error));
            _journal = journal;
            Columns = columns;
        }

        /// <summary>
        /// Creates a logger for the console and the system journal (see <see cref="Journal.Open(string)"/>).
        /// The width is the COLUMNS environment variable, or the width of the console window.
        /// </summary>
        /// <param name="identifier">The name of the program, which each journal entry shows.</param>
        public static Logger ForConsole(string identifier)
        {
            return new Logger(Console.Out, Console.Error, DrDotNet.Lib.Log.Journal.Open(identifier), ConsoleColumns());
        }

        /// <summary>The standard output.</summary>
        public TextWriter Output { get; }

        /// <summary>The standard error.</summary>
        public TextWriter Error { get; }

        /// <summary>The width of the terminal, for the messages that are aligned on the right and for tables. Bash: COLUMNS.</summary>
        public int Columns { get; set; }

        /// <summary>True if there is no output to <see cref="Output"/>. Bash: QUIET.</summary>
        public bool Quiet { get; set; }

        /// <summary>True if verbose messages are written. Bash: VERBOSE.</summary>
        public bool Verbose { get; set; }

        /// <summary>True if debug messages are written. Bash: DEBUG.</summary>
        public bool Debug { get; set; }

        // -------------------- System Log / Journal --------------------

        /// <summary>
        /// Writes an informational message to the system journal. Bash: Journal.
        /// The Bash options for the logger command are not ported: the identifier is set when the journal is opened.
        /// </summary>
        /// <param name="message">The message. An empty message is not written.</param>
        public void Journal(string message)
        {
            WriteJournal(message, JournalPriority.Informational);
        }

        /// <summary>Writes an error message to the system journal. Bash: JournalError.</summary>
        /// <param name="message">The message. An empty message is not written.</param>
        public void JournalError(string message)
        {
            WriteJournal(message, JournalPriority.Error);
        }

        /// <summary>Writes a message to the standard output and to the system journal. Bash: LogTee.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written to the standard output.</param>
        public void LogTee(string message, LogFormat format = LogFormat.Line)
        {
            Log(message, format);
            Journal(message);
        }

        /// <summary>Writes an error message to the standard error and to the system journal. Bash: LogErrorTee.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written to the standard error.</param>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogErrorTee(string message, LogFormat format = LogFormat.Line,
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            LogError(message, format, callerFile, callerMember, callerLine);
            JournalError(message);
        }

        // -------------------- Console Output --------------------

        /// <summary>
        /// Writes a message to the standard output, unless <see cref="Quiet"/> is set. Bash: Log.
        /// Log() with no message writes a line break.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        /// <param name="color">A color name for the message (Bash: -c=COLOR).</param>
        /// <param name="title">A title before the message, as "TITLE: message" (Bash: -t=TITLE).</param>
        /// <param name="stack">The caller before the message, as "STACK | message" (Bash: -s=STACK).</param>
        public void Log(string message = "", LogFormat format = LogFormat.Line, string? color = null, string? title = null, string? stack = null)
        {
            if (Quiet)
                return;
            Write(Output, Decorate(message, color, title, stack), format);
        }

        /// <summary>Writes a message as it is. Bash: LogLiteral. The same as <see cref="Log"/> in C#.</summary>
        /// <param name="message">The message.</param>
        /// <param name="noNewline">True to write no line break after the message (Bash: -n).</param>
        public void LogLiteral(string message, bool noNewline = false)
        {
            Log(message, noNewline ? LogFormat.NoNewline : LogFormat.Line);
        }

        /// <summary>
        /// Writes "Error: message" in red to the standard error. Bash: LogError.
        /// In debug mode, the caller comes before the message.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogError(string message, LogFormat format = LogFormat.Line,
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            string? stack = Debug ? GetCaller(callerFile, callerMember, callerLine) : null;
            Write(Error, Decorate(message, "RED", "Error", stack), format);
        }

        /// <summary>Writes a message as it is to the standard error. Bash: LogErrorCovert.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogErrorCovert(string message, LogFormat format = LogFormat.Line)
        {
            Write(Error, message, format);
        }

        /// <summary>
        /// Writes "Verbose: message" in purple to the standard output, if <see cref="Verbose"/> is set. Bash: LogVerbose.
        /// In debug mode, the caller comes before the message.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogVerbose(string message, LogFormat format = LogFormat.Line,
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            if (!Verbose)
                return;
            string? stack = Debug ? GetCaller(callerFile, callerMember, callerLine) : null;
            Log(message, format, "PURPLE", "Verbose", stack);
        }

        /// <summary>Writes a message as it is to the standard error, if <see cref="Verbose"/> is set. Bash: LogVerboseError.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogVerboseError(string message, LogFormat format = LogFormat.Line)
        {
            if (Verbose)
                LogErrorCovert(message, format);
        }

        /// <summary>
        /// Writes "Debug: CALLER | message" in light green to the standard output, if <see cref="Debug"/> is set. Bash: LogDebug.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogDebug(string message, LogFormat format = LogFormat.Line,
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            if (Debug)
                Log(message, format, "LGREEN", "Debug", GetCaller(callerFile, callerMember, callerLine));
        }

        /// <summary>Writes a message as it is to the standard error, if <see cref="Debug"/> is set. Bash: LogDebugError.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogDebugError(string message, LogFormat format = LogFormat.Line)
        {
            if (Debug)
                LogErrorCovert(message, format);
        }

        // -------------------- Pretty Printing --------------------

        /// <summary>Writes tab-separated text as a table to the standard output (see <see cref="FormatTable"/>). Bash: LogTable.</summary>
        /// <param name="message">The text. A tab separates the columns, and a line break separates the rows.</param>
        public void LogTable(string message)
        {
            if (!Quiet)
                WriteTable(Output, message);
        }

        /// <summary>Writes tab-separated text as a table to the standard error. Bash: LogTableError.</summary>
        /// <param name="message">The text. A tab separates the columns, and a line break separates the rows.</param>
        public void LogTableError(string message)
        {
            WriteTable(Error, message);
        }

        /// <summary>Writes two lists as two columns to the standard output. Bash: LogTableLiteral.</summary>
        /// <param name="column1">The values in the left column.</param>
        /// <param name="column2">The values in the right column.</param>
        /// <param name="width">The width of the left column. 0 for one character more than the longest left value.</param>
        public void LogTableLiteral(IReadOnlyList<string> column1, IReadOnlyList<string> column2, int width = 0)
        {
            if (column1 == null)
                throw new ArgumentNullException(nameof(column1));
            if (column2 == null)
                throw new ArgumentNullException(nameof(column2));
            if (Quiet)
                return;

            if (width == 0 && column1.Count > 0)
            {
                foreach (string value in column1)
                    width = Math.Max(width, DisplayWidth(value));
                width++;
            }

            int rows = Math.Max(column1.Count, column2.Count);
            for (int i = 0; i < rows; i++)
            {
                string left = i < column1.Count ? column1[i] : string.Empty;
                string right = i < column2.Count ? column2[i] : string.Empty;
                Output.WriteLine(left + new string(' ', Math.Max(0, width - DisplayWidth(left))) + right);
            }
        }

        /// <summary>Writes a message in a color. Bash: LogColor.</summary>
        /// <param name="color">The color name. Empty for NC.</param>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogColor(string color, string message, LogFormat format = LogFormat.Line)
        {
            Log(message, format, string.IsNullOrEmpty(color) ? "NC" : color);
        }

        /// <summary>Writes a message in a color, a style and a background (see <see cref="Colors.CreateFontCode"/>). Bash: LogColorCSB.</summary>
        /// <param name="color">The color: 30-37.</param>
        /// <param name="style">The style: 0-7.</param>
        /// <param name="background">The background color: 40-47.</param>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogColorCSB(int color, int style, int background, string message, LogFormat format = LogFormat.Line)
        {
            Log(Colors.ColorTextCSB(color, style, background, message), format);
        }

        /// <summary>Writes a message in white, which looks bold on most terminals. Bash: LogHeader.</summary>
        /// <param name="message">The message. An empty message is not written.</param>
        public void LogHeader(string message)
        {
            if (!string.IsNullOrEmpty(message))
                Log(message, color: "WHITE");
        }

        /// <summary>Gives text in white, which looks bold on most terminals. Bash: Header.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The text in white, or an empty string if the text is empty.</returns>
        public static string Header(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : Colors.ColorText("WHITE", text);
        }

        /// <summary>The same as <see cref="Header"/>. Bash: Bold.</summary>
        /// <param name="text">The text.</param>
        public static string Bold(string text)
        {
            return Header(text);
        }

        /// <summary>
        /// Formats tab-separated text as a table. Bash: FormatTable.
        /// Columns are separated by two spaces; each column is as wide as its widest cell, not counting the last cell of a row.
        /// The last cell of each row is word-wrapped to <paramref name="width"/>, and its continuation lines start where that
        /// cell started, plus a hanging indent past leading spaces and a list marker ("- ", "* ", "+ ", "1. ", "1) ").
        /// A word longer than the line gets a line of its own. Color sequences do not count in the width.
        /// A line that is empty or has only white space is an empty row.
        /// </summary>
        /// <param name="text">The text. A tab separates the columns, and a line break separates the rows.</param>
        /// <param name="width">The width of the terminal. 0 or less for 80 (Bash: tput cols without a terminal).</param>
        /// <returns>The rows of the table, with a line break between them and no line break at the end.</returns>
        public static string FormatTable(string text, int width = 0)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            int total = width > 0 ? width : DefaultTableWidth;

            var rows = new List<string[]>();
            foreach (string line in text.Split('\n'))
                rows.Add(string.IsNullOrWhiteSpace(line) ? new string[0] : SplitTrailing(line, '\t'));

            var widths = new List<int>();
            foreach (string[] row in rows)
            {
                for (int i = 0; i < row.Length - 1; i++)
                {
                    if (widths.Count <= i)
                        widths.Add(0);
                    widths[i] = Math.Max(widths[i], DisplayWidth(row[i]));
                }
            }

            var table = new StringBuilder();
            for (int r = 0; r < rows.Count; r++)
            {
                if (r > 0)
                    table.Append('\n');
                string[] row = rows[r];
                if (row.Length == 0)
                    continue;

                int indent = 0;
                for (int i = 0; i < row.Length - 1; i++)
                {
                    table.Append(row[i]).Append(' ', widths[i] - DisplayWidth(row[i]) + 2);
                    indent += widths[i] + 2;
                }

                string last = row[row.Length - 1];
                int lineWidth = Math.Max(total - indent, MinimumWrapWidth);
                int hang = ListMarker.Match(AnsiSequence.Replace(last, string.Empty)).Length;
                if (hang > lineWidth / 2)
                    hang = 0;
                List<string> lines = WrapWords(last, lineWidth, hang);
                table.Append(lines[0]);
                for (int i = 1; i < lines.Count; i++)
                    table.Append('\n').Append(' ', indent + hang).Append(lines[i]);
            }
            return table.ToString();
        }

        /// <summary>Writes an error message, with the message text in white, to the standard error. Bash: LogHeaderError.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogHeaderError(string message, LogFormat format = LogFormat.Line,
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            LogError(Header(message), format, callerFile, callerMember, callerLine);
        }

        /// <summary>Writes a message as a quote: " | message". Bash: LogQuote.</summary>
        /// <param name="message">The message.</param>
        /// <param name="format">How the message is written.</param>
        public void LogQuote(string message, LogFormat format = LogFormat.Line)
        {
            Log(" | " + message, format);
        }

        /// <summary>Writes a message aligned on the right in <see cref="Columns"/> characters. Bash: LogRight.</summary>
        /// <param name="message">The message.</param>
        /// <param name="noNewline">True to write no line break after the message (Bash: -n).</param>
        public void LogRight(string message, bool noNewline = false)
        {
            Log(message, noNewline ? LogFormat.RightNoNewline : LogFormat.Right);
        }

        /// <summary>
        /// Writes an empty line, the message, and a line of underline characters as long as the message. Bash: LogUnderline.
        /// </summary>
        /// <param name="message">The message. An empty message is not written.</param>
        /// <param name="centered">True to put the message in the center of <see cref="Columns"/> (Bash: -c).</param>
        /// <param name="underline">The underline text, written one time for each character of the message. Empty for "=".</param>
        public void LogUnderline(string message, bool centered = false, string underline = "=")
        {
            if (string.IsNullOrEmpty(message) || Quiet)
                return;

            int length = DisplayWidth(message);
            int pad = centered ? Math.Max(0, (Columns - length) / 2) : 0;
            if (string.IsNullOrEmpty(underline))
                underline = "=";

            Output.WriteLine();
            Output.WriteLine(new string(' ', pad) + message);
            var line = new StringBuilder();
            for (int i = 0; i < length; i++)
                line.Append(underline);
            Output.WriteLine(line.ToString());
        }

        // -------------------- Logging Verbosity --------------------

        /// <summary>Sets verbose mode, unless quiet mode is set. Bash: LogEnableVerbose.</summary>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogEnableVerbose(
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            if (Quiet || Verbose)
                return;
            Verbose = true;
            LogVerbose("Verbose logging enabled", LogFormat.Line, callerFile, callerMember, callerLine);
        }

        /// <summary>Tells if verbose mode is set. Bash: LogVerboseEnabled.</summary>
        public bool LogVerboseEnabled()
        {
            return Verbose;
        }

        /// <summary>Sets debug mode and verbose mode, unless quiet mode is set. Bash: LogEnableDebug.</summary>
        /// <param name="callerFile">Set by the compiler.</param>
        /// <param name="callerMember">Set by the compiler.</param>
        /// <param name="callerLine">Set by the compiler.</param>
        public void LogEnableDebug(
            [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "", [CallerLineNumber] int callerLine = 0)
        {
            if (Quiet || Debug)
                return;
            Debug = true;
            LogEnableVerbose(callerFile, callerMember, callerLine);
            LogDebug("Debug logging enabled", LogFormat.Line, callerFile, callerMember, callerLine);
        }

        /// <summary>Tells if debug mode is set. Bash: LogDebugEnabled.</summary>
        public bool LogDebugEnabled()
        {
            return Debug;
        }

        /// <summary>Sets quiet mode, and clears verbose mode and debug mode. Bash: LogEnableQuiet.</summary>
        public void LogEnableQuiet()
        {
            Quiet = true;
            Verbose = false;
            Debug = false;
        }

        /// <summary>Tells if quiet mode is set. Bash: LogQuietEnabled.</summary>
        public bool LogQuietEnabled()
        {
            return Quiet;
        }

        // -------------------- Parameter Parsing --------------------

        /// <summary>
        /// Gives the help lines for the logging flags, for a table (see <see cref="LogTable"/>). Bash: LogParamsHelp.
        /// </summary>
        /// <param name="verbose">True to include -v.</param>
        /// <param name="debug">True to include -vv.</param>
        /// <param name="quiet">True to include -q.</param>
        /// <returns>The lines, with a line break between them and no line break at the end.</returns>
        public static string LogParamsHelp(bool verbose = true, bool debug = true, bool quiet = true)
        {
            var lines = new List<string>();
            if (verbose)
                lines.Add("\t-v\tVerbose output");
            if (debug)
                lines.Add("\t-vv\tDebug mode (implies -v)");
            if (quiet)
                lines.Add("\t-q\tQuiet: Suppresses all output (overrides -v and -vv)");
            return string.Join("\n", lines);
        }

        /// <summary>Gives the logging flags as a pattern for a Bash case statement: "-vv | -v | -q". Bash: LogParamsCase.</summary>
        public static string LogParamsCase()
        {
            return string.Join(" | ", LogParams);
        }

        /// <summary>
        /// Sets the logging modes from the command-line flags -vv, -v and -q, in their order. Bash: _ParseCLI.
        /// The flags stay in the arguments. Other arguments are ignored.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        public void ParseCli(IEnumerable<string> args)
        {
            if (args == null)
                throw new ArgumentNullException(nameof(args));

            foreach (string arg in args)
            {
                switch (arg)
                {
                    case "-vv":
                        LogEnableDebug();
                        break;
                    case "-v":
                        LogEnableVerbose();
                        break;
                    case "-q":
                        LogEnableQuiet();
                        break;
                }
            }
        }

        // -------------------- Pretty Colors --------------------

        /// <summary>Writes the help for the color codes, the styles and the backgrounds. Bash: PrintColorHelp.</summary>
        public void PrintColorHelp()
        {
            LogHeader("Colors:");
            LogTable("\tCode\tColor\n" +
                "    \t30\tBLACK\n" +
                "    \t31\tRED\n" +
                "    \t32\tGREEN\n" +
                "    \t33\tBROWN\n" +
                "    \t34\tBLUE\n" +
                "    \t35\tPURPLE\n" +
                "    \t36\tCYAN\n" +
                "    \t37\tLGRAY");
            Log();
            LogHeader("Styles:");
            LogTable("\tCode\tEffect\n" +
                "    \t0\tNothing / Standard\n" +
                "    \t1\tIncrease brightness (except BLACK)\n" +
                "    \t2\tDecrease brightness (except BLACK)\n" +
                "    \t3\tItalics\n" +
                "    \t4\tUnderline\n" +
                "    \t5\tBlinking (stops after a little while)\n" +
                "    \t6\tBlinking (identical to 5)\n" +
                "    \t7\tInverse foreground/background colors (except when the same color)");
            Log();
            LogHeader("Backgrounds:");
            Log("\t40-47\tMap to 30-37 (e.g. a red background would be 41)");
        }

        /// <summary>
        /// Writes each combination of style, color and background: the sample, then its escape sequence as text. Bash: ShowAllFontStyles.
        /// </summary>
        public void ShowAllFontStyles()
        {
            string reset = Colors.CreateFontCode();
            for (int style = 0; style <= 7; style++)
            {
                for (int color = 30; color <= 37; color++)
                {
                    for (int background = 40; background <= 47; background++)
                    {
                        string code = Colors.CreateFontCode(color, style, background);
                        Log(code, LogFormat.NoNewline);
                        Log(Colors.ShowEscapes(code), LogFormat.NoNewline);
                        Log(reset + " ", LogFormat.NoNewline);
                    }
                    Log();
                }
            }
        }

        /// <summary>Writes the color names, one on each line. Bash: ShowColors.</summary>
        /// <param name="prettyColorsOnly">True to leave out the colors that do not show on a black background, and the duplicates.</param>
        /// <param name="printInColor">True to write each name in its color.</param>
        public void ShowColors(bool prettyColorsOnly = false, bool printInColor = true)
        {
            foreach (string name in prettyColorsOnly ? GetPrettyColors() : Colors.Names)
            {
                if (printInColor)
                    LogColor(name, name);
                else
                    Log(name);
            }
        }

        /// <summary>The color names that show on a black background, without the duplicates. Bash: _GetPrettyColors.</summary>
        internal static IReadOnlyList<string> GetPrettyColors()
        {
            var names = new List<string>();
            foreach (string name in Colors.Names)
            {
                if (name != "BLACK" && name != "NC" && name != "NONE")
                    names.Add(name);
            }
            return names;
        }

        // -------------------- Internal --------------------

        /// <summary>The caller as FILE.MEMBER():LINE. Bash: _GetCaller.</summary>
        internal static string GetCaller(string file, string member, int line)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}():{2}", Path.GetFileName(file), member, line);
        }

        /// <summary>The width of text on the terminal: the number of characters, without the color sequences.</summary>
        internal static int DisplayWidth(string text)
        {
            return new StringInfo(AnsiSequence.Replace(text, string.Empty)).LengthInTextElements;
        }

        // Bash: mapfile -d SEPARATOR: a separator at the end does not start another value.
        private static string[] SplitTrailing(string text, char separator)
        {
            string[] values = text.Split(separator);
            if (values.Length > 1 && values[values.Length - 1].Length == 0)
                Array.Resize(ref values, values.Length - 1);
            return values;
        }

        // Word-wraps text at single spaces (runs of spaces stay inside a line). Lines after the first are hang characters
        // shorter, and spaces at a line break are dropped. A word longer than the line gets a line of its own.
        private static List<string> WrapWords(string text, int width, int hang)
        {
            var lines = new List<string>();
            var line = new StringBuilder();
            int lineLength = 0;
            bool have = false;
            foreach (string word in SplitTrailing(text, ' '))
            {
                int wordLength = DisplayWidth(word);
                if (have && lineLength + 1 + wordLength <= width - (lines.Count > 0 ? hang : 0))
                {
                    line.Append(' ').Append(word);
                    lineLength += 1 + wordLength;
                    continue;
                }
                if (have)
                {
                    lines.Add(line.ToString().TrimEnd(' '));
                    have = false;
                }
                if (word.Length == 0 && lines.Count > 0)
                    continue;
                line.Clear().Append(word);
                lineLength = wordLength;
                have = true;
            }
            if (have)
                lines.Add(line.ToString());
            if (lines.Count == 0)
                lines.Add(string.Empty);
            return lines;
        }

        // Bash: the message part of Log. The color is not added to an empty message, because the color would not end.
        private static string Decorate(string message, string? color, string? title, string? stack)
        {
            if (!string.IsNullOrEmpty(stack))
                message = stack + " | " + message;
            if (!string.IsNullOrEmpty(title))
                message = title + ": " + message;
            if (!string.IsNullOrEmpty(color) && message.Length > 0)
                message = Colors.ColorText(color, message);
            return message;
        }

        // Bash: _Log. An empty message writes a line break, or nothing if there is no line break.
        private void Write(TextWriter writer, string message, LogFormat format)
        {
            bool newline = format == LogFormat.Line || format == LogFormat.Right;
            if (message.Length == 0)
            {
                if (newline)
                    writer.WriteLine();
                return;
            }

            if (format == LogFormat.Right || format == LogFormat.RightNoNewline)
                message = message.PadLeft(Columns);
            if (newline)
                writer.WriteLine(message);
            else
                writer.Write(message);
        }

        // Bash: Log "$@" | FormatTable. Log ends the text with a line break, so an empty text is one empty row.
        private void WriteTable(TextWriter writer, string message)
        {
            foreach (string row in FormatTable(message, Columns).Split('\n'))
                writer.WriteLine(row);
        }

        private void WriteJournal(string message, JournalPriority priority)
        {
            if (string.IsNullOrEmpty(message) || _journal == null)
                return;

            LogDebug("Writing to the journal (" + priority + "): " + message);
            try
            {
                _journal.Write(new JournalEntry(message, priority));
            }
            catch (JournalException ex)
            {
                LogErrorCovert(ex.Message);
            }
        }

        private static int ConsoleColumns()
        {
            if (int.TryParse(Environment.GetEnvironmentVariable("COLUMNS"), NumberStyles.None, CultureInfo.InvariantCulture, out int columns))
                return columns;
            if (Console.IsOutputRedirected)
                return 0;
            try
            {
                return Console.WindowWidth;
            }
            catch (IOException)
            {
                return 0;
            }
        }
    }
}
