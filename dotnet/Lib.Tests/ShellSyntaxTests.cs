using System.Collections.Generic;
using System.Linq;
using DrDotNet.Lib;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // The expected values come from Bash 5.2: source (assignments) and eval (associative arrays) of the same text.
    public class ShellSyntaxTests
    {
        private static string? Lookup(string name)
        {
            return name == "HOME" ? "/home/u" : null;
        }

        private static Dictionary<string, string> Assign(string text, List<string>? errors = null)
        {
            var result = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> assignment in ShellSyntax.ParseAssignments(text, Lookup, errors ?? new List<string>()))
                result[assignment.Key] = assignment.Value;
            return result;
        }

        [Fact]
        public void ParseAssignments_MatchesBash()
        {
            const string text =
                "# comment\n" +
                "DRB_A=plain\n" +
                "DRB_B='single $HOME'\n" +
                "DRB_C=\"dq $DRB_A ${DRB_A}x \\$ \\\" \\\\ \\n \\q\"\n" +
                "DRB_D=$'tab\\there\\x41\\101\\u00e9'\n" +
                "DRB_E=~/Videos\n" +
                "export DRB_F=1\n" +
                "DRB_G=\n" +
                "DRB_H=a\\ b\n" +
                "DRB_I=x DRB_J=y\n" +
                "DRB_K=\"multi\nline\"\n" +
                "DRB_L=a#b\n" +
                "DRB_M=a #comment\n" +
                "DRB_N=\"~/x\"\n" +
                "DRB_O=foo$\n" +
                "DRB_P=one;DRB_Q=two\n" +
                "DRB_R=con\\\ntinued\n" +
                "  DRB_S=indented\n";
            var errors = new List<string>();

            Dictionary<string, string> values = Assign(text, errors);

            Assert.Empty(errors);
            Assert.Equal("plain", values["DRB_A"]);
            Assert.Equal("single $HOME", values["DRB_B"]);
            Assert.Equal("dq plain plainx $ \" \\ \\n \\q", values["DRB_C"]);
            Assert.Equal("tab\there" + "AA" + "é", values["DRB_D"]);
            Assert.Equal("/home/u/Videos", values["DRB_E"]);
            Assert.Equal("1", values["DRB_F"]);
            Assert.Equal("", values["DRB_G"]);
            Assert.Equal("a b", values["DRB_H"]);
            Assert.Equal("x", values["DRB_I"]);
            Assert.Equal("y", values["DRB_J"]);
            Assert.Equal("multi\nline", values["DRB_K"]);
            Assert.Equal("a#b", values["DRB_L"]);
            Assert.Equal("a", values["DRB_M"]);
            Assert.Equal("~/x", values["DRB_N"]);
            Assert.Equal("foo$", values["DRB_O"]);
            Assert.Equal("one", values["DRB_P"]);
            Assert.Equal("two", values["DRB_Q"]);
            Assert.Equal("continued", values["DRB_R"]);
            Assert.Equal("indented", values["DRB_S"]);
        }

        [Fact]
        public void ParseAssignments_KeepsTheOrderAndRepeats()
        {
            IReadOnlyList<KeyValuePair<string, string>> assignments =
                ShellSyntax.ParseAssignments("A=1\nB=2\nA=3\n", Lookup, new List<string>());
            Assert.Equal(new[] { "A=1", "B=2", "A=3" }, assignments.Select(a => a.Key + "=" + a.Value));
        }

        [Fact]
        public void ParseAssignments_ExpandsAnEarlierAssignment()
        {
            Assert.Equal("/home/u/v/x", Assign("R=$HOME/v\nS=$R/x")["S"]);
        }

        [Fact]
        public void ParseAssignments_UnsetVariable_IsEmpty()
        {
            Assert.Equal("ab", Assign("X=a${NOPE}b")["X"]);
            // As in Bash, the name is NOPE2b.
            Assert.Equal("a", Assign("X=a$NOPE2b")["X"]);
        }

        [Fact]
        public void ParseAssignments_ExportWithoutValue_IsIgnored()
        {
            var errors = new List<string>();
            Dictionary<string, string> values = Assign("export DRB_X\nDRB_Y=1", errors);
            Assert.Empty(errors);
            Assert.Equal(new[] { "DRB_Y" }, values.Keys);
        }

        [Theory]
        [InlineData("echo hi", "only variable assignments")]
        [InlineData("X=$(date)", "command substitution")]
        [InlineData("X=`date`", "command substitution")]
        [InlineData("X=\"$(date)\"", "command substitution")]
        [InlineData("X=${Y:-z}", "only ${NAME}")]
        [InlineData("X=$1", "special parameter")]
        [InlineData("X=a|b", "character |")]
        [InlineData("X=1 cmd", "only variable assignments")]
        public void ParseAssignments_ReportsWhatIsNotSupported(string line, string message)
        {
            var errors = new List<string>();
            Dictionary<string, string> values = Assign("A=1\n" + line + "\nB=2", errors);

            string error = Assert.Single(errors);
            Assert.StartsWith("line 2: ", error);
            Assert.Contains(message, error);
            Assert.Equal("1", values["A"]);
            Assert.Equal("2", values["B"]);
        }

        [Theory]
        [InlineData("X='open\nB=2", "closing '")]
        [InlineData("X=\"open\nB=2", "closing \"")]
        public void ParseAssignments_UnclosedQuote_ReadsToTheEnd(string text, string message)
        {
            // As in Bash: the quote continues to the end of the file, so B=2 is part of it.
            var errors = new List<string>();
            Dictionary<string, string> values = Assign("A=1\n" + text, errors);
            Assert.Contains(message, Assert.Single(errors));
            Assert.Equal(new[] { "A" }, values.Keys);
        }

        [Fact]
        public void ParseAssociativeArray_MatchesBash()
        {
            const string text =
                "(\n" +
                "  [\\bfoo$]='x y'\n" +
                "  [bar\\\\s+]=z\n" +
                "  [\"q\\\\d\"]=\"v$HOME\"\n" +
                "  ['s\\w']=$'t\\tu'\n" +
                "  [~/x]=~/y\n" +
                ")";
            var errors = new List<string>();

            IReadOnlyDictionary<string, string>? array = ShellSyntax.ParseAssociativeArray(text, Lookup, errors);

            Assert.Empty(errors);
            Assert.NotNull(array);
            Assert.Equal("x y", array!["bfoo$"]);
            Assert.Equal("z", array["bar\\s+"]);
            Assert.Equal("v/home/u", array["q\\d"]);
            Assert.Equal("t\tu", array["s\\w"]);
            Assert.Equal("/home/u/y", array["/home/u/x"]);
            Assert.Equal(5, array.Count);
        }

        [Fact]
        public void ParseAssociativeArray_RemovesCommentLinesAndKeepsTheOrder()
        {
            const string text =
                "# Set of replacement patterns.\n" +
                "(\n" +
                "  # a comment inside\n" +
                "  ['\\bb\\b']='2' ['\\ba\\b']='1'   # an inline comment\n" +
                "  ['\\bb\\b']='3'\n" +
                ")\n";

            IReadOnlyDictionary<string, string>? array = ShellSyntax.ParseAssociativeArray(text, Lookup, new List<string>());

            Assert.Equal(new[] { "\\bb\\b=3", "\\ba\\b=1" }, array!.Select(e => e.Key + "=" + e.Value));
        }

        [Fact]
        public void ParseAssociativeArray_NestedBracketsInAKey()
        {
            IReadOnlyDictionary<string, string>? array =
                ShellSyntax.ParseAssociativeArray("([[a-z]+]=letters [x]=)", Lookup, new List<string>());
            Assert.Equal("letters", array!["[a-z]+"]);
            Assert.Equal("", array["x"]);
        }

        [Fact]
        public void ParseAssociativeArray_Empty()
        {
            Assert.Empty(ShellSyntax.ParseAssociativeArray("# none\n()\n", Lookup, new List<string>())!);
        }

        [Theory]
        [InlineData("[a]=1", "starts with (")]
        [InlineData("([a]=1", ") at the end")]
        [InlineData("(a=1)", "needs a [key]")]
        [InlineData("([a] =1)", "= must follow")]
        [InlineData("([a=1)", "] after a key")]
        [InlineData("([a]=1) x", "text after the )")]
        [InlineData("([a]=$(cmd))", "command substitution")]
        public void ParseAssociativeArray_InvalidText_GivesNull(string text, string message)
        {
            var errors = new List<string>();
            Assert.Null(ShellSyntax.ParseAssociativeArray(text, Lookup, errors));
            Assert.Contains(message, Assert.Single(errors));
        }

        [Theory]
        [InlineData("plain", "plain")]
        [InlineData("/a/b-c.d:e@f%g+h,i=j", "/a/b-c.d:e@f%g+h,i=j")]
        [InlineData("", "''")]
        [InlineData("a b|c&d\\e", "'a b|c&d\\e'")]
        [InlineData("it's", "'it'\\''s'")]
        [InlineData("~/x", "'~/x'")]
        [InlineData("a\nb\t'\\", "$'a\\nb\\t\\'\\\\'")]
        public void Quote_GivesBashText(string value, string expected)
        {
            Assert.Equal(expected, ShellSyntax.Quote(value));
        }

        [Theory]
        [InlineData("plain")]
        [InlineData("")]
        [InlineData("a b|c&d\\e")]
        [InlineData("it's \"quoted\" $HOME `x`")]
        [InlineData("~/x")]
        [InlineData("a\nb\tc\u0001d'e\\f")]
        public void Quote_RoundTrip(string value)
        {
            Assert.Equal(value, Assign("X=" + ShellSyntax.Quote(value))["X"]);
        }

        [Theory]
        [InlineData("DRB_X", true)]
        [InlineData("_a1", true)]
        [InlineData("1a", false)]
        [InlineData("a-b", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsName_FollowsBash(string? name, bool expected)
        {
            Assert.Equal(expected, ShellSyntax.IsName(name));
        }

        // -------------------- SplitWords --------------------

        // Expected values: Bash eval "indices=($line)" with HOME=/home/u and set -f, as findvideo.sh reads its parameters.
        [Theory]
        [InlineData("1 2 3", new[] { "1", "2", "3" })]
        [InlineData("'a  b' c", new[] { "a  b", "c" })]
        [InlineData("\"q\\\"r\" a\\ b", new[] { "q\"r", "a b" })]
        [InlineData("\\\\\\\\myserver\\\\Videos\\\\", new[] { "\\\\myserver\\Videos\\" })]
        [InlineData("$HOME/x ~/y", new[] { "/home/u/x", "/home/u/y" })]
        [InlineData("'' x", new[] { "", "x" })]
        [InlineData("\"$HOME\"", new[] { "/home/u" })]
        [InlineData("  lead  trail  ", new[] { "lead", "trail" })]
        [InlineData("", new string[0])]
        [InlineData("*.mp4", new[] { "*.mp4" })]
        public void SplitWords_AsBashEval(string line, string[] expected)
        {
            var errors = new List<string>();
            Assert.Equal(expected, ShellSyntax.SplitWords(line, Lookup, errors));
            Assert.Empty(errors);
        }

        [Theory]
        [InlineData("it's")]
        [InlineData("a; b")]
        [InlineData("a | b")]
        [InlineData("$(ls)")]
        [InlineData("a)")]
        public void SplitWords_Unsupported_IsAnError(string line)
        {
            var errors = new List<string>();
            Assert.Null(ShellSyntax.SplitWords(line, Lookup, errors));
            Assert.Single(errors);
        }

        [Fact]
        public void SplitWords_QuoteReadsBack()
        {
            foreach (string value in new[] { "a b", "it's", "x\ty", "$HOME", "\"q\"", "" })
                Assert.Equal(new[] { value, "z" }, ShellSyntax.SplitWords(ShellSyntax.Quote(value) + " z", Lookup, new List<string>()));
        }

        [Fact]
        public void ParseArrayAssignment_MatchesBash()
        {
            const string text = "# c\nabbr=(\n  'HD'\n  'don'\\''t'\n  '\\bhd\\s'\n  # mid\n  '  VHS'\n)\n";
            var errors = new List<string>();
            IReadOnlyList<string>? list = ShellSyntax.ParseArrayAssignment(text, "abbr", Lookup, errors);
            Assert.Empty(errors);
            Assert.Equal(new[] { "HD", "don't", "\\bhd\\s", "  VHS" }, list);
        }

        [Fact]
        public void ParseArrayAssignment_Empty()
        {
            IReadOnlyList<string>? list = ShellSyntax.ParseArrayAssignment("patterns=(\n)\n", "patterns", Lookup, new List<string>());
            Assert.NotNull(list);
            Assert.Empty(list!);
        }

        [Fact]
        public void ParseArrayAssignment_WrongName_IsAnError()
        {
            var errors = new List<string>();
            Assert.Null(ShellSyntax.ParseArrayAssignment("other=('a')", "abbr", Lookup, errors));
            Assert.Single(errors);
        }

        [Fact]
        public void ParseArrayAssignment_MissingParenthesis_IsAnError()
        {
            var errors = new List<string>();
            Assert.Null(ShellSyntax.ParseArrayAssignment("abbr=( 'x'", "abbr", Lookup, errors));
            Assert.Single(errors);
        }

        [Fact]
        public void ParseAssociativeArrayAssignment_MatchesBash()
        {
            const string text = "# c\ndeclare -A tagfixes=(\n  [favorite]='fav'\n  ['\\.\\.+']='.'\n)\n";
            var errors = new List<string>();
            IReadOnlyDictionary<string, string>? array = ShellSyntax.ParseAssociativeArrayAssignment(text, "tagfixes", Lookup, errors);
            Assert.Empty(errors);
            Assert.NotNull(array);
            Assert.Equal(2, array!.Count);
            Assert.Equal("fav", array["favorite"]);
            Assert.Equal(".", array["\\.\\.+"]);
        }

        [Fact]
        public void ParseAssociativeArrayAssignment_WithoutDeclare_IsAnError()
        {
            var errors = new List<string>();
            Assert.Null(ShellSyntax.ParseAssociativeArrayAssignment("tagfixes=([a]='b')", "tagfixes", Lookup, errors));
            Assert.Single(errors);
        }

        [Theory]
        [InlineData("x\nabbr=(", "abbr", true)]
        [InlineData("  declare -A tagfixes=(", "tagfixes", true)]
        [InlineData("HD\nVHS", "abbr", false)]
        [InlineData("(\n[a]='b'\n)", "tagfixes", false)]
        [InlineData("# abbr=(", "abbr", false)]
        public void HasArrayAssignment_TellsOldFromNew(string text, string name, bool expected)
        {
            Assert.Equal(expected, ShellSyntax.HasArrayAssignment(text, name));
        }
    }
}
