using System;
using System.Collections.Generic;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // Ports lib/test.cli.sh. The other expected values come from Bash 5.2 and xargs.
    public class CliTests
    {
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Cli _cli;
        private readonly List<string> _flags = new List<string>();
        private readonly Dictionary<string, string> _named = new Dictionary<string, string>();
        private readonly List<string> _anonymous = new List<string>();

        public CliTests()
        {
            _cli = new Cli(new Logger(new StringWriter(), _err));
        }

        private bool Parse(params string[] args)
        {
            return _cli.ParseParameters(_flags, _named, _anonymous, args);
        }

        [Theory]
        [InlineData("-r=1", "r")]
        [InlineData("-r=", "r")]
        [InlineData("-r", "r")]
        [InlineData("--help", "help")]
        [InlineData("--ab=z", "ab")]
        [InlineData("anonParam", null)]
        [InlineData("a=b", null)]
        [InlineData("-rf", null)]
        [InlineData("", null)]
        public void GetParamName_MatchesBash(string param, string? expected)
        {
            Assert.Equal(expected, _cli.GetParamName(param));
        }

        [Fact]
        public void GetParamName_TwoFlagChars()
        {
            _cli.NumFlagChars = 2;
            Assert.Equal("rf", _cli.GetParamName("-rf"));
            Assert.Null(_cli.GetParamName("-rfx"));
        }

        [Fact]
        public void GetParamName_ValueWithADash()
        {
            // Fixed bug: Bash gave "b".
            Assert.Equal("d", _cli.GetParamName("-d=/a-b"));
        }

        [Theory]
        [InlineData("-v", null)]
        [InlineData("-v=", "")]
        [InlineData("-v=7", "7")]
        [InlineData("-n=apple", "apple")]
        [InlineData("-n=Alissa White-Gluz", "Alissa White-Gluz")]
        [InlineData("--ab=z", "z")]
        [InlineData("a=b", null)]
        public void GetParamValue_MatchesBash(string param, string? expected)
        {
            Assert.Equal(expected, _cli.GetParamValue(param));
        }

        [Fact]
        public void GetParamValue_ValueWithAnEqualsSign()
        {
            // Fixed bug: Bash gave "y".
            Assert.Equal("x=y", _cli.GetParamValue("-a=x=y"));
        }

        [Theory]
        [InlineData("-a", true)]
        [InlineData("--name_1", true)]
        [InlineData("-ab", false)]
        [InlineData("--cool-name", false)]
        [InlineData("-a=1", false)]
        [InlineData("a", false)]
        public void IsFlagParam_FollowsBash(string param, bool expected)
        {
            Assert.Equal(expected, _cli.IsFlagParam(param));
        }

        [Theory]
        [InlineData("-a=1", true)]
        [InlineData("--name=", true)]
        [InlineData("-ab=1", false)]
        [InlineData("-a", false)]
        public void IsNamedParam_FollowsBash(string param, bool expected)
        {
            Assert.Equal(expected, _cli.IsNamedParam(param));
        }

        [Fact]
        public void SeparateParameters_FromTheBashTest()
        {
            var output = new List<string>();
            Assert.True(_cli.SeparateParameters(output, new[] { "a b c", "-abc", "--help" }));
            Assert.Equal(new[] { "a b c", "-a", "-b", "-c", "--help" }, output);
        }

        [Fact]
        public void SeparateParameters_EdgeCases()
        {
            var output = new List<string>();
            _cli.SeparateParameters(output, new[] { "-a-b", "-c d", "-", "-=x", "-e=1", "--f", "x" });
            Assert.Equal(new[] { "-a", "-b", "-c", "-d", "-", "-=x", "-e=1", "--f", "x" }, output);
        }

        [Fact]
        public void SeparateParameters_TwoFlagChars_DoesNothing()
        {
            _cli.NumFlagChars = 2;
            var output = new List<string>();
            Assert.False(_cli.SeparateParameters(output, new[] { "-ab" }));
            Assert.Equal(new[] { "-ab" }, output);
        }

        [Fact]
        public void ParseParameters_FromTheBashTest()
        {
            Assert.True(Parse("-a"));
            Assert.Equal(new[] { "a" }, _flags);

            _flags.Clear();
            Parse("-a", "-b", "-c");
            Assert.Equal(3, _flags.Count);

            _flags.Clear();
            Parse("-abc");
            Assert.Equal(new[] { "a", "b", "c" }, _flags);

            Parse("-a=1", "-b=1 2", "--name=3 4");
            Assert.Equal("1", _named["a"]);
            Assert.Equal("1 2", _named["b"]);
            Assert.Equal("3 4", _named["name"]);

            _flags.Clear();
            Parse("--name", "a", "a b");
            Assert.Equal(new[] { "name" }, _flags);
            Assert.Equal(new[] { "a", "a b" }, _anonymous);
        }

        [Fact]
        public void ParseParameters_Mixed()
        {
            Assert.True(Parse("-ab", "-c=1", "--long", "--k=v", "w", "x y"));
            Assert.Equal(new[] { "a", "b", "long" }, _flags);
            Assert.Equal(new Dictionary<string, string> { ["c"] = "1", ["k"] = "v" }, _named);
            Assert.Equal(new[] { "w", "x y" }, _anonymous);
        }

        [Fact]
        public void ParseParameters_Stdin()
        {
            Assert.True(_cli.ParseParameters(_flags, _named, _anonymous, new[] { "--" }, new StringReader("-abc '1 2'\n")));
            Assert.Equal(3, _flags.Count);
            Assert.Equal(new[] { "1 2" }, _anonymous);
        }

        [Fact]
        public void ParseParameters_DashDashInTheMiddle_Fails()
        {
            Assert.False(Parse("a", "--", "b"));
            Assert.Contains("-- can only appear as the last element in the parameter list.", _err.ToString());
        }

        [Fact]
        public void ParseParameters_InvalidSyntax_Fails()
        {
            Assert.False(Parse("-"));
            Assert.Contains("Invalid parameter syntax: -", _err.ToString());
        }

        [Theory]
        [InlineData(new[] { "-a", "-b", "-c" }, "-abc")]
        [InlineData(new[] { "-ab", "-c" }, "-abc")]
        [InlineData(new[] { "-a", "-b", "-c", "zyx", "123" }, "-abc zyx 123")]
        [InlineData(new[] { "-a=1", "-b", "-c", "--long", "xyz" }, "-a=1 -bc --long xyz")]
        public void CombineParams_MatchesBash(string[] args, string expected)
        {
            Assert.Equal(expected, Cli.CombineParams(args));
        }

        [Fact]
        public void CombineParams_Stdin()
        {
            Assert.Equal("-abc xyz 123", Cli.CombineParams(new[] { "-a", "-b", "-c", "--" }, new StringReader("xyz 123\n")));
        }

        [Fact]
        public void CombineParams_Nothing_GivesNull()
        {
            Assert.Null(Cli.CombineParams(new string[0]));
        }

        [Fact]
        public void ReadStdinWords_MatchesXargs()
        {
            IReadOnlyList<string> words = Cli.ReadStdinWords(new StringReader("a 'b c' \"d e\" f\\ g  h\n"));
            Assert.Equal(new[] { "a", "b c", "d e", "f g", "h" }, words);
        }

        [Fact]
        public void ReadStdinWords_UnmatchedQuote_Throws()
        {
            Assert.Throws<FormatException>(() => Cli.ReadStdinWords(new StringReader("a 'b\nc'")));
        }
    }
}
