using System;
using System.IO;
using Xunit;

namespace DrMedia.Log.Tests
{
    public class FileJournalTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "drmedia-log-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }

        [Fact]
        public void Format_IndentsMessageAndFields()
        {
            var entry = new JournalEntry("Dedupe: a b\nDecision: Duplicate", JournalPriority.Warning);
            entry.SetField("DEDUPE_FILE1", "/x/a.mp4");
            entry.SetField("DEDUPE_NOTE", "two\nlines");
            var time = new DateTimeOffset(2026, 11, 29, 10, 15, 0, 123, TimeSpan.FromHours(-7));

            string text = FileJournal.Format(entry, "VideoDeduper", time);

            Assert.Equal(
                "2026-11-29T10:15:00.123-07:00 VideoDeduper warning\n" +
                "  Dedupe: a b\n" +
                "  Decision: Duplicate\n" +
                "  DEDUPE_FILE1=/x/a.mp4\n" +
                "  DEDUPE_NOTE=two\\nlines\n",
                text);
        }

        [Fact]
        public void Write_MakesTheDirectoryAndAppends()
        {
            string path = Path.Combine(_directory, "sub", "test.log");
            var journal = new FileJournal("Test", path);

            journal.Write(new JournalEntry("first"));
            journal.Write(new JournalEntry("second"));

            string[] lines = File.ReadAllLines(path);
            Assert.Equal(4, lines.Length);
            Assert.EndsWith(" Test info", lines[0]);
            Assert.Equal("  first", lines[1]);
            Assert.Equal("  second", lines[3]);
        }

        [Fact]
        public void Write_ToADirectory_ThrowsJournalException()
        {
            Directory.CreateDirectory(_directory);
            var journal = new FileJournal("Test", _directory);

            Assert.Throws<JournalException>(() => journal.Write(new JournalEntry("x")));
        }

        [Fact]
        public void Open_WithLogPath_UsesThatFile()
        {
            string path = Path.Combine(_directory, "custom.log");

            var journal = Assert.IsType<FileJournal>(Journal.Open("Test", path, "/home/u", new FailingJournal()));

            Assert.Equal(path, journal.Path);
        }

        [Fact]
        public void Open_WithLogDirectory_UsesTheDefaultFileInIt()
        {
            Directory.CreateDirectory(_directory);

            var journal = Assert.IsType<FileJournal>(Journal.Open("Test", _directory, "/home/u", null));

            Assert.Equal(Path.Combine(_directory, "DRMEDIA.log"), journal.Path);
        }

        [Fact]
        public void Open_WithoutLogPath_UsesTheSystemLogThenTheHomeFile()
        {
            var systemLog = new FailingJournal();

            var journal = Assert.IsType<FallbackJournal>(Journal.Open("Test", null, _directory, systemLog));

            Assert.Same(systemLog, journal.Primary);
            Assert.Equal(Path.Combine(_directory, "DRMEDIA.log"), Assert.IsType<FileJournal>(journal.Fallback).Path);
        }

        [Fact]
        public void Open_WithoutSystemLog_UsesTheHomeFile()
        {
            var journal = Assert.IsType<FileJournal>(Journal.Open("Test", "", _directory, null));

            Assert.Equal(Path.Combine(_directory, "DRMEDIA.log"), journal.Path);
        }

        [Fact]
        public void Fallback_IsUsedOnlyIfThePrimaryFails()
        {
            string path = Path.Combine(_directory, "fallback.log");
            var file = new FileJournal("Test", path);

            new FallbackJournal(new SystemdJournal("Test", Path.Combine(_directory, "no-socket")), file)
                .Write(new JournalEntry("first"));
            new FallbackJournal(new NullJournal(), file).Write(new JournalEntry("second"));

            string[] lines = File.ReadAllLines(path);
            Assert.Equal("  first", lines[1]);
            Assert.Equal(2, lines.Length);
        }

        [Fact]
        public void Fallback_BothFail_ThrowsJournalException()
        {
            var journal = new FallbackJournal(new FailingJournal(), new FailingJournal());

            var ex = Assert.Throws<JournalException>(() => journal.Write(new JournalEntry("x")));
            Assert.Equal("failed failed", ex.Message);
        }

        [Fact]
        public void WindowsEventLog_OnOtherSystems_ThrowsJournalException()
        {
            if (OperatingSystem.IsWindows())
                return;

            Assert.Throws<JournalException>(() => new WindowsEventLog("Test").Write(new JournalEntry("x")));
        }

        private sealed class FailingJournal : IJournal
        {
            public void Write(JournalEntry entry) => throw new JournalException("failed");
        }

        private sealed class NullJournal : IJournal
        {
            public void Write(JournalEntry entry)
            {
            }
        }
    }
}
