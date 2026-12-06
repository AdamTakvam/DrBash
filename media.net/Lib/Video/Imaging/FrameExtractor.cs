using System;
using System.Collections.Generic;
using System.Globalization;

namespace DrMedia.Lib.Video.Imaging
{
    /// <summary>Reads single frames from a video file.</summary>
    public interface IFrameExtractor
    {
        /// <summary>
        /// Reads the frame nearest to a time, scaled to a given size and converted to grayscale.
        /// </summary>
        /// <param name="path">The video file.</param>
        /// <param name="streamIndex">The video stream index (see <see cref="VideoStreamInfo.Index"/>).</param>
        /// <param name="positionSeconds">The time of the frame, from the start of the file.</param>
        /// <param name="width">The width of the returned image.</param>
        /// <param name="height">The height of the returned image.</param>
        /// <exception cref="MediaToolException">The frame cannot be read.</exception>
        GrayImage ExtractFrame(string path, int streamIndex, double positionSeconds, int width, int height);

        /// <summary>
        /// Reads all frames in a time range, scaled to a given size and converted to grayscale.
        /// </summary>
        /// <param name="path">The video file.</param>
        /// <param name="streamIndex">The video stream index (see <see cref="VideoStreamInfo.Index"/>).</param>
        /// <param name="startSeconds">The start of the range, from the start of the file.</param>
        /// <param name="lengthSeconds">The length of the range.</param>
        /// <param name="width">The width of the returned images.</param>
        /// <param name="height">The height of the returned images.</param>
        /// <returns>The frames in time order. There is at least one frame.</returns>
        /// <exception cref="MediaToolException">The frames cannot be read.</exception>
        IReadOnlyList<GrayImage> ExtractFrames(string path, int streamIndex, double startSeconds, double lengthSeconds,
            int width, int height);
    }

    /// <summary>Reads single frames with ffmpeg.</summary>
    public sealed class FfmpegFrameExtractor : IFrameExtractor
    {
        private readonly FfmpegTools _tools;

        /// <summary>Creates a frame extractor.</summary>
        public FfmpegFrameExtractor(FfmpegTools tools)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        }

        /// <inheritdoc />
        public GrayImage ExtractFrame(string path, int streamIndex, double positionSeconds, int width, int height)
        {
            // "-ss" before "-i" makes ffmpeg go directly to the nearest keyframe through the
            // file index, then decode forward to the exact time. Thus the time does not
            // increase with the file length.
            // The "area" scaler gives each output pixel the mean of the input pixels that it
            // covers. That is the most accurate method to make an image smaller.
            byte[] pixels = Run(path, streamIndex, positionSeconds, new[] { "-frames:v", "1" }, width, height);

            if (pixels.Length != width * height)
            {
                throw new MediaToolException(string.Format(CultureInfo.InvariantCulture,
                    "ffmpeg returned no frame at {0:0.000} s in: {1}", positionSeconds, path));
            }
            return new GrayImage(width, height, pixels);
        }

        /// <inheritdoc />
        public IReadOnlyList<GrayImage> ExtractFrames(string path, int streamIndex, double startSeconds, double lengthSeconds,
            int width, int height)
        {
            string length = lengthSeconds.ToString("0.000", CultureInfo.InvariantCulture);
            byte[] pixels = Run(path, streamIndex, startSeconds, new[] { "-t", length }, width, height);

            int frameSize = width * height;
            int count = pixels.Length / frameSize;
            if (count == 0)
            {
                throw new MediaToolException(string.Format(CultureInfo.InvariantCulture,
                    "ffmpeg returned no frames from {0:0.000} s in: {1}", startSeconds, path));
            }

            var frames = new List<GrayImage>(count);
            for (int i = 0; i < count; i++)
            {
                var frame = new byte[frameSize];
                Buffer.BlockCopy(pixels, i * frameSize, frame, 0, frameSize);
                frames.Add(new GrayImage(width, height, frame));
            }
            return frames;
        }

        private byte[] Run(string path, int streamIndex, double startSeconds, string[] limit, int width, int height)
        {
            var arguments = new List<string>
            {
                "-v", "error",
                "-nostdin",
                "-ss", startSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                "-i", path,
                "-map", "0:" + streamIndex.ToString(CultureInfo.InvariantCulture),
            };
            arguments.AddRange(limit);
            arguments.AddRange(new[]
            {
                "-vf", string.Format(CultureInfo.InvariantCulture, "scale={0}:{1}:flags=area", width, height),
                "-pix_fmt", "gray",
                "-f", "rawvideo",
                "-",
            });
            return ToolRunner.Run(_tools.FfmpegPath, arguments, _tools.TimeoutSeconds);
        }
    }
}
