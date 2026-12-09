using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using DrDotNet.Lib.Log;
using RadLine;
using Spectre.Console;

namespace DrDotNet.Lib
{
    /// <summary>The kinds of input for <see cref="Input.Prompt"/>. The values are the Bash numbers.</summary>
    public enum PromptType
    {
        /// <summary>Any text, with the line editor. Bash: 1.</summary>
        Freeform = 1,

        /// <summary>One key out of a set of options. Bash: 2.</summary>
        Selection = 2,

        /// <summary>A whole number in a range. Bash: 3.</summary>
        Integer = 3,

        /// <summary>A phone number. Not implemented (as in Bash). Bash: 4.</summary>
        Phone = 4,

        /// <summary>An email address. Not implemented (as in Bash). Bash: 5.</summary>
        Email = 5,
    }

    /// <summary>
    /// The terminal that <see cref="Input"/> reads from. <see cref="ConsoleTerminal"/> is the real one; tests give their own.
    /// Prompts go to the standard error, as with Bash read -p.
    /// </summary>
    public interface ITerminal
    {
        /// <summary>Reads a line with the line editor: the text can be edited, and Up and Down go through the history. Bash: read -e -i.</summary>
        /// <param name="prompt">The prompt.</param>
        /// <param name="text">The text that the line starts with.</param>
        /// <param name="history">The history, oldest first.</param>
        /// <returns>The line, or null at the end of the input.</returns>
        string? EditLine(string prompt, string text, IReadOnlyList<string> history);

        /// <summary>Reads a line without the line editor. Bash: read -r -p.</summary>
        /// <param name="prompt">The prompt.</param>
        /// <returns>The line, or null at the end of the input.</returns>
        string? ReadLine(string prompt);

        /// <summary>Reads one key, and echoes it. Bash: read -n1 (without -p).</summary>
        /// <returns>The character, an empty string for Enter, or null at the end of the input.</returns>
        string? ReadKey();

        /// <summary>Writes a prompt or a line break to the standard error.</summary>
        /// <param name="text">The text.</param>
        void Write(string text);
    }

