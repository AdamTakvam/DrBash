using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DrDotNet.Lib
{
    /// <summary>
    /// Reads the Bash syntax of the Dr. Bash data files, and quotes values in that syntax.
    /// </summary>
    /// <remarks>
    /// <para>Bash sources the configuration files (global.conf, media-scripts.conf) and evaluates the tag files
    /// (media-fixtags-*.shdata). C# cannot do that, so this class reads the part of Bash that the files use:
    /// variable assignments and associative array literals, with the quoting and expansion rules of Bash.</para>
    /// <para>Supported: unquoted words with backslash escapes, '...', "...", $'...', $NAME, ${NAME}, ~/ at the start
    /// of a word, comments, "export", line continuations, and ";" between assignments.</para>
    /// <para>Not supported, and reported as an error: commands, command substitution ($(...) and `...`), other
    /// parameter expansions (${NAME:-x}), and special parameters ($1, $?).</para>
    /// </remarks>
    public static class ShellSyntax
    {
        /// <summary>Reads the variable assignments of a file that Bash would source.</summary>
        /// <param name="text">The file text.</param>
        /// <param name="lookup">Gives the value of a variable for $NAME, or null if it is not set. HOME is used for ~/.</param>
        /// <param name="errors">Gets a message for each statement that is not an assignment, or that cannot be read. That statement is skipped.</param>
        /// <returns>The assignments in their order. A later assignment to the same name comes after the earlier one.</returns>
        public static IReadOnlyList<KeyValuePair<string, string>> ParseAssignments(string text, Func<string, string?> lookup, IList<string> errors)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            if (lookup == null)
                throw new ArgumentNullException(nameof(lookup));
            if (errors == null)
                throw new ArgumentNullException(nameof(errors));

            var assignments = new List<KeyValuePair<string, string>>();
            var assigned = new Dictionary<string, string>(StringComparer.Ordinal);
            var reader = new Reader(text, name => assigned.TryGetValue(name, out string? value) ? value : lookup(name));

            while (true)
            {
                reader.SkipBlanks(newlines: true);
                if (reader.AtEnd)
                    break;

                int line = reader.Line;
                try
                {
                    ReadStatement(reader, assignments, assigned);
                }
                catch (FormatException ex)
                {
                    errors.Add(string.Format(CultureInfo.InvariantCulture, "line {0}: {1}", line, ex.Message));
                    reader.SkipLine();
                }
            }
            return assignments;
        }

        /// <summary>
        /// Reads an associative array literal, as Bash evaluates it: ([key]=value ...).
        /// Lines that start with # (after spaces) are removed first, as the Bash scripts do with grep.
        /// </summary>
        /// <param name="text">The file text.</param>
        /// <param name="lookup">Gives the value of a variable for $NAME, or null if it is not set. HOME is used for ~/.</param>
        /// <param name="errors">Gets a message for each problem.</param>
        /// <returns>The keys and values in their order (a repeated key keeps its last value), or null if there is an error.</returns>
        public static IReadOnlyDictionary<string, string>? ParseAssociativeArray(string text, Func<string, string?> lookup, IList<string> errors)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            if (lookup == null)
                throw new ArgumentNullException(nameof(lookup));
            if (errors == null)
                throw new ArgumentNullException(nameof(errors));

            var reader = new Reader(RemoveCommentLines(text), lookup);
            try
            {
                reader.SkipBlanks(newlines: true);
                if (!reader.TryRead('('))
                    throw new FormatException("an associative array starts with (");
                Dictionary<string, string> result = ReadAssociativeBody(reader, lookup);
                ReadEnd(reader);
                return result;
            }
            catch (FormatException ex)
            {
                errors.Add(string.Format(CultureInfo.InvariantCulture, "line {0}: {1}", reader.Line, ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Tells whether a data file assigns the variable as an array (the new format of the media data files):
        /// a line that starts with NAME=( or declare -A NAME=( (after spaces). Bash: the IsOldDataFile function, negated.
        /// </summary>
        /// <param name="text">The file text.</param>
        /// <param name="name">The variable name.</param>
        /// <returns>True for the new format, false for the old one.</returns>
        public static bool HasArrayAssignment(string text, string name)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            if (!IsName(name))
                throw new ArgumentException("not a variable name: " + name, nameof(name));
            return Regex.IsMatch(text, @"^[ \t\r\f\v]*(declare[ \t]+-A[ \t]+)?" + name + @"=\(", RegexOptions.Multiline);
        }

        /// <summary>
        /// Reads a data file that assigns one list, as Bash sources it: NAME=( word ... ).
        /// Lines that start with # (after spaces) are removed first. Bash: source FILE.
        /// </summary>
        /// <param name="text">The file text.</param>
        /// <param name="name">The variable the file must assign.</param>
        /// <param name="lookup">Gives the value of a variable for $NAME, or null if it is not set. HOME is used for ~/.</param>
        /// <param name="errors">Gets a message for each problem.</param>
        /// <returns>The entries in their order, or null if there is an error.</returns>
        public static IReadOnlyList<string>? ParseArrayAssignment(string text, string name, Func<string, string?> lookup, IList<string> errors)
        {
            CheckArguments(text, name, lookup, errors);

            var reader = new Reader(RemoveCommentLines(text), lookup);
            try
            {
                reader.SkipBlanks(newlines: true);
                ReadArrayStart(reader, name);

                var result = new List<string>();
                while (true)
                {
                    reader.SkipBlanks(newlines: true);
                    if (reader.AtEnd)
                        throw new FormatException("the ) at the end of the array is missing");
                    if (reader.TryRead(')'))
                        break;
                    result.Add(reader.ReadWord(inArray: true));
                }
                ReadEnd(reader);
                return result;
            }
            catch (FormatException ex)
            {
                errors.Add(string.Format(CultureInfo.InvariantCulture, "line {0}: {1}", reader.Line, ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Reads a data file that declares one associative array, as Bash sources it: declare -A NAME=( [key]=value ... ).
        /// Lines that start with # (after spaces) are removed first. Bash: source FILE.
        /// </summary>
        /// <param name="text">The file text.</param>
        /// <param name="name">The variable the file must declare.</param>
        /// <param name="lookup">Gives the value of a variable for $NAME, or null if it is not set. HOME is used for ~/.</param>
        /// <param name="errors">Gets a message for each problem.</param>
        /// <returns>The keys and values in their order (a repeated key keeps its last value), or null if there is an error.</returns>
        public static IReadOnlyDictionary<string, string>? ParseAssociativeArrayAssignment(string text, string name, Func<string, string?> lookup, IList<string> errors)
        {
            CheckArguments(text, name, lookup, errors);

            var reader = new Reader(RemoveCommentLines(text), lookup);
            try
            {
                reader.SkipBlanks(newlines: true);
                if (reader.ReadName() != "declare" || !reader.PeekIsBlank())
                    throw new FormatException("the file must start with declare -A " + name + "=(");
                reader.SkipBlanks(newlines: false);
                if (!reader.TryRead('-') || !reader.TryRead('A') || !reader.PeekIsBlank())
                    throw new FormatException("the file must start with declare -A " + name + "=(");
                reader.SkipBlanks(newlines: false);
                ReadArrayStart(reader, name);
                Dictionary<string, string> result = ReadAssociativeBody(reader, lookup);
                ReadEnd(reader);
                return result;
            }
            catch (FormatException ex)
            {
                errors.Add(string.Format(CultureInfo.InvariantCulture, "line {0}: {1}", reader.Line, ex.Message));
                return null;
            }
        }

        /// <summary>
        /// Splits a line into words as Bash eval does, with quote removal and expansion (see the remarks of the class).
        /// For example, findvideo reads the parameters of a command with it.
        /// </summary>
        /// <param name="text">The line.</param>
        /// <param name="lookup">Gives the value of a variable for $NAME, or null if it is not set. HOME is used for ~/.</param>
        /// <param name="errors">Gets a message if the line cannot be read.</param>
        /// <returns>The words, or null if there is an error.</returns>
        public static IReadOnlyList<string>? SplitWords(string text, Func<string, string?> lookup, IList<string> errors)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            if (lookup == null)
                throw new ArgumentNullException(nameof(lookup));
            if (errors == null)
                throw new ArgumentNullException(nameof(errors));

            var reader = new Reader(text, lookup);
            var words = new List<string>();
            try
            {
                while (true)
                {
                    reader.SkipBlanks(newlines: false);
                    if (reader.AtEnd)
                        break;
                    if (reader.AtEndOfStatement())
                        throw new FormatException("commands after ; or a line break are not supported");
                    words.Add(reader.ReadWord(inArray: false));
                }
            }
            catch (FormatException ex)
            {
                errors.Add(ex.Message);
                return null;
            }
            return words;
        }

        /// <summary>Quotes a value so that Bash, and <see cref="ParseAssignments"/>, read it back exactly.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The value as it is if it has only safe characters, $'...' if it has control characters, or else '...'.</returns>
        public static string Quote(string value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));
            if (value.Length == 0)
                return "''";

            bool safe = value[0] != '~';
            bool control = false;
            foreach (char c in value)
            {
                if (char.IsControl(c))
                    control = true;
                if (!IsSafe(c))
                    safe = false;
            }
            if (safe)
                return value;
            if (!control)
                return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

            var quoted = new StringBuilder("$'");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': quoted.Append("\\\\"); break;
                    case '\'': quoted.Append("\\'"); break;
                    case '\n': quoted.Append("\\n"); break;
                    case '\t': quoted.Append("\\t"); break;
                    case '\r': quoted.Append("\\r"); break;
                    default:
                        if (char.IsControl(c))
                            quoted.Append(string.Format(CultureInfo.InvariantCulture, "\\x{0:x2}", (int)c));
                        else
                            quoted.Append(c);
                        break;
                }
            }
            return quoted.Append('\'').ToString();
        }

        /// <summary>Tells if text is a valid Bash variable name.</summary>
        /// <param name="name">The text.</param>
        public static bool IsName(string? name)
        {
            if (string.IsNullOrEmpty(name) || char.IsDigit(name[0]))
                return false;
            foreach (char c in name)
            {
                if (!IsNameChar(c))
                    return false;
            }
            return true;
        }

        private static void CheckArguments(string text, string name, Func<string, string?> lookup, IList<string> errors)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            if (!IsName(name))
                throw new ArgumentException("not a variable name: " + name, nameof(name));
            if (lookup == null)
                throw new ArgumentNullException(nameof(lookup));
            if (errors == null)
                throw new ArgumentNullException(nameof(errors));
        }

        /// <summary>Removes the lines that start with # (after spaces), as the Bash scripts do with grep.</summary>
        private static string RemoveCommentLines(string text)
        {
            var lines = new List<string>();
            foreach (string line in text.Split('\n'))
            {
                if (!line.TrimStart(' ', '\t', '\r', '\f', '\v').StartsWith("#", StringComparison.Ordinal))
                    lines.Add(line);
            }
            return string.Join("\n", lines);
        }

        /// <summary>Reads NAME=( of an array assignment.</summary>
        private static void ReadArrayStart(Reader reader, string name)
        {
            if (reader.ReadName() != name || !reader.TryRead('=') || !reader.TryRead('('))
                throw new FormatException("the file must assign the array " + name + "=(");
        }

        /// <summary>Reads the elements of an associative array after the (, up to and with the ).</summary>
        private static Dictionary<string, string> ReadAssociativeBody(Reader reader, Func<string, string?> lookup)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            while (true)
            {
                reader.SkipBlanks(newlines: true);
                if (reader.AtEnd)
                    throw new FormatException("the ) at the end of the array is missing");
                if (reader.TryRead(')'))
                    return result;
                if (!reader.TryRead('['))
                    throw new FormatException("each element of an associative array needs a [key]");

                string key = new Reader(reader.ReadSubscript(), lookup).ReadWord(inArray: false);
                if (!reader.TryRead('='))
                    throw new FormatException("= must follow [" + key + "]");
                result[key] = reader.ReadWord(inArray: true);
            }
        }

        /// <summary>Checks that nothing but blanks and comments follows the ) at the end of the array.</summary>
        private static void ReadEnd(Reader reader)
        {
            reader.SkipBlanks(newlines: true);
            if (!reader.AtEnd)
                throw new FormatException("there is text after the ) at the end of the array");
        }

        private static void ReadStatement(Reader reader, List<KeyValuePair<string, string>> assignments, Dictionary<string, string> assigned)
        {
            bool export = false;
            while (true)
            {
                string name = reader.ReadName();
                if ((name == "export" || name == "readonly") && !export && reader.PeekIsBlank())
                {
                    export = true;
                    reader.SkipBlanks(newlines: false);
                    continue;
                }
                if (name.Length == 0 || !reader.TryRead('='))
                {
                    // "export NAME" without a value only exports a variable: there is nothing to assign.
                    if (export && name.Length > 0)
                    {
                        reader.SkipBlanks(newlines: false);
                        if (reader.AtEndOfStatement())
                        {
                            reader.SkipStatementEnd();
                            return;
                        }
                    }
                    throw new FormatException("only variable assignments are supported (NAME=value)");
                }

                string value = reader.ReadWord(inArray: false);
                assignments.Add(new KeyValuePair<string, string>(name, value));
                assigned[name] = value;

                reader.SkipBlanks(newlines: false);
                if (reader.AtEndOfStatement())
                {
                    reader.SkipStatementEnd();
                    return;
                }
            }
        }

        private static bool IsNameChar(char c)
        {
            return c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        private static bool IsSafe(char c)
        {
            return IsNameChar(c) || "./:@%+,=-".IndexOf(c) >= 0;
        }

        /// <summary>Reads Bash words from text.</summary>
        private sealed class Reader
        {
            private readonly string _text;
            private readonly Func<string, string?> _lookup;
            private int _position;

            public Reader(string text, Func<string, string?> lookup)
            {
                _text = text;
                _lookup = lookup;
                Line = 1;
            }

            public int Line { get; private set; }

            public bool AtEnd => _position >= _text.Length;

            private char Current => _text[_position];

            public bool TryRead(char c)
            {
                if (AtEnd || Current != c)
                    return false;
                Advance();
                return true;
            }

            public bool PeekIsBlank()
            {
                return !AtEnd && (Current == ' ' || Current == '\t');
            }

            /// <summary>Skips spaces, tabs and comments, and also line breaks and semicolons if <paramref name="newlines"/> is true.</summary>
            public void SkipBlanks(bool newlines)
            {
                while (!AtEnd)
                {
                    char c = Current;
                    if (c == ' ' || c == '\t' || c == '\r')
                        Advance();
                    else if (c == '\\' && _position + 1 < _text.Length && _text[_position + 1] == '\n')
                    {
                        Advance();
                        Advance();
                    }
                    else if (c == '#')
                        SkipComment();
                    else if (newlines && (c == '\n' || c == ';'))
                        Advance();
                    else
                        break;
                }
            }

            public bool AtEndOfStatement()
            {
                return AtEnd || Current == '\n' || Current == ';' || Current == '#';
            }

            public void SkipStatementEnd()
            {
                if (!AtEnd && Current == '#')
                    SkipComment();
                if (!AtEnd && (Current == '\n' || Current == ';'))
                    Advance();
            }

            public void SkipLine()
            {
                while (!AtEnd && Current != '\n')
                    Advance();
            }

            public string ReadName()
            {
                int start = _position;
                while (!AtEnd && IsNameChar(Current) && !(_position == start && char.IsDigit(Current)))
                    Advance();
                return _text.Substring(start, _position - start);
            }

            /// <summary>Reads the text of a subscript after [, up to the matching ], as Bash does (nested brackets and quotes count).</summary>
            public string ReadSubscript()
            {
                var key = new StringBuilder();
                int depth = 0;
                while (true)
                {
                    if (AtEnd)
                        throw new FormatException("the ] after a key is missing");
                    char c = Current;
                    if (c == ']' && depth == 0)
                    {
                        Advance();
                        return key.ToString();
                    }
                    if (c == '[')
                        depth++;
                    else if (c == ']')
                        depth--;

                    if (c == '\\' && _position + 1 < _text.Length)
                    {
                        key.Append(c);
                        Advance();
                        key.Append(Current);
                        Advance();
                    }
                    else if (c == '\'' || c == '"')
                    {
                        int start = _position;
                        Advance();
                        while (!AtEnd && Current != c)
                        {
                            if (c == '"' && Current == '\\')
                                Advance();
                            if (!AtEnd)
                                Advance();
                        }
                        if (AtEnd)
                            throw new FormatException("a closing quote is missing");
                        Advance();
                        key.Append(_text, start, _position - start);
                    }
                    else
                    {
                        key.Append(c);
                        Advance();
                    }
                }
            }

            /// <summary>Reads one word, with quote removal and expansion. In an array, ) also ends the word.</summary>
            public string ReadWord(bool inArray)
            {
                var word = new StringBuilder();
                bool start = true;
                while (!AtEnd)
                {
                    char c = Current;
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == ';' || (inArray && c == ')'))
                        break;
                    if (c == '(' || c == ')' || c == '<' || c == '>' || c == '|' || c == '&')
                        throw new FormatException("the character " + c + " is not supported here");

                    if (c == '\\')
                    {
                        Advance();
                        if (AtEnd)
                            word.Append('\\');
                        else if (Current == '\n')
                            Advance();
                        else
                        {
                            word.Append(Current);
                            Advance();
                        }
                    }
                    else if (c == '\'')
                    {
                        Advance();
                        ReadSingleQuoted(word);
                    }
                    else if (c == '"')
                    {
                        Advance();
                        ReadDoubleQuoted(word);
                    }
                    else if (c == '$')
                    {
                        Advance();
                        if (TryRead('\''))
                            ReadAnsiC(word);
                        else
                            ReadExpansion(word);
                    }
                    else if (c == '`')
                        throw new FormatException("command substitution is not supported");
                    else if (c == '~' && start && IsTildeEnd(_position + 1, inArray))
                    {
                        Advance();
                        word.Append(_lookup("HOME") ?? "~");
                    }
                    else
                    {
                        word.Append(c);
                        Advance();
                    }
                    start = false;
                }
                return word.ToString();
            }

            private bool IsTildeEnd(int next, bool inArray)
            {
                if (next >= _text.Length)
                    return true;
                char c = _text[next];
                return c == '/' || c == ' ' || c == '\t' || c == '\n' || c == ';' || (inArray && c == ')');
            }

            private void ReadSingleQuoted(StringBuilder word)
            {
                while (!AtEnd && Current != '\'')
                {
                    word.Append(Current);
                    Advance();
                }
                if (!TryRead('\''))
                    throw new FormatException("a closing ' is missing");
            }

            private void ReadDoubleQuoted(StringBuilder word)
            {
                while (!AtEnd && Current != '"')
                {
                    char c = Current;
                    if (c == '\\' && _position + 1 < _text.Length)
                    {
                        char next = _text[_position + 1];
                        Advance();
                        if (next == '\n')
                            Advance();
                        else if (next == '$' || next == '`' || next == '"' || next == '\\')
                        {
                            word.Append(next);
                            Advance();
                        }
                        else
                            word.Append('\\');
                    }
                    else if (c == '$')
                    {
                        Advance();
                        ReadExpansion(word);
                    }
                    else if (c == '`')
                        throw new FormatException("command substitution is not supported");
                    else
                    {
                        word.Append(c);
                        Advance();
                    }
                }
                if (!TryRead('"'))
                    throw new FormatException("a closing \" is missing");
            }

            // After $: a name, {name}, or a $ that stays as it is.
            private void ReadExpansion(StringBuilder word)
            {
                if (AtEnd)
                {
                    word.Append('$');
                    return;
                }
                char c = Current;
                if (c == '(')
                    throw new FormatException("command substitution is not supported");
                if (c == '{')
                {
                    Advance();
                    int start = _position;
                    while (!AtEnd && Current != '}')
                        Advance();
                    if (AtEnd)
                        throw new FormatException("a closing } is missing");
                    string name = _text.Substring(start, _position - start);
                    Advance();
                    if (!IsName(name))
                        throw new FormatException("only ${NAME} is supported, not ${" + name + "}");
                    word.Append(_lookup(name) ?? string.Empty);
                    return;
                }
                if (char.IsDigit(c) || "@*#?$!-".IndexOf(c) >= 0)
                    throw new FormatException("the special parameter $" + c + " is not supported");
                string varName = ReadName();
                if (varName.Length == 0)
                    word.Append('$');
                else
                    word.Append(_lookup(varName) ?? string.Empty);
            }

            // $'...': the escape sequences of Bash ANSI-C quoting.
            private void ReadAnsiC(StringBuilder word)
            {
                while (!AtEnd && Current != '\'')
                {
                    char c = Current;
                    Advance();
                    if (c != '\\' || AtEnd)
                    {
                        word.Append(c);
                        continue;
                    }

                    char e = Current;
                    Advance();
                    switch (e)
                    {
                        case 'a': word.Append('\a'); break;
                        case 'b': word.Append('\b'); break;
                        case 'e':
                        case 'E': word.Append('\u001b'); break;
                        case 'f': word.Append('\f'); break;
                        case 'n': word.Append('\n'); break;
                        case 'r': word.Append('\r'); break;
                        case 't': word.Append('\t'); break;
                        case 'v': word.Append('\v'); break;
                        case '\\': word.Append('\\'); break;
                        case '\'': word.Append('\''); break;
                        case '"': word.Append('"'); break;
                        case '?': word.Append('?'); break;
                        case 'x': AppendCode(word, ReadDigits(16, 2)); break;
                        case 'u': AppendCode(word, ReadDigits(16, 4)); break;
                        case 'U': AppendCode(word, ReadDigits(16, 8)); break;
                        case 'c':
                            if (AtEnd)
                                throw new FormatException("\\c needs a character");
                            word.Append((char)(char.ToUpperInvariant(Current) & 0x1f));
                            Advance();
                            break;
                        default:
                            if (e >= '0' && e <= '7')
                            {
                                _position--;
                                AppendCode(word, ReadDigits(8, 3));
                            }
                            else
                                word.Append('\\').Append(e);
                            break;
                    }
                }
                if (!TryRead('\''))
                    throw new FormatException("a closing ' is missing");
            }

            private int? ReadDigits(int radix, int max)
            {
                int value = 0;
                int count = 0;
                while (count < max && !AtEnd)
                {
                    int digit = Uri.IsHexDigit(Current) ? Convert.ToInt32(Current.ToString(), 16) : -1;
                    if (digit < 0 || digit >= radix)
                        break;
                    value = (value * radix) + digit;
                    count++;
                    Advance();
                }
                return count == 0 ? (int?)null : value;
            }

            private static void AppendCode(StringBuilder word, int? code)
            {
                if (code == null)
                    throw new FormatException("an escape sequence needs digits");
                word.Append(char.ConvertFromUtf32(code.Value));
            }

            private void SkipComment()
            {
                while (!AtEnd && Current != '\n')
                    Advance();
            }

            private void Advance()
            {
                if (_text[_position] == '\n')
                    Line++;
                _position++;
            }
        }
    }
}
