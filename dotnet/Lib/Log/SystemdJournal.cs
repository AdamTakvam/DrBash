using System;
using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace DrDotNet.Lib.Log
{
    /// <summary>
    /// Writes entries to the systemd journal through its native socket.
    /// </summary>
    /// <remarks>
    /// The native protocol (https://systemd.io/JOURNAL_NATIVE_PROTOCOL/) keeps a message with
    /// line breaks as one entry, and it keeps the structured fields. The logger command
    /// (which the Dr. Bash logging library uses) cannot send structured fields.
    /// </remarks>
    public sealed class SystemdJournal : IJournal
    {
        /// <summary>The standard location of the journald native socket.</summary>
        public const string DefaultSocketPath = "/run/systemd/journal/socket";

        private readonly string _identifier;
        private readonly string _socketPath;

        /// <summary>Creates a journal writer.</summary>
        /// <param name="identifier">The SYSLOG_IDENTIFIER of each entry (journalctl -t shows entries by this value).</param>
        /// <param name="socketPath">The journald native socket.</param>
        public SystemdJournal(string identifier, string socketPath = DefaultSocketPath)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new ArgumentException("An identifier is necessary.", nameof(identifier));
            _identifier = identifier;
            _socketPath = socketPath ?? throw new ArgumentNullException(nameof(socketPath));
        }

        /// <inheritdoc />
        public void Write(JournalEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));

            byte[] datagram = Serialize(entry, _identifier);
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
                socket.SendTo(datagram, new UnixDomainSocketEndPoint(_socketPath));
            }
            catch (SocketException ex)
            {
                throw new JournalException($"Cannot write to the system journal at {_socketPath}: {ex.Message}", ex);
            }
        }

        /// <summary>Encodes an entry in the journald native protocol.</summary>
        internal static byte[] Serialize(JournalEntry entry, string identifier)
        {
            using var stream = new MemoryStream();
            WriteField(stream, "MESSAGE", entry.Message);
            WriteField(stream, "PRIORITY", ((int)entry.Priority).ToString(System.Globalization.CultureInfo.InvariantCulture));
            WriteField(stream, "SYSLOG_IDENTIFIER", identifier);
            foreach (var field in entry.Fields)
            {
                if (field.Key != "SYSLOG_IDENTIFIER")
                    WriteField(stream, field.Key, field.Value);
            }
            return stream.ToArray();
        }

        // A value without a line break is sent as "NAME=value\n".
        // A value with a line break is sent as "NAME\n", then the value length as a
        // little-endian 64-bit integer, then the value, then "\n".
        private static void WriteField(Stream stream, string name, string value)
        {
            byte[] nameBytes = Encoding.ASCII.GetBytes(name);
            byte[] valueBytes = Encoding.UTF8.GetBytes(value);
            stream.Write(nameBytes, 0, nameBytes.Length);

            if (value.IndexOf('\n') < 0)
            {
                stream.WriteByte((byte)'=');
                stream.Write(valueBytes, 0, valueBytes.Length);
            }
            else
            {
                stream.WriteByte((byte)'\n');
                var length = new byte[8];
                BinaryPrimitives.WriteUInt64LittleEndian(length, (ulong)valueBytes.Length);
                stream.Write(length, 0, length.Length);
                stream.Write(valueBytes, 0, valueBytes.Length);
            }
            stream.WriteByte((byte)'\n');
        }
    }
}
