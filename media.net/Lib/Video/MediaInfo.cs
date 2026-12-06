using System;

namespace DrMedia.Lib.Video
{
    /// <summary>Properties of a media file, as read from its headers.</summary>
    public sealed class MediaInfo
    {
        /// <summary>Creates the properties of a media file.</summary>
        public MediaInfo(string path, long sizeBytes, double durationSeconds, VideoStreamInfo? video, AudioStreamInfo? audio)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            SizeBytes = sizeBytes;
            DurationSeconds = durationSeconds;
            Video = video;
            Audio = audio;
        }

        /// <summary>The file path.</summary>
        public string Path { get; }

        /// <summary>The file size in bytes.</summary>
        public long SizeBytes { get; }

        /// <summary>The runtime of the file (the longest stream), in seconds.</summary>
        public double DurationSeconds { get; }

        /// <summary>The first video stream, or null if the file has none. Cover art is not a video stream.</summary>
        public VideoStreamInfo? Video { get; }

        /// <summary>The first audio stream, or null if the file has none.</summary>
        public AudioStreamInfo? Audio { get; }
    }

    /// <summary>Properties of a video stream.</summary>
    public sealed class VideoStreamInfo
    {
        /// <summary>Creates the properties of a video stream.</summary>
        public VideoStreamInfo(int index, string codecName, int width, int height, Rational sampleAspectRatio,
            Rational frameRate, long? bitRate, int rotation)
        {
            Index = index;
            CodecName = codecName ?? throw new ArgumentNullException(nameof(codecName));
            Width = width;
            Height = height;
            SampleAspectRatio = sampleAspectRatio.IsPositive ? sampleAspectRatio : new Rational(1, 1);
            FrameRate = frameRate;
            BitRate = bitRate;
            Rotation = rotation;
        }

        /// <summary>The stream index in the file (ffmpeg -map 0:index).</summary>
        public int Index { get; }

        /// <summary>The codec name, as ffprobe reports it (for example: h264, hevc).</summary>
        public string CodecName { get; }

        /// <summary>The stored frame width in pixels.</summary>
        public int Width { get; }

        /// <summary>The stored frame height in pixels.</summary>
        public int Height { get; }

        /// <summary>
        /// The shape of one pixel. It is 1:1 for most files. DVD video, for example, keeps a
        /// 16:9 picture in 720x480 pixels with wide pixels (32:27).
        /// </summary>
        public Rational SampleAspectRatio { get; }

        /// <summary>The frame rate, as an exact fraction (ffprobe r_frame_rate).</summary>
        public Rational FrameRate { get; }

        /// <summary>The bit rate of the video stream only, in bits per second, or null if the file does not record it.</summary>
        public long? BitRate { get; }

        /// <summary>The rotation in degrees that players apply (0, 90, 180, or 270).</summary>
        public int Rotation { get; }

        /// <summary>True when players turn the picture on its side.</summary>
        public bool IsSideways => Rotation == 90 || Rotation == 270;

        /// <summary>The width of a decoded frame. ffmpeg applies the rotation when it decodes.</summary>
        public int FrameWidth => IsSideways ? Height : Width;

        /// <summary>The height of a decoded frame. ffmpeg applies the rotation when it decodes.</summary>
        public int FrameHeight => IsSideways ? Width : Height;

        /// <summary>The shape of the picture as players show it: width divided by height.</summary>
        public double DisplayAspectRatio
        {
            get
            {
                double ratio = Width * SampleAspectRatio.ToDouble() / Height;
                return IsSideways ? 1 / ratio : ratio;
            }
        }
    }

    /// <summary>Properties of an audio stream.</summary>
    public sealed class AudioStreamInfo
    {
        /// <summary>Creates the properties of an audio stream.</summary>
        public AudioStreamInfo(int index, string codecName, int sampleRate, int channels, double? durationSeconds)
        {
            Index = index;
            CodecName = codecName ?? throw new ArgumentNullException(nameof(codecName));
            SampleRate = sampleRate;
            Channels = channels;
            DurationSeconds = durationSeconds;
        }

        /// <summary>The stream index in the file (ffmpeg -map 0:index).</summary>
        public int Index { get; }

        /// <summary>The codec name, as ffprobe reports it (for example: aac, mp3).</summary>
        public string CodecName { get; }

        /// <summary>Samples per second.</summary>
        public int SampleRate { get; }

        /// <summary>The number of channels.</summary>
        public int Channels { get; }

        /// <summary>The stream runtime in seconds, or null if the file does not record it.</summary>
        public double? DurationSeconds { get; }
    }
}
