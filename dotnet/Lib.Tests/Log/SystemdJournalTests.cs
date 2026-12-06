using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using Xunit;

using DrDotNet.Lib.Log;

namespace DrDotNet.Lib.Tests.Log
{
    public class SystemdJournalTests
    {
        [Fact]
        public void Serialize_SingleLineValues_UseNameEqualsValue()
        {
            var entry = new JournalEntry("hello", JournalPriority.Warning).SetField("MY_FIELD", "x");

            string text = Encoding.UTF8.GetString(SystemdJournal.Serialize(entry, "Test"));

            Assert.Equal("MESSAGE=hello\nPRIORITY=4\nSYSLOG_IDENTIFIER=Test\nMY_FIELD=x\n", text);
        }

        [Fact]
        public void Serialize_MultiLineValue_UsesLengthPrefix()
        {
            var entry = new JournalEntry("a\nb");

            byte[] data = SystemdJournal.Serialize(entry, "Test");

            byte[] expected = Encoding.ASCII.GetBytes("MESSAGE\n")
                .Concat(BitConverter.GetBytes(3UL))
                .Concat(Encoding.ASCII.GetBytes("a\nb\n"))
                .Concat(Encoding.ASCII.GetBytes("PRIORITY=6\nSYSLOG_IDENTIFIER=Test\n"))
                .ToArray();
            Assert.Equal(expected, data);
        }

        [Theory]
        [InlineData("lower")]
        [InlineData("_RESERVED")]
        [InlineData("1DIGIT")]
        [InlineData("HAS-DASH")]
        [InlineData("")]
        [InlineData("MESSAGE")]
        [InlineData("PRIORITY")]
        public void SetField_InvalidName_Throws(string name)
        {
            Assert.Throws<ArgumentException>(() => new JournalEntry("m").SetField(name, "v"));
        }

        [Fact]
        public void Write_SendsOneDatagramToTheSocket()
        {
            string socketPath = Path.Combine(Path.GetTempPath(), "drmedia-journal-" + Guid.NewGuid().ToString("N") + ".sock");
            using var listener = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            try
            {
                new SystemdJournal("Test", socketPath).Write(new JournalEntry("line 1\nline 2"));

                var buffer = new byte[4096];
                int received = listener.Receive(buffer);
                byte[] expected = SystemdJournal.Serialize(new JournalEntry("line 1\nline 2"), "Test");
                Assert.Equal(expected, buffer.Take(received).ToArray());
            }
            finally
            {
                File.Delete(socketPath);
            }
        }

        [Fact]
        public void Write_NoSocket_ThrowsJournalException()
        {
            var journal = new SystemdJournal("Test", "/nonexistent/drmedia/journal.sock");

            Assert.Throws<JournalException>(() => journal.Write(new JournalEntry("m")));
        }
    }
}
