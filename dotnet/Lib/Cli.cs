using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DrDotNet.Lib.Log;

namespace DrDotNet.Lib
{
    /// <summary>
    /// Reads command-line parameters: flags (-a, --name), named parameters (-a=value, --name=value) and stand-alone
    /// parameters (value). Port of lib/cli.sh.
    /// </summary>
    /// <remarks>
    /// <para>A value comes after an equals sign only. "-a value" and "--name value" are not supported.</para>
    /// <para>"--" must be the last parameter. It means "read more parameters from standard input", not "end of the flags".</para>
    /// <para>Not ported, because .NET does it: the = function (Dr. Bash's source) and SOURCED_PARAM.</para>
    /// </remarks>
    public sealed class Cli
    {
        private readonly Logger _log;

        /// <summary>Creates a parameter reader.</summary>
        /// <param name="log">The logger for the error messages.</param>
        public Cli(Logger log)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>The largest number of characters in a short flag name (-a). Above 1, combined flags are not separated. Bash: NUM_FLAG_CHARS.</summary>
        public int NumFlagChars { get; set; } = 1;

        /// <summary>Tells if a parameter is a short flag (-a) or a long flag (--name). Bash: IsFlagParam.</summary>
        /// <param name="param">The command-line parameter.</param>
        public bool IsFlagParam(string? param)
        {
            return param != null
                && (Regex.IsMatch(param, "^-[A-Za-z0-9_]{1," + NumFlagChars + "}$") || Regex.IsMatch(param, "^--[A-Za-z0-9_]+$"));
        }

        /// <summary>Tells if a parameter is a short (-a=value) or long (--name=value) named parameter. Bash: IsNamedParam.</summary>
        /// <param name="param">The command-line parameter.</param>
        public bool IsNamedParam(string? param)
        {
            return param != null
                && (Regex.IsMatch(param, "^-[A-Za-z0-9_]{1," + NumFlagChars + "}=", RegexOptions.Singleline)
                    || Regex.IsMatch(param, "^--[A-Za-z0-9_]+=", RegexOptions.Singleline));
        }

        /// <summary>Tells if a parameter is stand-alone (it does not start with -). Bash: IsStandAloneParam.</summary>
        /// <param name="param">The command-line parameter.</param>
        public static bool IsStandAloneParam(string? param)
        {
            return param == null || !param.StartsWith("-", StringComparison.Ordinal);
        }

        /// <summary>Tells if a parameter is "--", which means "read parameters from standard input". Bash: IsPipedDataParam.</summary>
        /// <param name="param">The command-line parameter.</param>
        public static bool IsPipedDataParam(string? param)
        {
            return param == "--";
        }

        /// <summary>
        /// Gives the name of a flag or named parameter: -h → h, -i=3 → i, --help → help, --ab=z → ab. Bash: GetParamName.
        /// </summary>
        /// <param name="param">The command-line parameter.</param>
        /// <returns>The name, or null if the parameter is empty or stand-alone (Bash: status 1).</returns>
        public string? GetParamName(string? param)
        {
            if (!IsFlagParam(param) && !IsNamedParam(param))
                return null;
            // Fixed bug: Bash removed everything up to the last "-" in the parameter, so -d=/a-b gave "b".
            string name = param!.TrimStart('-');
            int equals = name.IndexOf('=');
            return equals < 0 ? name : name.Substring(0, equals);
        }

        /// <summary>Gives the value of a named parameter: -i=3 → 3, --ab=z → z. Bash: GetParamValue.</summary>
        /// <param name="param">The command-line parameter.</param>
        /// <returns>The value, or null if the parameter is not a named parameter (Bash: status 1).</returns>
        public string? GetParamValue(string? param)
        {
            if (!IsNamedParam(param))
                return null;
            // Fixed bug: Bash took the text after the last "=", so -a=x=y gave "y".
            return param!.Substring(param.IndexOf('=') + 1);
        }

