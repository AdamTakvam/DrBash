using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DrDotNet.Lib.Log
{
    /// <summary>
    /// Terminal colors and font styles. Port of the "Pretty Colors" part of lib/logging.sh.
    /// </summary>
    /// <remarks>
    /// The Bash functions give escape sequences as text (\033[0;31m), and printf %b changes them
    /// into control characters. These methods give the control characters, so the text is ready to write.
    /// </remarks>
    public static class Colors
    {
        private const string Esc = "\u001b";

        // The order of the Bash COLOR array.
        private static readonly string[,] Table =
        {
            { "BLACK", "0;30" },
            { "RED", "0;31" }, { "LRED", "1;31" }, { "DRED", "2;31" }, { "IRED", "3;31" }, { "URED", "4;31" }, { "BRED", "5;31" },
            { "GREEN", "0;32" }, { "LGREEN", "1;32" }, { "DGREEN", "2;32" }, { "IGREEN", "3;32" }, { "UGREEN", "4;32" }, { "BGREEN", "5;32" },
            { "YELLOW", "0;33" }, { "LYELLOW", "1;33" }, { "DYELLOW", "2;33" }, { "IYELLOW", "3;33" }, { "UYELLOW", "4;33" }, { "BYELLOW", "5;33" },
            { "BLUE", "0;34" }, { "LBLUE", "1;34" }, { "DBLUE", "2;34" }, { "IBLUE", "3;34" }, { "UBLUE", "4;34" }, { "BBLUE", "5;34" },
            { "PURPLE", "0;35" }, { "LPURPLE", "1;35" }, { "DPURPLE", "2;35" }, { "IPURPLE", "3;35" }, { "UPURPLE", "4;35" }, { "BPURPLE", "5;35" },
            { "CYAN", "0;36" }, { "LCYAN", "1;36" }, { "DCYAN", "2;36" }, { "ICYAN", "3;36" }, { "UCYAN", "4;36" }, { "BCYAN", "5;36" },
            { "LGRAY", "0;37" }, { "WHITE", "1;37" }, { "DGRAY", "2;37" }, { "IGRAY", "3;37" }, { "UGRAY", "4;37" }, { "BGRAY", "5;37" },
            { "NC", "0" }, { "DEFAULT", "0" }, { "NONE", "0" },
        };

        private static readonly Regex LightPrefix = new Regex(@"LIGHT\s*", RegexOptions.CultureInvariant);
        private static readonly Regex Grey = new Regex("GREY", RegexOptions.CultureInvariant);
        private static readonly Regex Cian = new Regex("CIAN", RegexOptions.CultureInvariant);

        static Colors()
        {
            var names = new List<string>();
            var codes = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < Table.GetLength(0); i++)
            {
                names.Add(Table[i, 0]);
                codes.Add(Table[i, 0], Esc + "[" + Table[i, 1] + "m");
            }
            Names = names;
            Codes = codes;
        }

        /// <summary>The color names, in the order of the Bash COLOR array.</summary>
        public static IReadOnlyList<string> Names { get; }

        /// <summary>The escape sequence of each color name. Bash: COLOR.</summary>
        public static IReadOnlyDictionary<string, string> Codes { get; }

        /// <summary>
        /// Corrects a color name and makes sure that it is in <see cref="Codes"/>. Bash: ValidateColorName.
        /// The name can be in lower case, and "light", "grey" and "cian" are corrected (LIGHT GREEN is LGREEN).
        /// </summary>
        /// <param name="name">The color name.</param>
        /// <param name="validName">The corrected name, or NC if the name is not valid.</param>
        /// <returns>True if the name is valid.</returns>
        public static bool ValidateColorName(string? name, out string validName)
        {
            validName = "NC";
            if (string.IsNullOrEmpty(name))
                return false;

            string corrected = name.ToUpperInvariant();
            corrected = LightPrefix.Replace(corrected, "L", 1);
            corrected = Grey.Replace(corrected, "GRAY", 1);
            corrected = Cian.Replace(corrected, "CYAN", 1);
            if (!Codes.ContainsKey(corrected))
                return false;

            validName = corrected;
            return true;
        }

        /// <summary>The escape sequence of a color name, or the NC sequence if the name is not valid. Bash: GetColorCode.</summary>
        /// <param name="name">The color name.</param>
        public static string GetColorCode(string? name)
        {
            ValidateColorName(name, out string validName);
            return Codes[validName];
        }

        /// <summary>
        /// Puts text in a color. Bash: ColorText.
        /// If the text is empty, the result is only the escape sequence of the color, which starts the color.
        /// </summary>
        /// <param name="color">The color name (see <see cref="ValidateColorName"/>).</param>
        /// <param name="message">The text.</param>
        /// <returns>The text in the color, then the NONE sequence. If the color is not valid, the text without a color.</returns>
        public static string ColorText(string color, string message = "")
        {
            if (!ValidateColorName(color, out string validName))
                return message;
            if (message.Length == 0)
                return Codes[validName];
            return Codes[validName] + message + Codes["NONE"];
        }

        /// <summary>Puts text in a color, a style and a background. Bash: ColorTextCSB.</summary>
        /// <param name="color">The color: 30-37.</param>
        /// <param name="style">The style: 0-7.</param>
        /// <param name="background">The background color: 40-47.</param>
        /// <param name="message">The text.</param>
        /// <returns>The text with the font code and the NONE sequence, or an empty string if the text is empty.</returns>
        public static string ColorTextCSB(int color, int style, int background, string message)
        {
            if (string.IsNullOrEmpty(message))
                return string.Empty;
            return CreateFontCode(color, style, background) + message + Codes["NONE"];
        }

        /// <summary>
        /// Makes the escape sequence for a color, a style and a background. Bash: CreateFontCode.
        /// A value out of its range is changed to a value in the range. If all three values are 0, the result resets the font.
        /// </summary>
        /// <param name="color">The color: 30-37.</param>
        /// <param name="style">The style: 0-7.</param>
        /// <param name="background">The background color: 40-47, or 0 for none (the terminal's background stays).</param>
        public static string CreateFontCode(int color = 0, int style = 0, int background = 0)
        {
            if (color == 0 && style == 0 && background == 0)
                return Esc + "[0m";

            if (color < 30 || color > 37)
                color = Modulo8(color) + 30;
            if (style < 0 || style > 7)
                style = Modulo8(style);
            if (background == 0)
                return string.Format(CultureInfo.InvariantCulture, "{0}[{1};{2}m", Esc, style, color);
            if (background < 40 || background > 47)
                background = Modulo8(background) + 40;

            return string.Format(CultureInfo.InvariantCulture, "{0}[{1};{2};{3}m", Esc, style, color, background);
        }

        /// <summary>Shows the escape character as \e, so that an escape sequence can be read.</summary>
        internal static string ShowEscapes(string text)
        {
            return text.Replace(Esc, "\\e", StringComparison.Ordinal);
        }

        private static int Modulo8(int value)
        {
            return ((value % 8) + 8) % 8;
        }
    }
}
