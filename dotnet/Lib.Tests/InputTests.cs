using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // lib/input.sh has no Bash tests. The terminal is scripted: each read takes the next answer.
    public class InputTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "drdotnet-input-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly FakeTerminal _terminal = new FakeTerminal();
        private readonly Input _input;

        public InputTests()
        {
            Directory.CreateDirectory(_dir);
            _log = new Logger(_out, _err);
            var config = new Config(_log, new Dictionary<string, string> { ["HOME"] = "/home/u" });
            _input = new Input(_log, new Runner(_log, config), _terminal);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }

        private sealed class FakeTerminal : ITerminal
        {
            public Queue<string?> Lines { get; } = new Queue<string?>();
            public Queue<string?> Keys { get; } = new Queue<string?>();
            public List<string> Prompts { get; } = new List<string>();
            public List<string> Texts { get; } = new List<string>();
            public List<string[]> Histories { get; } = new List<string[]>();
            public string Written { get; private set; } = string.Empty;

            public string? EditLine(string prompt, string text, IReadOnlyList<string> history)
            {
                Prompts.Add(prompt);
                Texts.Add(text);
                Histories.Add(history.ToArray());
                return Lines.Count > 0 ? Lines.Dequeue() : null;
            }

            public string? ReadLine(string prompt)
            {
                Prompts.Add(prompt);
                return Lines.Count > 0 ? Lines.Dequeue() : null;
            }

            public string? ReadKey()
            {
                return Keys.Count > 0 ? Keys.Dequeue() : null;
            }

            public void Write(string text)
            {
                Written += text;
            }
        }

        private void Keys(string keys)
        {
            foreach (char c in keys)
                _terminal.Keys.Enqueue(c == '\n' ? string.Empty : c.ToString());
        }

        // -------------------- History --------------------

        [Fact]
        public void PushHistory_WithoutInit_DoesNothing()
        {
            _input.PushHistory("a");
            Assert.Empty(_input.History);
        }

        [Fact]
        public void PushHistory_AfterInit_AddsNonEmptyLines()
        {
            _input.InitHistory();
            _input.PushHistory("a");
            _input.PushHistory("");
            _input.PushHistory(null);
            _input.PushHistory("b");
            Assert.Equal(new[] { "a", "b" }, _input.History);
        }

        [Fact]
        public void PushHistory_KeepsDuplicates()
        {
            _input.InitHistory();
            _input.PushHistory("a");
            _input.PushHistory("a");
            Assert.Equal(new[] { "a", "a" }, _input.History);
        }

        [Fact]
        public void InitHistory_EmptiesTheHistory()
        {
            _input.InitHistory();
            _input.PushHistory("a");
            _input.InitHistory();
            Assert.Empty(_input.History);
        }

        [Fact]
        public void ClearHistory_EmptiesButKeepsItOn()
        {
            _input.InitHistory();
            _input.PushHistory("a");
            _input.ClearHistory();
            Assert.Empty(_input.History);
            _input.PushHistory("b");
            Assert.Equal(new[] { "b" }, _input.History);
        }

        // -------------------- EditorLine --------------------

        [Fact]
        public void EditorLine_ReturnsTheLine_AndWritesALineBreakFirst()
        {
            _terminal.Lines.Enqueue("hello");
            Assert.Equal("hello", _input.EditorLine("cmd: "));
            Assert.Equal("\n", _out.ToString());
            Assert.Equal("cmd: ", _terminal.Prompts.Single());
        }

        [Fact]
        public void EditorLine_GivesTheStartText()
        {
            _terminal.Lines.Enqueue("x");
            _input.EditorLine("p", "abc");
            Assert.Equal("abc", _terminal.Texts.Single());
        }

        [Fact]
        public void EditorLine_NoStartText_IsEmpty()
        {
            _terminal.Lines.Enqueue("x");
            _input.EditorLine("p");
            Assert.Equal(string.Empty, _terminal.Texts.Single());
        }

        [Fact]
        public void EditorLine_EmptyPrompt_UsesDefaultPrompt()
        {
            _terminal.Lines.Enqueue("x");
            _terminal.Lines.Enqueue("y");
            _input.EditorLine("");
            _input.DefaultPrompt = "$ ";
            _input.EditorLine(null);
            Assert.Equal(new[] { "> ", "$ " }, _terminal.Prompts);
        }

        [Fact]
        public void EditorLine_EndOfInput_GivesEmpty()
        {
            Assert.Equal(string.Empty, _input.EditorLine("p"));
            Assert.True(_input.EndOfInput);
        }

        [Fact]
        public void EditorLine_EmptyLine_IsNotEndOfInput()
        {
            _terminal.Lines.Enqueue("");
            _terminal.Lines.Enqueue("x");
            Assert.Equal(string.Empty, _input.EditorLine("p"));
            Assert.False(_input.EndOfInput);
            Assert.Equal("x", _input.EditorLine("p"));
            Assert.False(_input.EndOfInput);
        }

        [Fact]
        public void EditorLine_AddsToHistory_AndGivesTheHistoryToTheEditor()
        {
            _input.InitHistory();
            _terminal.Lines.Enqueue("one");
            _terminal.Lines.Enqueue("");
            _terminal.Lines.Enqueue("two");
            _terminal.Lines.Enqueue("three");
            _input.EditorLine("p");
            _input.EditorLine("p");
            _input.EditorLine("p");
            _input.EditorLine("p");
            Assert.Equal(new[] { "one", "two", "three" }, _input.History);
            Assert.Equal(new[] { "one", "two" }, _terminal.Histories[3]);
            Assert.Empty(_terminal.Histories[0]);
        }

        // -------------------- ReadLine and ReadChar --------------------

        [Fact]
        public void ReadLine_ReturnsTheLine_AndAddsToHistory()
        {
            _input.InitHistory();
            _terminal.Lines.Enqueue("abc");
            Assert.Equal("abc", _input.ReadLine("q? "));
            Assert.Equal("q? ", _terminal.Prompts.Single());
            Assert.Equal(new[] { "abc" }, _input.History);
            Assert.Equal(string.Empty, _out.ToString());
        }

        [Fact]
        public void ReadLine_EndOfInput_GivesEmpty()
        {
            Assert.Equal(string.Empty, _input.ReadLine(""));
            Assert.Equal("> ", _terminal.Prompts.Single());
        }

        [Fact]
        public void ReadChar_ReturnsOneKey_AndNoHistory()
        {
            _input.InitHistory();
            Keys("yz");
            Assert.Equal("y", _input.ReadChar("Sure? "));
            Assert.Equal("Sure? ", _terminal.Written);
            Assert.Empty(_input.History);
        }

        [Fact]
        public void ReadChar_EnterAndEndOfInput_GiveEmpty()
        {
            Keys("\n");
            Assert.Equal(string.Empty, _input.ReadChar("p"));
            Assert.Equal(string.Empty, _input.ReadChar("p"));
        }

        // -------------------- TriggerLine --------------------

        [Fact]
        public void TriggerLine_StopsAtEnter_WithoutTheEnter()
        {
            Keys("abc\nxyz");
            Assert.Equal("abc", _input.TriggerLine("p ", "+-"));
            Assert.Equal("p ", _terminal.Written);
        }

        [Fact]
        public void TriggerLine_StopsAtATrigger_WithTheTrigger_AndALineBreak()
        {
            Keys("ab+cd\n");
            Assert.Equal("ab+", _input.TriggerLine("p ", "+-"));
            Assert.Equal("p \n", _terminal.Written);
        }

        [Fact]
        public void TriggerLine_FirstKeyIsATrigger()
        {
            Keys("-");
            Assert.Equal("-", _input.TriggerLine("p", "+-"));
        }

        [Fact]
        public void TriggerLine_TriggersAreNotARegex()
        {
            // Bash added a literal "\n" to the triggers, so "n" ended the input; "." as a regex matched any key.
            Keys("n.x\n");
            Assert.Equal("n.x", _input.TriggerLine("p", ""));
            Keys("ab.c\n");
            Assert.Equal("ab", _input.TriggerLine("p", "b"));
        }

        [Fact]
        public void TriggerLine_NoTriggers_ReadsToEnter()
        {
            Keys("hello\n");
            Assert.Equal("hello", _input.TriggerLine("p", null));
        }

        [Fact]
        public void TriggerLine_EndOfInput_GivesTheTextSoFar()
        {
            Keys("ab");
            Assert.Equal("ab", _input.TriggerLine("p", "+"));
        }

        [Fact]
        public void TriggerLine_AddsToHistory()
        {
            _input.InitHistory();
            Keys("ab+");
            _input.TriggerLine("p", "+");
            Assert.Equal(new[] { "ab+" }, _input.History);
        }

        // -------------------- GetBaseFilename and GetFileExtension --------------------

        [Theory]
        [InlineData("/v/a.b.mp4", "a.b")]
        [InlineData("a.mp4", "a")]
        [InlineData("/v.d/file", "file")]
        [InlineData("noext", "noext")]
        [InlineData(".hidden", "")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void GetBaseFilename_Works(string? filename, string expected)
        {
            Assert.Equal(expected, Input.GetBaseFilename(filename));
        }

        [Theory]
        [InlineData("/v/a.b.mp4", "mp4")]
        [InlineData("a.MKV", "MKV")]
        [InlineData("/v.d/file", "")]
        [InlineData("noext", "")]
        [InlineData(".hidden", "hidden")]
        [InlineData("a.", "")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void GetFileExtension_Works(string? filename, string expected)
        {
            Assert.Equal(expected, Input.GetFileExtension(filename));
        }

        // -------------------- EditFilename --------------------

        [Fact]
        public void EditFilename_NoName_Returns1()
        {
            string newName;
            Assert.Equal(1, _input.EditFilename("", out newName));
            Assert.Equal(1, _input.EditFilename(null, out newName));
            Assert.Equal(string.Empty, newName);
            Assert.Empty(_terminal.Prompts);
        }

        [Fact]
        public void EditFilename_EditsTheNameWithoutExtension()
        {
            _terminal.Lines.Enqueue("new name");
            string newName;
            Assert.Equal(0, _input.EditFilename("/v/sub/old name.mp4", out newName));
            Assert.Equal("/v/sub/new name.mp4", newName);
            Assert.Equal("New Filename> ", _terminal.Prompts.Single());
            Assert.Equal("old name", _terminal.Texts.Single());
        }

        [Fact]
        public void EditFilename_Extension_EditsTheWholeName()
        {
            _terminal.Lines.Enqueue("b.mkv");
            string newName;
            Assert.Equal(0, _input.EditFilename("/v/a.mp4", out newName, extension: true));
            Assert.Equal("/v/b.mkv", newName);
            Assert.Equal("a.mp4", _terminal.Texts.Single());
        }

        [Fact]
        public void EditFilename_Unchanged_IsCancelled()
        {
            _terminal.Lines.Enqueue("a");
            string newName;
            Assert.Equal(1, _input.EditFilename("/v/a.mp4", out newName));
            Assert.Equal(string.Empty, newName);
            Assert.Equal("Filename edit cancelled!\n\n", _err.ToString());
        }

        [Fact]
        public void EditFilename_Empty_IsCancelled()
        {
            // Bash added the extension first, so the file was renamed to ".mp4".
            _terminal.Lines.Enqueue("");
            string newName;
            Assert.Equal(1, _input.EditFilename("/v/a.mp4", out newName));
            Assert.Equal(string.Empty, newName);
        }

        [Fact]
        public void EditFilename_NoExtension_AddsNone()
        {
            _terminal.Lines.Enqueue("b");
            string newName;
            Assert.Equal(0, _input.EditFilename("/v/a", out newName));
            Assert.Equal("/v/b", newName);
            Assert.Equal("a", _terminal.Texts.Single());
        }

        [Theory]
        [InlineData("a.mp4", "./b.mp4")]
        [InlineData("/a.mp4", "/b.mp4")]
        [InlineData("x/a.mp4", "x/b.mp4")]
        public void EditFilename_PathAsDirname(string filename, string expected)
        {
            _terminal.Lines.Enqueue("b");
            string newName;
            Assert.Equal(0, _input.EditFilename(filename, out newName));
            Assert.Equal(expected, newName);
        }

        [Fact]
        public void EditFilename_DoesNotRenameWithoutR()
        {
            string file = Path.Combine(_dir, "a.mp4");
            File.WriteAllText(file, "x");
            _terminal.Lines.Enqueue("b");
            string newName;
            Assert.Equal(0, _input.EditFilename(file, out newName));
            Assert.True(File.Exists(file));
            Assert.False(File.Exists(newName));
        }

        [Fact]
        public void EditFilename_R_RenamesTheFile()
        {
            // RunMode.Auto, as in Bash: with sudo if the user can use it. In debug mode Run only writes the command.
            string file = Path.Combine(_dir, "a.mp4");
            File.WriteAllText(file, "x");
            _terminal.Lines.Enqueue("b");
            _log.Verbose = true;
            _log.Debug = true;
            string newName;
            Assert.Equal(0, _input.EditFilename(file, out newName, rename: true));
            Assert.Equal(Path.Combine(_dir, "b.mp4"), newName);
            Assert.Contains("Renaming file on disk...", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("mv -i " + file + " " + newName + " ", _err.ToString(), StringComparison.Ordinal);
            Assert.Contains("because DEBUG mode is activated", _err.ToString(), StringComparison.Ordinal);
            Assert.True(File.Exists(file));
        }

        // -------------------- Prompt --------------------

        [Fact]
        public void Prompt_Freeform_UsesTheEditor()
        {
            // Bash read $ptype but set $pType, so every call returned 99.
            _input.InitHistory();
            _terminal.Lines.Enqueue("my text");
            string value;
            Assert.Equal(0, _input.Prompt("Name?", PromptType.Freeform, out value));
            Assert.Equal("my text", value);
            Assert.Equal("Name? ", _terminal.Prompts.Single());
            Assert.Equal(new[] { "my text" }, _input.History);
        }

        [Fact]
        public void Prompt_Selection_ShowsTheOptions_DefaultInUpperCase()
        {
            Keys("n");
            string value;
            Assert.Equal(0, _input.Prompt("Delete", PromptType.Selection, out value, "y", "N", "q"));
            Assert.Equal("n", value);
            Assert.Equal("Delete [Y/n/q]? ", _terminal.Written);
        }

        [Fact]
        public void Prompt_Selection_NeedsTwoOptions()
        {
            string value;
            Assert.Equal(99, _input.Prompt("Delete", PromptType.Selection, out value, "y"));
            Assert.Equal(99, _input.Prompt("Delete", PromptType.Selection, out value));
            Assert.Equal(string.Empty, _terminal.Written);
        }

        [Theory]
        [InlineData("5", 0, "5")]
        [InlineData("1", 0, "1")]
        [InlineData("10", 0, "10")]
        [InlineData("0", 3, "")]
        [InlineData("11", 3, "")]
        [InlineData("abc", 3, "")]
        [InlineData("", 3, "")]
        public void Prompt_Integer_ChecksTheRange(string typed, int status, string expected)
        {
            _terminal.Lines.Enqueue(typed);
            string value;
            Assert.Equal(status, _input.Prompt("How many?", PromptType.Integer, out value, "1-10"));
            Assert.Equal(expected, value);
            Assert.Equal("How many? ", _terminal.Prompts.Single());
            if (status == 3)
                Assert.Contains("Value entered " + typed + " does not fall within expected range 1-10", _err.ToString(), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData()]
        [InlineData("10")]
        [InlineData("a-b")]
        public void Prompt_Integer_BadRange_Returns99(params string[] validation)
        {
            string value;
            Assert.Equal(99, _input.Prompt("How many?", PromptType.Integer, out value, validation));
            Assert.Empty(_terminal.Prompts);
        }

        [Theory]
        [InlineData(PromptType.Phone, "Phone number entry not yet implemented.")]
        [InlineData(PromptType.Email, "Email address entry not yet implemented.")]
        public void Prompt_NotImplemented_Returns99(PromptType type, string error)
        {
            string value;
            Assert.Equal(99, _input.Prompt("x", type, out value));
            Assert.Contains(error, _err.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Prompt_UnknownType_Returns99()
        {
            string value;
            Assert.Equal(99, _input.Prompt("x", (PromptType)9, out value));
        }

        [Fact]
        public void PromptVerbose_OnlyInVerboseMode()
        {
            _terminal.Lines.Enqueue("a");
            string value;
            Assert.Equal(1, _input.PromptVerbose("x", PromptType.Freeform, out value));
            Assert.Empty(_terminal.Prompts);
            _log.Verbose = true;
            Assert.Equal(0, _input.PromptVerbose("x", PromptType.Freeform, out value));
            Assert.Equal("a", value);
        }

        [Fact]
        public void PromptDebug_OnlyInDebugMode()
        {
            _terminal.Lines.Enqueue("a");
            string value;
            _log.Verbose = true;
            Assert.Equal(1, _input.PromptDebug("x", PromptType.Freeform, out value));
            _log.Debug = true;
            Assert.Equal(0, _input.PromptDebug("x", PromptType.Freeform, out value));
            Assert.Equal("a", value);
        }
    }
}
