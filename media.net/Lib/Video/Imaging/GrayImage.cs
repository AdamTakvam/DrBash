using System;

namespace DrMedia.Lib.Video.Imaging
{
    /// <summary>An 8-bit grayscale (luma) image, stored row by row.</summary>
    public sealed class GrayImage
    {
        /// <summary>Creates an image from pixel data.</summary>
        /// <param name="width">Width in pixels.</param>
        /// <param name="height">Height in pixels.</param>
        /// <param name="pixels">width * height bytes, row by row, top row first.</param>
        public GrayImage(int width, int height, byte[] pixels)
        {
            if (width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0)
                throw new ArgumentOutOfRangeException(nameof(height));
            if (pixels == null)
                throw new ArgumentNullException(nameof(pixels));
            if (pixels.Length != width * height)
                throw new ArgumentException($"Expected {width * height} bytes, got {pixels.Length}.", nameof(pixels));

            Width = width;
            Height = height;
            Pixels = pixels;
        }

        /// <summary>Width in pixels.</summary>
        public int Width { get; }

        /// <summary>Height in pixels.</summary>
        public int Height { get; }

        /// <summary>The pixel values, row by row.</summary>
        public byte[] Pixels { get; }
    }
}
