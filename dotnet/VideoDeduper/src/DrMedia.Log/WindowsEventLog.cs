using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DrMedia.Log
{
    /// <summary>
    /// Writes entries to the Windows Application event log.
    /// </summary>
    /// <remarks>
    /// The Win32 API is called directly, because the EventLog class is not in the .NET base class
    /// library. The source does not have to be registered, which needs administrator rights. Thus
    /// Event Viewer shows a note that the description of the event is not found, and then the text
    /// of the entry.
    /// </remarks>
    public sealed class WindowsEventLog : IJournal
    {
        private const ushort EventTypeError = 0x0001;
        private const ushort EventTypeWarning = 0x0002;
        private const ushort EventTypeInformation = 0x0004;

        private readonly string _identifier;

        /// <summary>Creates a journal writer.</summary>
        /// <param name="identifier">The event source name of each entry.</param>
        public WindowsEventLog(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new ArgumentException("An identifier is necessary.", nameof(identifier));
            _identifier = identifier;
        }

        /// <inheritdoc />
        public void Write(JournalEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));

            try
            {
                IntPtr handle = RegisterEventSourceW(null, _identifier);
                if (handle == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    var strings = new[] { JournalText.Body(entry) };
                    if (!ReportEventW(handle, EventType(entry.Priority), 0, 0, IntPtr.Zero, 1, 0, strings, IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                finally
                {
                    DeregisterEventSource(handle);
                }
            }
            catch (Exception ex) when (ex is Win32Exception || ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                throw new JournalException($"Cannot write to the Windows event log: {ex.Message}", ex);
            }
        }

        private static ushort EventType(JournalPriority priority)
        {
            if (priority <= JournalPriority.Error)
                return EventTypeError;
            return priority == JournalPriority.Warning ? EventTypeWarning : EventTypeInformation;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr RegisterEventSourceW(string? uncServerName, string sourceName);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DeregisterEventSource(IntPtr eventLog);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ReportEventW(IntPtr eventLog, ushort type, ushort category, uint eventId,
            IntPtr userSid, ushort numStrings, uint dataSize, string[] strings, IntPtr rawData);
    }
}
