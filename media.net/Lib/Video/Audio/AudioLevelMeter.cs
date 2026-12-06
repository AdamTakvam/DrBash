using System;
using System.Buffers.Binary;
using System.Globalization;

namespace DrMedia.Lib.Video.Audio
{
    /// <summary>Measures the level of audio.</summary>
    public interface IAudioLevelMeter
    {
        /// <summary>Measures the peak level of a part of an audio stream, in all channels.</summary>
        /// <param name="path">The media file.</param>
        /// <param name="streamIndex">The audio stream index (see <see cref="AudioStreamInfo.Index"/>).</param>
        /// <param name="startSeconds">The start of the part, from the start of the file.</param>
        /// <param name="lengthSeconds">The length of the part.</param>
        /// <returns>
        /// The peak level in decibels relative to full scale (dBFS): 0 is the loudest possible
        /// sample, and <see cref="double.NegativeInfinity"/> is digital silence.
        /// </returns>
        /// <exception cref="MediaToolException">The audio cannot be read.</exception>
        double MeasurePeakDecibels(string path, int streamIndex, double startSeconds, double lengthSeconds);
    }

    /// <summary>Measures audio levels with ffmpeg.</summary>
    public sealed class FfmpegAudioLevelMeter : IAudioLevelMeter
    {
        // A low sample rate is sufficient to find the peak, and keeps the data small.
        private const int SampleRate = 8000;

        private readonly FfmpegTools _tools;

        /// <summary>Creates a level meter.</summary>
        public FfmpegAudioLevelMeter(FfmpegTools tools)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        }

        /// <inheritdoc />
        public double MeasurePeakDecibels(string path, int streamIndex, double startSeconds, double lengthSeconds)
        {
            // The channels are not mixed: two channels in opposite phase would cancel each other
            // and look like silence.
            byte[] raw = ToolRunner.Run(_tools.FfmpegPath, new[]
            {
                "-v", "error",
                "-nostdin",
                "-ss", startSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                "-i", path,
                "-t", lengthSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                "-map", "0:" + streamIndex.ToString(CultureInfo.InvariantCulture),
                "-ar", SampleRate.ToString(CultureInfo.InvariantCulture),
                "-f", "s16le",
                "-",
            }, _tools.TimeoutSeconds);

            if (raw.Length < 2)
            {
                throw new MediaToolException(string.Format(CultureInfo.InvariantCulture,
                    "ffmpeg returned no audio from {0:0.000} s in: {1}", startSeconds, path));
            }

            int peak = 0;
            for (int i = 0; i + 1 < raw.Length; i += 2)
                peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(i, 2))));

            return peak == 0 ? double.NegativeInfinity : 20 * Math.Log10(peak / 32768.0);
        }
    }
}
