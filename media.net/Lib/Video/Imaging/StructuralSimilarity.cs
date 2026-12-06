using System;

namespace DrMedia.Lib.Video.Imaging
{
    /// <summary>
    /// The Structural Similarity Index (SSIM): a measure of how alike two images look to a person.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Reference: Z. Wang, A. C. Bovik, H. R. Sheikh, E. P. Simoncelli, "Image Quality Assessment:
    /// From Error Visibility to Structural Similarity", IEEE Transactions on Image Processing, 2004.
    /// This implementation uses the same constants as the reference MATLAB code
    /// (11x11 Gaussian window, sigma 1.5, K1 = 0.01, K2 = 0.03).
    /// </para>
    /// <para>
    /// A pixel-by-pixel comparison fails on two encodes of the same picture, because lossy
    /// compression changes almost every pixel a little. SSIM compares, in each small window, the
    /// mean brightness, the contrast, and the structure (the pattern of light and dark). Block
    /// artifacts and noise from compression change these values only a small amount, so two
    /// encodes of one frame get a score near 1. Different pictures get a much lower score.
    /// </para>
    /// </remarks>
    public static class StructuralSimilarity
    {
        private const int WindowSize = 11;
        private const double Sigma = 1.5;
        private const double C1 = (0.01 * 255) * (0.01 * 255);
        private const double C2 = (0.03 * 255) * (0.03 * 255);

        private static readonly double[] Kernel = MakeGaussianKernel();

        /// <summary>
        /// The size at which to compare two frames, from the size of the smaller frame.
        /// </summary>
        /// <remarks>
        /// SSIM measures detail at the scale of its 11-pixel window. Wang et al. recommend that
        /// large images first be made smaller, so that the shorter side is approximately 256 pixels.
        /// This also removes most compression noise, and it makes the calculation much faster.
        /// </remarks>
        public static void GetComparisonSize(int width, int height, out int comparisonWidth, out int comparisonHeight)
        {
            if (width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0)
                throw new ArgumentOutOfRangeException(nameof(height));

            int factor = Math.Max(1, (int)Math.Round(Math.Min(width, height) / 256.0));
            comparisonWidth = Math.Max(WindowSize, width / factor);
            comparisonHeight = Math.Max(WindowSize, height / factor);
        }

        /// <summary>Calculates the mean SSIM of two images of the same size.</summary>
        /// <returns>A value from 0 (no similarity) to 1 (the same image).</returns>
        public static double Compare(GrayImage first, GrayImage second)
        {
            if (first == null)
                throw new ArgumentNullException(nameof(first));
            if (second == null)
                throw new ArgumentNullException(nameof(second));
            if (first.Width != second.Width || first.Height != second.Height)
                throw new ArgumentException("The images must be the same size.");
            if (first.Width < WindowSize || first.Height < WindowSize)
                throw new ArgumentException($"The images must be at least {WindowSize}x{WindowSize} pixels.");

            int width = first.Width;
            int height = first.Height;
            int count = width * height;

            var x = new double[count];
            var y = new double[count];
            var xx = new double[count];
            var yy = new double[count];
            var xy = new double[count];
            for (int i = 0; i < count; i++)
            {
                double a = first.Pixels[i];
                double b = second.Pixels[i];
                x[i] = a;
                y[i] = b;
                xx[i] = a * a;
                yy[i] = b * b;
                xy[i] = a * b;
            }

            // Gaussian-weighted local means of each value. Only the windows that are fully
            // inside the image are used, as in the reference code.
            int outWidth = width - WindowSize + 1;
            int outHeight = height - WindowSize + 1;
            double[] muX = Blur(x, width, height);
            double[] muY = Blur(y, width, height);
            double[] meanXX = Blur(xx, width, height);
            double[] meanYY = Blur(yy, width, height);
            double[] meanXY = Blur(xy, width, height);

            double total = 0;
            int outCount = outWidth * outHeight;
            for (int i = 0; i < outCount; i++)
            {
                double mx = muX[i];
                double my = muY[i];
                double varianceX = meanXX[i] - (mx * mx);
                double varianceY = meanYY[i] - (my * my);
                double covariance = meanXY[i] - (mx * my);

                total += ((2 * mx * my) + C1) * ((2 * covariance) + C2)
                    / (((mx * mx) + (my * my) + C1) * (varianceX + varianceY + C2));
            }

            double ssim = total / outCount;
            return Math.Max(0, Math.Min(1, ssim));
        }

        // A two-pass (horizontal, then vertical) Gaussian blur, which gives the same result as
        // the full 11x11 window with much less work. The output is (width - 10) x (height - 10).
        private static double[] Blur(double[] source, int width, int height)
        {
            int outWidth = width - WindowSize + 1;
            int outHeight = height - WindowSize + 1;

            var horizontal = new double[outWidth * height];
            for (int row = 0; row < height; row++)
            {
                int rowStart = row * width;
                for (int col = 0; col < outWidth; col++)
                {
                    double sum = 0;
                    for (int k = 0; k < WindowSize; k++)
                        sum += Kernel[k] * source[rowStart + col + k];
                    horizontal[(row * outWidth) + col] = sum;
                }
            }

            var result = new double[outWidth * outHeight];
            for (int row = 0; row < outHeight; row++)
            {
                for (int col = 0; col < outWidth; col++)
                {
                    double sum = 0;
                    for (int k = 0; k < WindowSize; k++)
                        sum += Kernel[k] * horizontal[((row + k) * outWidth) + col];
                    result[(row * outWidth) + col] = sum;
                }
            }
            return result;
        }

        private static double[] MakeGaussianKernel()
        {
            var kernel = new double[WindowSize];
            int center = WindowSize / 2;
            double sum = 0;
            for (int i = 0; i < WindowSize; i++)
            {
                double distance = i - center;
                kernel[i] = Math.Exp(-(distance * distance) / (2 * Sigma * Sigma));
                sum += kernel[i];
            }
            for (int i = 0; i < WindowSize; i++)
                kernel[i] /= sum;
            return kernel;
        }
    }
}
