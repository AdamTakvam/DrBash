using Xunit;

using DrDotNet.Lib.Log;

namespace DrDotNet.Lib.Tests.Log
{
    // Expected values come from the Bash functions in lib/logging.sh, unless a test says that it checks a fixed bug.
    public class ColorsTests
    {
        private const string E = "\u001b";

        [Fact]
        public void Codes_HasEveryBashColorInOrder()
        {
            Assert.Equal(46, Colors.Names.Count);
            Assert.Equal("BLACK", Colors.Names[0]);
            Assert.Equal("NONE", Colors.Names[45]);
            Assert.Equal(Colors.Names.Count, Colors.Codes.Count);
        }

        [Theory]
        [InlineData("BLACK", "0;30")]
        [InlineData("RED", "0;31")]
        [InlineData("LGREEN", "1;32")]
        [InlineData("DYELLOW", "2;33")]
        [InlineData("IBLUE", "3;34")]
        [InlineData("UPURPLE", "4;35")]
        [InlineData("BCYAN", "5;36")]
        [InlineData("LGRAY", "0;37")]
        [InlineData("WHITE", "1;37")]
        [InlineData("BGRAY", "5;37")]
        [InlineData("NC", "0")]
        [InlineData("DEFAULT", "0")]
        [InlineData("NONE", "0")]
        public void Codes_MatchBash(string name, string code)
        {
            Assert.Equal(E + "[" + code + "m", Colors.Codes[name]);
        }

        [Theory]
        [InlineData("RED", "RED")]
        [InlineData("red", "RED")]
        [InlineData("light green", "LGREEN")]
        [InlineData("lightgrey", "LGRAY")]
        [InlineData("Light Cian", "LCYAN")]
        public void ValidateColorName_CorrectsTheName(string name, string expected)
        {
            Assert.True(Colors.ValidateColorName(name, out string validName));
            Assert.Equal(expected, validName);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("bogus")]
        [InlineData("grey")] // GRAY is not a color. LGRAY, DGRAY and the others are.
        public void ValidateColorName_GivesNcForAnInvalidName(string? name)
        {
            Assert.False(Colors.ValidateColorName(name, out string validName));
            Assert.Equal("NC", validName);
        }

        [Fact]
        public void GetColorCode_GivesTheCodeOrNc()
        {
            Assert.Equal(E + "[0;34m", Colors.GetColorCode("blue"));
            Assert.Equal(E + "[0m", Colors.GetColorCode("bogus"));
        }

        [Fact]
        public void ColorText_PutsTextInTheColor()
        {
            Assert.Equal(E + "[0;31mhi" + E + "[0m", Colors.ColorText("RED", "hi"));
            Assert.Equal(E + "[1;32mhi" + E + "[0m", Colors.ColorText("light green", "hi"));
        }

        [Fact]
        public void ColorText_WithoutText_GivesOnlyTheColor()
        {
            Assert.Equal(E + "[0;31m", Colors.ColorText("RED"));
        }

        [Fact]
        public void ColorText_InvalidColor_GivesTheTextWithoutAColor()
        {
            // Bash gives NC + text + NONE, which looks the same.
            Assert.Equal("hi", Colors.ColorText("BOGUS", "hi"));
        }

        [Fact]
        public void ColorTextCSB_PutsTextInTheFont()
        {
            Assert.Equal(E + "[1;31;40mhi" + E + "[0m", Colors.ColorTextCSB(31, 1, 40, "hi"));
            Assert.Equal(string.Empty, Colors.ColorTextCSB(31, 1, 40, ""));
        }

        [Theory]
        [InlineData(31, 1, 40, "1;31;40")]
        [InlineData(37, 7, 47, "7;37;47")]
        [InlineData(31, 0, 0, "0;31")] // A background of 0 means none (it was 40, a black background: findvideo p).
        [InlineData(33, 4, 0, "4;33")]
        [InlineData(5, 0, 41, "0;35;41")]
        [InlineData(31, -1, 41, "7;31;41")]
        [InlineData(31, 9, 1, "1;31;41")] // Fixed bug: Bash corrected only the first value out of range (1;31;1).
        [InlineData(31, 9, 0, "1;31")]
        public void CreateFontCode_CorrectsValuesOutOfRange(int color, int style, int background, string expected)
        {
            Assert.Equal(E + "[" + expected + "m", Colors.CreateFontCode(color, style, background));
        }

        [Fact]
        public void CreateFontCode_WithNoValues_ResetsTheFont()
        {
            Assert.Equal(E + "[0m", Colors.CreateFontCode());
        }

        [Fact]
        public void ShowEscapes_ShowsTheEscapeCharacter()
        {
            Assert.Equal("\\e[1;31;40m", Colors.ShowEscapes(Colors.CreateFontCode(31, 1, 40)));
        }
    }
}
