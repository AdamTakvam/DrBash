using System;
using DrDotNet.Lib;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // The expected results come from GNU grep 3.11 (grep -E) in a UTF-8 locale.
    public class ExtendedRegexTests
    {
        private const string MapPattern =
            @"^(/[[:alnum:]_.-]+)+=([[:alpha:]]|\\\\[[:alnum:].-]+(\\[[:alnum:]_.-]+)*|https?://[[:alnum:].-]+(/[[:alnum:]_.-]+)*)$";

        [Theory]
        [InlineData("^[[:alpha:]]+$", "é", true)]
        [InlineData(@"\<foo\>", "a foo b", true)]
        [InlineData(@"\<foo\>", "afoob", false)]
        [InlineData("^[]a]$", "]", true)]
        [InlineData(@"^[\]$", @"\", true)]
        [InlineData("^[^]x]$", "y", true)]
        [InlineData("^[^]x]$", "]", false)]
        [InlineData("^[[:digit:]-]+$", "1-2", true)]
        [InlineData("^[[:space:]]*$", " \t ", true)]
        [InlineData("a{2}", "aa", true)]
        [InlineData("^[.]$", "x", false)]
        [InlineData("^[[:upper:]][[:lower:]]+$", "Abc", true)]
        [InlineData("^[[:xdigit:]]+$", "0aF", true)]
        [InlineData("^[[:punct:]]+$", "!.,", true)]
        [InlineData(MapPattern, "/a7/b6/jhgjh=https://myserver.edu/videos", true)]
        [InlineData(MapPattern, @"C:\temp=//server/share", false)]
        [InlineData(MapPattern, @"/share/videos=\\server\Videos", true)]
        public void IsMatch_MatchesGnuGrep(string pattern, string input, bool expected)
        {
            Assert.Equal(expected, ExtendedRegex.IsMatch(input, pattern));
        }

        [Fact]
        public void IsMatch_IgnoreCase()
        {
            Assert.True(ExtendedRegex.IsMatch("ABC", "^[[:lower:]]+$", ignoreCase: true));
            Assert.False(ExtendedRegex.IsMatch("ABC", "^[[:lower:]]+$"));
        }

        [Theory]
        [InlineData("[[:alnum:]_]", @"[\p{L}\p{Nd}_]")]
        [InlineData(@"[\]", @"[\\]")]
        [InlineData("[]a]", @"[\]a]")]
        [InlineData("[a[b]", @"[a\[b]")]
        [InlineData("[[.-.]]", "[-]")]
        [InlineData(@"\<a\>", @"\ba\b")]
        [InlineData(@"a\.b", @"a\.b")]
        [InlineData("(a|b)+$", "(a|b)+$")]
        public void ToDotNet_Translates(string pattern, string expected)
        {
            Assert.Equal(expected, ExtendedRegex.ToDotNet(pattern));
        }

        [Fact]
        public void ToDotNet_UnknownClass_Throws()
        {
            Assert.Throws<ArgumentException>(() => ExtendedRegex.ToDotNet("[[:bogus:]]"));
        }

        [Fact]
        public void Create_InvalidPattern_Throws()
        {
            Assert.ThrowsAny<ArgumentException>(() => ExtendedRegex.Create("(a"));
        }
    }
}
