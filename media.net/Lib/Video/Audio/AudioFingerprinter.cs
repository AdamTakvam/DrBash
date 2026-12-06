using System;
using System.Buffers.Binary;
using System.Globalization;

namespace DrMedia.Lib.Video.Audio
{
    /// <summary>Makes audio fingerprints.</summary>
    public interface IAudioFingerprinter
    {
        /// <summary>Makes the fingerprint of a part of an audio stream.</summary>
        /// <param name="path">The media file.</param>
        /// <param name="streamIndex">The audio stream index (see <see cref="AudioStreamInfo.Index"/>).</param>
        /// <param name="startSeconds">The start of the part, from the start of the file.</param>
        /// <param name="lengthSeconds">The length of the part.</param>
        /// <exception cref="MediaToolException">The audio cannot be read.</exception>
        AudioFingerprint Fingerprint(string path, int streamIndex, double startSeconds, double lengthSeconds);
    }

    /// <summary>
    /// Makes Chromaprint fingerprints through ffmpeg, which includes Chromaprint as its
    /// "chromaprint" output format. Thus no other program or library is necessary.
    /// </summary>
    public sealed class ChromaprintFingerprinter : IAudioFingerprinter
    {
        private readonly FfmpegTools _tools;

        /// <summary>Creates a fingerprinter.</summary>
        public ChromaprintFingerprinter(FfmpegTools tools)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        }

        /// <inheritdoc />
        public AudioFingerprint Fingerprint(string path, int streamIndex, double startSeconds, double lengthSeconds)
        {
            // "-fp_format raw" writes the fingerprint as 32-bit little-endian values, without
            // the compression and base64 text of the AcoustID web format.
            byte[] raw = ToolRunner.Run(_tools.FfmpegPath, new[]
            {
                "-v", "error",
                "-nostdin",
                "-ss", startSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                "-i", path,
                "-t", lengthSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                "-map", "0:" + streamIndex.ToString(CultureInfo.InvariantCulture),
                "-f", "chromaprint",
                "-fp_format", "raw",
                "-",
            }, _tools.TimeoutSeconds);

            var items = new uint[raw.Length / 4];
            for (int i = 0; i < items.Length; i++)
                items[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(i * 4, 4));
            return new AudioFingerprint(items);
        }
    }
}