    /// <summary>
    /// The real terminal. The line editor is RadLine; Up and Down are bound to the history. If the input or the standard error
    /// is not a terminal, a line is read as it is, and the start text is not used (as Bash read -e does).
    /// </summary>
    public sealed class ConsoleTerminal : ITerminal
    {
        private readonly IAnsiConsole _console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(Console.Error),
        });

        /// <inheritdoc/>
        public string? EditLine(string prompt, string text, IReadOnlyList<string> history)
        {
            if (Console.IsInputRedirected || Console.IsErrorRedirected)
                return ReadLine(prompt);

            // RadLine writes a space after the prompt; the prompts (as for read -p) end with their own space.
            string shown = prompt.EndsWith(" ", StringComparison.Ordinal) ? prompt.Substring(0, prompt.Length - 1) : prompt;

            // RadLine's Prompt and Text are init properties: the only reason why this project uses C# 9.
            var editor = new LineEditor(_console)
            {
                Prompt = new LineEditorPrompt(Markup.Escape(shown), string.Empty),
                Text = text,
            };
            editor.KeyBindings.Add<PreviousHistoryCommand>(ConsoleKey.UpArrow, (ConsoleModifiers?)null);
            editor.KeyBindings.Add<NextHistoryCommand>(ConsoleKey.DownArrow, (ConsoleModifiers?)null);
            foreach (string entry in history)
                editor.History.Add(entry);
            return editor.ReadLine(CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <inheritdoc/>
        public string? ReadLine(string prompt)
        {
            Write(prompt);
            return Console.In.ReadLine();
        }

        /// <inheritdoc/>
        public string? ReadKey()
        {
            if (Console.IsInputRedirected)
            {
                int c = Console.In.Read();
                if (c < 0)
                    return null;
                return c == '\n' ? string.Empty : ((char)c).ToString();
            }
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Write("\n");
                return string.Empty;
            }
            Write(key.KeyChar.ToString());
            return key.KeyChar.ToString();
        }

        /// <inheritdoc/>
        public void Write(string text)
        {
            Console.Error.Write(text);
            Console.Error.Flush();
        }
    }

    /// <summary>
    /// User input: a line editor with a private history, single keys, file name editing and prompts. Port of lib/input.sh.
    /// </summary>
    /// <remarks>
    /// <para>Bash passes a variable name for the result; here the result is the return value (or an out parameter, when the
    /// Bash function also has an exit status). Bash EditorLine also fills arrays and dictionaries; the caller splits the text.</para>
    /// <para>Not ported: <c>set -o vi</c> (vi mode is not required), and the extra read options that the Bash functions pass
    /// on ($3+ or $4+, such as -n, -s or -t).</para>
    /// </remarks>
    public sealed class Input
    {
        private readonly Logger _log;
        private readonly Runner _runner;
        private readonly ITerminal _terminal;
        private readonly List<string> _history = new List<string>();
        private bool _historyInit;

        /// <summary>Creates the input functions.</summary>
        /// <param name="log">The logger.</param>
        /// <param name="runner">The runner, for EditFilename's mv.</param>
        /// <param name="terminal">The terminal. Default: <see cref="ConsoleTerminal"/>.</param>
        public Input(Logger log, Runner runner, ITerminal? terminal = null)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _terminal = terminal ?? new ConsoleTerminal();
        }

        /// <summary>The prompt when a function is given an empty one. Empty means "> ". Bash: $PROMPT.</summary>
        public string DefaultPrompt { get; set; } = string.Empty;

        /// <summary>True if the last <see cref="EditorLine"/> found the end of the input (Ctrl+D, or the end of a pipe).</summary>
        public bool EndOfInput { get; private set; }

        /// <summary>The private history, oldest first.</summary>
        public IReadOnlyList<string> History => _history;

        /// <summary>Starts an empty private history: from now on, lines that are read go into it. Bash: InitHistory.</summary>
        public void InitHistory()
        {
            _history.Clear();
            _historyInit = true;
        }

        /// <summary>Adds a line to the history, if <see cref="InitHistory"/> was called and the line is not empty. Bash: PushHistory.</summary>
        /// <param name="histEntry">The line.</param>
        public void PushHistory(string? histEntry)
        {
            if (_historyInit && !string.IsNullOrEmpty(histEntry))
                _history.Add(histEntry!);
        }

        /// <summary>Empties the history. Bash: ClearHistory.</summary>
        public void ClearHistory()
        {
            _history.Clear();
        }

        /// <summary>
        /// Reads a line with the line editor and adds it to the history. Writes a line break to the standard output first
        /// (as Bash does). Bash: EditorLine.
        /// </summary>
        /// <param name="prompt">The prompt. Empty: <see cref="DefaultPrompt"/>, or "> ".</param>
        /// <param name="text">The text that the user starts with.</param>
        /// <returns>The line. Empty at the end of the input (Bash: read fails and the variable is empty); then
        /// <see cref="EndOfInput"/> is true.</returns>
        public string EditorLine(string? prompt, string? text = null)
        {
            _log.Output.Write("\n");
            _log.Output.Flush();
            string? line = _terminal.EditLine(GetPrompt(prompt), text ?? string.Empty, _history);
            EndOfInput = line == null;
            string input = line ?? string.Empty;
            PushHistory(input);
            return input;
        }

        /// <summary>Reads a line without the line editor, and adds it to the history. Bash: ReadLine.</summary>
        /// <param name="prompt">The prompt. Empty: <see cref="DefaultPrompt"/>, or "> ".</param>
        /// <returns>The line. Empty at the end of the input.</returns>
        public string ReadLine(string? prompt)
        {
            string input = _terminal.ReadLine(GetPrompt(prompt)) ?? string.Empty;
            PushHistory(input);
            return input;
        }

        /// <summary>Reads one key. It does not go into the history. Bash: ReadChar.</summary>
        /// <param name="prompt">The prompt. Empty: <see cref="DefaultPrompt"/>, or "> ".</param>
        /// <returns>The character. Empty for Enter and at the end of the input.</returns>
        public string ReadChar(string? prompt)
        {
            _terminal.Write(GetPrompt(prompt));
            return _terminal.ReadKey() ?? string.Empty;
        }

        /// <summary>
        /// Reads keys until Enter or one of the trigger characters, and adds the text to the history. A trigger character is
        /// part of the text, and a line break is written after it. Bash: TriggerLine.
        /// </summary>
        /// <remarks>
        /// Bash bugs fixed: the loop tested $triggerChars, which is never set (the variable is $_triggerChars); with that fixed,
        /// the empty first key matched as a regular expression, so the loop never ran. The trigger characters were a regular
        /// expression too, with a literal "\n" added (so "\" and "n" were triggers). The prompt was written before each key.
        /// </remarks>
        /// <param name="prompt">The prompt. Empty: <see cref="DefaultPrompt"/>, or "> ".</param>
        /// <param name="triggerChars">The characters that end the input at once.</param>
        /// <returns>The text. At the end of the input, the text up to there.</returns>
        public string TriggerLine(string? prompt, string? triggerChars)
        {
            string triggers = triggerChars ?? string.Empty;
            var buffer = new System.Text.StringBuilder();
            _terminal.Write(GetPrompt(prompt));
            while (true)
            {
                string? key = _terminal.ReadKey();
                if (string.IsNullOrEmpty(key))
                    break;
                buffer.Append(key);
                if (triggers.Contains(key, StringComparison.Ordinal))
                {
                    _terminal.Write("\n");
                    break;
                }
            }
            string input = buffer.ToString();
            PushHistory(input);
            return input;
        }

        /// <summary>
        /// Lets the user edit a file name in the line editor, without the extension unless <paramref name="extension"/> is
        /// set. Optionally renames the file (mv -i, with sudo if the user can use it). Bash: EditFilename.
        /// </summary>
        /// <remarks>
        /// Bash bugs fixed: an empty name was not cancelled (the extension was added first, so the file became ".mp4"); a
        /// file without an extension got its own name as the extension ("a" became "b.a"); a file in "/" became "//b.mp4".
        /// </remarks>
        /// <param name="filename">The file name, with its path.</param>
        /// <param name="newName">The new file name, with the path of <paramref name="filename"/> (Bash: stdout). Empty if cancelled.</param>
        /// <param name="rename">Rename the file on disk. Bash: -r.</param>
        /// <param name="extension">Edit the extension too. Bash: -e.</param>
        /// <returns>0, 1 if no file name is given or the edit is cancelled, or the exit status of mv.</returns>
        public int EditFilename(string? filename, out string newName, bool rename = false, bool extension = false)
        {
            newName = string.Empty;
            if (string.IsNullOrEmpty(filename))
                return 1;

            string path = DirName(filename!);
            string oldName = Path.GetFileName(filename!);
            string edited;
            if (extension)
            {
                edited = EditorLine("New Filename> ", oldName);
            }
            else
            {
                string ext = GetFileExtension(filename);
                edited = EditorLine("New Filename> ", GetBaseFilename(filename));
                if (edited.Length > 0 && ext.Length > 0)
                    edited += "." + ext;
            }

            if (edited.Length == 0 || edited == oldName)
            {
                _log.LogErrorCovert("Filename edit cancelled!\n");
                return 1;
            }

            newName = (path.EndsWith("/", StringComparison.Ordinal) ? path : path + "/") + edited;
            if (!rename)
                return 0;
            _log.LogErrorCovert("Renaming file on disk...\n");
            return _runner.Run(RunMode.Auto, "mv", "-i", filename!, newName);
        }

        /// <summary>Gives the file name without its path and extension (the text after the last dot). Bash: GetBaseFilename.</summary>
        /// <param name="filename">The file name, with or without a path.</param>
        /// <returns>The name, or an empty string if no name is given.</returns>
        public static string GetBaseFilename(string? filename)
        {
            if (string.IsNullOrEmpty(filename))
                return string.Empty;
            string name = Path.GetFileName(filename);
            int dot = name.LastIndexOf('.');
            return dot < 0 ? name : name.Substring(0, dot);
        }

        /// <summary>Gives the extension of a file name, without the dot. Bash: GetFileExtension.</summary>
        /// <remarks>
        /// Bash bugs fixed: a name without a dot gave the whole name, and a dot in a directory name gave the rest of the path
        /// ("a.d/b" gave "d/b"). Both now give an empty string.
        /// </remarks>
        /// <param name="filename">The file name, with or without a path.</param>
        /// <returns>The extension, or an empty string.</returns>
        public static string GetFileExtension(string? filename)
        {
            if (string.IsNullOrEmpty(filename))
                return string.Empty;
            string name = Path.GetFileName(filename);
            int dot = name.LastIndexOf('.');
            return dot < 0 ? string.Empty : name.Substring(dot + 1);
        }

        /// <summary>Asks the user for input of a given kind. Bash: Prompt.</summary>
        /// <remarks>
        /// Bash bugs fixed: the type was read from $ptype but set in $pType, so it always returned 99. Selection compared the
        /// length of the first option with 1 (as text), built its option list into one string, and showed the options
        /// unchanged; it now needs two options or more and shows them as "Y/n/q" (the first is the default, in upper case).
        /// Integer compared $p, which is never set, and treated text as 0; text that is not a number is now invalid (3).
        /// </remarks>
        /// <param name="message">The message to the user.</param>
        /// <param name="type">The kind of input.</param>
        /// <param name="value">The input (Bash: stdout). Empty if it is invalid or the call is wrong.</param>
        /// <param name="validation">Selection: the options, the default first. Integer: one value "Min-Max". Otherwise not used.</param>
        /// <returns>0, 3 if the input is invalid, or 99 if the call is wrong or the type is not implemented.</returns>
        public int Prompt(string message, PromptType type, out string value, params string[] validation)
        {
            value = string.Empty;
            switch (type)
            {
                case PromptType.Freeform:
                    value = EditorLine(message + " ");
                    return 0;

                case PromptType.Selection:
                    if (validation == null || validation.Length < 2)
                        return 99;
                    var options = new string[validation.Length];
                    options[0] = validation[0].ToUpperInvariant();
                    for (int i = 1; i < validation.Length; i++)
                        options[i] = validation[i].ToLowerInvariant();
                    value = ReadChar(message + " [" + string.Join("/", options) + "]? ");
                    return 0;

                case PromptType.Integer:
                    string[] range = validation != null && validation.Length > 0 ? validation[0].Split('-') : new string[0];
                    long min, max;
                    if (range.Length != 2 || !TryParseInteger(range[0], out min) || !TryParseInteger(range[1], out max))
                        return 99;
                    string input = ReadLine(message + " ");
                    long number;
                    if (!TryParseInteger(input, out number) || number < min || number > max)
                    {
                        _log.LogError("Value entered " + input + " does not fall within expected range " + range[0] + "-" + range[1]);
                        return 3;
                    }
                    value = input;
                    return 0;

                case PromptType.Phone:
                    _log.LogError("Phone number entry not yet implemented.");
                    return 99;

                case PromptType.Email:
                    _log.LogError("Email address entry not yet implemented.");
                    return 99;

                default:
                    return 99;
            }
        }

        /// <summary><see cref="Prompt"/>, if verbose mode is set; otherwise 1 and an empty value. Bash: PromptVerbose.</summary>
        /// <param name="message">The message to the user.</param>
        /// <param name="type">The kind of input.</param>
        /// <param name="value">The input.</param>
        /// <param name="validation">See <see cref="Prompt"/>.</param>
        /// <returns>The status of <see cref="Prompt"/>, or 1.</returns>
        public int PromptVerbose(string message, PromptType type, out string value, params string[] validation)
        {
            value = string.Empty;
            return _log.LogVerboseEnabled() ? Prompt(message, type, out value, validation) : 1;
        }

        /// <summary><see cref="Prompt"/>, if debug mode is set; otherwise 1 and an empty value. Bash: PromptDebug.</summary>
        /// <param name="message">The message to the user.</param>
        /// <param name="type">The kind of input.</param>
        /// <param name="value">The input.</param>
        /// <param name="validation">See <see cref="Prompt"/>.</param>
        /// <returns>The status of <see cref="Prompt"/>, or 1.</returns>
        public int PromptDebug(string message, PromptType type, out string value, params string[] validation)
        {
            value = string.Empty;
            return _log.LogDebugEnabled() ? Prompt(message, type, out value, validation) : 1;
        }

        private string GetPrompt(string? prompt)
        {
            if (!string.IsNullOrEmpty(prompt))
                return prompt!;
            return string.IsNullOrEmpty(DefaultPrompt) ? "> " : DefaultPrompt;
        }

        // The directory part as dirname gives it: "." for a name without a path, "/" for a file in "/".
        private static string DirName(string filename)
        {
            string trimmed = filename.Length > 1 ? filename.TrimEnd('/') : filename;
            int slash = trimmed.LastIndexOf('/');
            if (slash < 0)
                return ".";
            return slash == 0 ? "/" : trimmed.Substring(0, slash);
        }

        private static bool TryParseInteger(string text, out long number)
        {
            return long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
        }
    }
}
