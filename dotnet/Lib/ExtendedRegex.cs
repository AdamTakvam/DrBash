using System;
using System.Text;
using System.Text.RegularExpressions;

namespace DrDotNet.Lib
{
    /// <summary>
    /// POSIX extended regular expressions (the patterns of grep -E, sed -E and find -regextype egrep) in .NET.
    /// </summary>
    /// <remarks>
    /// <para>The syntax of the two is almost the same. The translation changes the parts that are different:
    /// character classes ([[:alnum:]] and the others), a backslash in a bracket expression (POSIX: a backslash;
    /// .NET: an escape), a ] at the start of a bracket expression, and the GNU word boundaries \&lt; and \&gt;.</para>
    /// <para>One difference stays: POSIX takes the longest match at the leftmost position, and .NET takes the first
    /// alternative that matches. This changes only which text a match covers, not whether a pattern matches.</para>
    /// </remarks>
    public static class ExtendedRegex
    {
        /// <summary>Translates a POSIX extended regular expression to the .NET syntax.</summary>
        /// <param name="pattern">The POSIX pattern.</param>
        /// <returns>The .NET pattern.</returns>
        public static string ToDotNet(string pattern)
        {
            if (pattern == null)
                throw new ArgumentNullException(nameof(pattern));

            var result = new StringBuilder();
            int i = 0;
            while (i < pattern.Length)
            {
                char c = pattern[i];
                if (c == '\\' && i + 1 < pattern.Length)
                {
                    char next = pattern[i + 1];
                    if (next == '<' || next == '>')
                        result.Append("\\b");
                    else
                        result.Append(c).Append(next);
                    i += 2;
                }
                else if (c == '[')
                    i = TranslateBracket(pattern, i, result);
                else
                {
                    result.Append(c);
                    i++;
                }
            }
            return result.ToString();
        }

        /// <summary>Creates a .NET regular expression from a POSIX extended regular expression.</summary>
        /// <param name="pattern">The POSIX pattern.</param>
        /// <param name="ignoreCase">True to ignore case (grep -i).</param>
        /// <exception cref="ArgumentException">The pattern is not valid.</exception>
        public static Regex Create(string pattern, bool ignoreCase = false)
        {
            var options = RegexOptions.CultureInvariant;
            if (ignoreCase)
                options |= RegexOptions.IgnoreCase;
            return new Regex(ToDotNet(pattern), options);
        }

        /// <summary>Tells if text matches a POSIX extended regular expression.</summary>
        /// <param name="input">The text.</param>
        /// <param name="pattern">The POSIX pattern.</param>
        /// <param name="ignoreCase">True to ignore case (grep -i).</param>
        /// <exception cref="ArgumentException">The pattern is not valid.</exception>
        public static bool IsMatch(string input, string pattern, bool ignoreCase = false)
        {
            return Create(pattern, ignoreCase).IsMatch(input);
        }

        // Translates the bracket expression that starts at pattern[start] ('['). Returns the index after it.
        private static int TranslateBracket(string pattern, int start, StringBuilder result)
        {
            int i = start + 1;
            var bracket = new StringBuilder("[");
            if (i < pattern.Length && pattern[i] == '^')
            {
                bracket.Append('^');
                i++;
            }
            if (i < pattern.Length && pattern[i] == ']')
            {
                bracket.Append("\\]");
                i++;
            }

            while (i < pattern.Length)
            {
                char c = pattern[i];
                if (c == ']')
                {
                    result.Append(bracket).Append(']');
                    return i + 1;
                }
                if (c == '[' && i + 1 < pattern.Length && (pattern[i + 1] == ':' || pattern[i + 1] == '=' || pattern[i + 1] == '.'))
                {
                    char kind = pattern[i + 1];
                    int end = pattern.IndexOf(kind + "]", i + 2, StringComparison.Ordinal);
                    if (end >= 0)
                    {
                        string name = pattern.Substring(i + 2, end - i - 2);
                        bracket.Append(kind == ':' ? ClassToDotNet(name) : Regex.Escape(name));
                        i = end + 2;
                        continue;
                    }
                }
                if (c == '\\' || c == '[')
                    bracket.Append('\\');
                bracket.Append(c);
                i++;
            }

            // No closing ]: POSIX would reject the pattern. Keep the [ as a literal, as .NET would also fail.
            result.Append("\\[");
            return start + 1;
        }

        private static string ClassToDotNet(string name)
        {
            switch (name)
            {
                case "alnum": return @"\p{L}\p{Nd}";
                case "alpha": return @"\p{L}";
                case "digit": return "0-9";
                case "lower": return @"\p{Ll}";
                case "upper": return @"\p{Lu}";
                case "space": return @"\s";
                case "blank": return @" \t";
                case "punct": return @"\p{P}\p{S}";
                case "xdigit": return "0-9A-Fa-f";
                case "cntrl": return @"\p{Cc}";
                case "graph": return @"\p{L}\p{M}\p{N}\p{P}\p{S}";
                case "print": return @"\p{L}\p{M}\p{N}\p{P}\p{S} ";
                case "word": return @"\w";
                default: throw new ArgumentException("Unknown character class: [:" + name + ":]");
            }
        }
    }
}