        /// <summary>
        /// Splits text into words as xargs does: white space separates the words, and '...', "..." and \ quote characters.
        /// Nothing in the text is expanded. Bash: _Cli_ReadStdinWords.
        /// </summary>
        /// <param name="input">The text, normally standard input.</param>
        /// <returns>The words.</returns>
        /// <exception cref="FormatException">A quote is not closed on the same line (xargs: unmatched quote).</exception>
        public static IReadOnlyList<string> ReadStdinWords(TextReader input)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));

            string text = input.ReadToEnd();
            var words = new List<string>();
            var word = new StringBuilder();
            bool inWord = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ' || c == '\t' || c == '\n')
                {
                    if (inWord)
                        words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
                else if (c == '\'' || c == '"')
                {
                    int end = i + 1;
                    while (end < text.Length && text[end] != c && text[end] != '\n')
                        end++;
                    if (end >= text.Length || text[end] != c)
                        throw new FormatException("unmatched " + (c == '\'' ? "single" : "double") + " quote");
                    word.Append(text, i + 1, end - i - 1);
                    inWord = true;
                    i = end;
                }
                else if (c == '\\' && i + 1 < text.Length)
                {
                    word.Append(text[++i]);
                    inWord = true;
                }
                else
                {
                    word.Append(c);
                    inWord = true;
                }
            }
            if (inWord)
                words.Add(word.ToString());
            return words;
        }

        /// <summary>
        /// Combines the simple flags into one flag: -a -b -c → -abc. The combined flag takes the place of the first simple flag.
        /// All other parameters keep their places: -a=1 -b -c --long xyz → -a=1 -bc --long xyz. Bash: CombineParams.
        /// </summary>
        /// <param name="args">The parameters. If the last one is "--", the words from <paramref name="stdin"/> are added in its place.</param>
        /// <param name="stdin">The standard input, for "--".</param>
        /// <returns>The parameters, separated by spaces, or null if there are no parameters (Bash: status 99).</returns>
        public static string? CombineParams(IReadOnlyList<string> args, TextReader? stdin = null)
        {
            if (args == null)
                throw new ArgumentNullException(nameof(args));
            if (args.Count == 0)
                return null;

            var output = new List<string>();
            var flags = new StringBuilder();
            int slot = -1;
            foreach (string p in ExpandStdin(args, stdin))
            {
                if (Regex.IsMatch(p, "^-[a-zA-Z0-9]+$"))
                {
                    if (slot < 0)
                    {
                        slot = output.Count;
                        output.Add(string.Empty);
                    }
                    flags.Append(p, 1, p.Length - 1);
                }
                else
                {
                    output.Add(p);
                }
            }
            if (slot >= 0)
                output[slot] = "-" + flags;
            return string.Join(" ", output);
        }

        /// <summary>
        /// Separates combined flags into simple flags: -abc → -a -b -c. Parameters that start with "--" and named parameters
        /// do not change. In a combined flag, spaces and "-" are ignored. Bash: SeparateParameters.
        /// </summary>
        /// <param name="output">The list that gets the parameters.</param>
        /// <param name="args">The parameters.</param>
        /// <returns>True if a flag was separated. False if not, or if <see cref="NumFlagChars"/> is not 1 (nothing is separated then).</returns>
        public bool SeparateParameters(IList<string> output, IEnumerable<string> args)
        {
            if (output == null)
                throw new ArgumentNullException(nameof(output));
            if (args == null)
                throw new ArgumentNullException(nameof(args));

            if (NumFlagChars != 1)
            {
                foreach (string param in args)
                    output.Add(param);
                return false;
            }

            bool separated = false;
            foreach (string param in args)
            {
                if (param.StartsWith("--", StringComparison.Ordinal) || (param.StartsWith("-", StringComparison.Ordinal) && param.IndexOf('=') > 0)
                    || param.Length < 2 || param[0] != '-')
                {
                    output.Add(param);
                    continue;
                }
                foreach (char c in param.Substring(1))
                {
                    if (c == ' ' || c == '-')
                        continue;
                    output.Add("-" + c);
                    separated = true;
                }
            }
            return separated;
        }

        /// <summary>
        /// Reads the parameters into flags, named parameters and stand-alone parameters. Combined flags are separated
        /// (-abc → a, b, c). Bash: ParseParameters.
        /// </summary>
        /// <param name="flags">Gets the flag names: -a → a, --name → name.</param>
        /// <param name="named">Gets the named parameters: -a=value → [a]=value.</param>
        /// <param name="anonymous">Gets the stand-alone parameters.</param>
        /// <param name="args">The parameters. If the last one is "--", the words from <paramref name="stdin"/> are added in its place.</param>
        /// <param name="stdin">The standard input, for "--".</param>
        /// <returns>True if all the parameters are valid. False after an error message for the first invalid parameter.</returns>
        public bool ParseParameters(IList<string> flags, IDictionary<string, string> named, IList<string> anonymous,
            IReadOnlyList<string> args, TextReader? stdin = null)
        {
            if (flags == null)
                throw new ArgumentNullException(nameof(flags));
            if (named == null)
                throw new ArgumentNullException(nameof(named));
            if (anonymous == null)
                throw new ArgumentNullException(nameof(anonymous));
            if (args == null)
                throw new ArgumentNullException(nameof(args));

            // stdin is read before the separation, so its words get the same treatment as the command line (-abc → -a -b -c).
            var tokens = new List<string>();
            SeparateParameters(tokens, ExpandStdin(args, stdin));

            foreach (string token in tokens)
            {
                if (IsPipedDataParam(token))
                {
                    _log.LogError("-- can only appear as the last element in the parameter list.");
                    return false;
                }
                if (IsFlagParam(token))
                {
                    flags.Add(GetParamName(token)!);
                }
                else if (IsNamedParam(token))
                {
                    named[GetParamName(token)!] = GetParamValue(token)!;
                }
                else if (IsStandAloneParam(token))
                {
                    anonymous.Add(token);
                }
                else
                {
                    _log.LogError("Invalid parameter syntax: " + token);
                    return false;
                }
            }
            return true;
        }

        private static IReadOnlyList<string> ExpandStdin(IReadOnlyList<string> args, TextReader? stdin)
        {
            if (args.Count == 0 || !IsPipedDataParam(args[args.Count - 1]))
                return args;
            var all = new List<string>(args.Count);
            for (int i = 0; i < args.Count - 1; i++)
                all.Add(args[i]);
            all.AddRange(ReadStdinWords(stdin ?? Console.In));
            return all;
        }
    }
}
