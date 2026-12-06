using System;
using DrMedia.Lib.Video.Audio;
using DrMedia.Lib.Video.Imaging;
using Xunit;
using DrMedia.Lib.Video;

namespace DrMedia.Lib.Tests.Video
{
    public class RationalTests
    {
        [Theory]
        [InlineData("30000/1001", 30000, 1001)]
        [InlineData("60/2", 30, 1)]
        [InlineData("16:9", 16, 9)]
        [InlineData("25", 25, 1)]
        public void TryParse_ReducesToLowestTerms(string text, long numerator, long denominator)
        {
            Assert.True(Rational.TryParse(text, out Rational value));
            Assert.Equal(numerator, value.Numerator);
            Assert.Equal(denominator, value.Denominator);
        }

        [Fact]
        public void ZeroDenominator_IsUnknown()
        {
            Assert.True(Rational.TryParse("0/0", out Rational value));
            Assert.False(value.IsPositive);
            Assert.True(double.IsNaN(value.ToDouble()));
        }

        [Fact]
        public void Equality_IsExact()
        {
            Assert.Equal(new Rational(60, 2), new Rational(30, 1));
            Assert.NotEqual(new Rational(30000, 1001), new Rational(30, 1));
        }
    }

    public class StructuralSimilarityTests
    {
        private static GrayImage RandomImage(int seed, int width = 64, int height = 48)
        {
            var random = new Random(seed);
            var pixels = new byte[width * height];
            random.NextBytes(pixels);
            return new GrayImage(width, height, pixels);
        }

        // A smooth image with edges, more like a real frame than random noise.
        private static GrayImage Pattern(int width = 64, int height = 48)
        {
            var pixels = new byte[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                    pixels[(y * width) + x] = (byte)(((x / 8) + (y / 8)) % 2 == 0 ? 40 + (x * 2) : 200 - y);
            }
            return new GrayImage(width, height, pixels);
        }

        [Fact]
        public void SameImage_ScoresOne()
        {
            GrayImage image = Pattern();
            Assert.Equal(1.0, StructuralSimilarity.Compare(image, image), 6);
        }

        [Fact]
        public void SmallNoise_ScoresHigh()
        {
            GrayImage image = Pattern();
            var random = new Random(1);
            var noisy = new byte[image.Pixels.Length];
            for (int i = 0; i < noisy.Length; i++)
                noisy[i] = (byte)Math.Max(0, Math.Min(255, image.Pixels[i] + random.Next(-3, 4)));

            double score = StructuralSimilarity.Compare(image, new GrayImage(image.Width, image.Height, noisy));

            Assert.InRange(score, 0.9, 1.0);
        }

        [Fact]
        public void BrightnessShift_ScoresHigherThanDifferentImage()
        {
            GrayImage image = Pattern();
            var brighter = new byte[image.Pixels.Length];
            for (int i = 0; i < brighter.Length; i++)
                brighter[i] = (byte)Math.Min(255, image.Pixels[i] + 10);

            double shifted = StructuralSimilarity.Compare(image, new GrayImage(image.Width, image.Height, brighter));
            double different = StructuralSimilarity.Compare(image, RandomImage(2));

            Assert.InRange(shifted, 0.9, 1.0);
            Assert.InRange(different, 0.0, 0.2);
        }

        [Fact]
        public void UnrelatedImages_ScoreLow()
        {
            Assert.InRange(StructuralSimilarity.Compare(RandomImage(1), RandomImage(2)), 0.0, 0.1);
        }

        [Fact]
        public void DifferentSizes_Throw()
        {
            Assert.Throws<ArgumentException>(() => StructuralSimilarity.Compare(RandomImage(1, 64, 48), RandomImage(1, 48, 64)));
        }

        [Theory]
        [InlineData(1280, 720, 426, 240)]
        [InlineData(1920, 1080, 480, 270)]
        [InlineData(320, 240, 320, 240)]
        [InlineData(720, 1280, 240, 426)]
        public void GetComparisonSize_ShorterSideNear256(int width, int height, int expectedWidth, int expectedHeight)
        {
            StructuralSimilarity.GetComparisonSize(width, height, out int w, out int h);
            Assert.Equal(expectedWidth, w);
            Assert.Equal(expectedHeight, h);
        }
    }

    public class FingerprintMatcherTests
    {
        private static uint[] RandomItems(int seed, int count)
        {
            var random = new Random(seed);
            var items = new uint[count];
            for (int i = 0; i < count; i++)
                items[i] = (uint)random.Next() ^ ((uint)random.Next() << 16);
            return items;
        }

        [Fact]
        public void FindsReferenceInsideCandidate()
        {
            uint[] reference = RandomItems(1, 60);
            var candidate = new uint[80];
            Array.Copy(RandomItems(2, 80), candidate, 80);
            Array.Copy(reference, 0, candidate, 12, 60);

            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(new AudioFingerprint(reference), new AudioFingerprint(candidate));

            Assert.NotNull(match);
            Assert.Equal(12, match!.OffsetItems);
            Assert.Equal(100, match.Score, 6);
            Assert.Equal(60, match.ComparedItems);
        }

        [Fact]
        public void SomeBitErrors_LowerTheScore()
        {
            uint[] reference = RandomItems(1, 60);
            var candidate = (uint[])reference.Clone();
            // Change 2 of 32 bits in each item: a bit error rate of 1/16.
            for (int i = 0; i < candidate.Length; i++)
                candidate[i] ^= 0x00010001u;

            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(new AudioFingerprint(reference), new AudioFingerprint(candidate));

            Assert.Equal(1.0 / 16, match!.BitErrorRate, 6);
            Assert.Equal(87.5, match.Score, 6);
        }

        [Fact]
        public void UnrelatedFingerprints_ScoreNearZero()
        {
            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(
                new AudioFingerprint(RandomItems(1, 60)), new AudioFingerprint(RandomItems(2, 80)));

            Assert.InRange(match!.Score, 0, 20);
        }

        [Fact]
        public void ReferenceStartingBeforeCandidate_GivesNegativeOffset()
        {
            uint[] reference = RandomItems(1, 60);
            var candidate = new uint[60];
            Array.Copy(reference, 5, candidate, 0, 55);
            Array.Copy(RandomItems(3, 5), 0, candidate, 55, 5);

            FingerprintMatch? match = FingerprintMatcher.FindBestMatch(new AudioFingerprint(reference), new AudioFingerprint(candidate));

            Assert.Equal(-5, match!.OffsetItems);
            Assert.Equal(100, match.Score, 6);
        }

        [Fact]
        public void EmptyFingerprint_GivesNull()
        {
            Assert.Null(FingerprintMatcher.FindBestMatch(new AudioFingerprint(new uint[0]), new AudioFingerprint(RandomItems(1, 10))));
        }

        [Fact]
        public void Variety_IsLowForRepeatedValues()
        {
            Assert.Equal(1.0 / 50, new AudioFingerprint(new uint[50]).Variety, 6);
            Assert.Equal(1.0, new AudioFingerprint(RandomItems(1, 50)).Variety, 6);
        }
    }

    public class ProbeParseTests
    {
        [Fact]
        public void Parse_SkipsCoverArt_ReadsMatroskaBitRateTagAndRotation()
        {
            const string json = @"{
              ""streams"": [
                { ""index"": 0, ""codec_type"": ""video"", ""codec_name"": ""mjpeg"", ""width"": 600, ""height"": 600,
                  ""disposition"": { ""attached_pic"": 1 } },
                { ""index"": 1, ""codec_type"": ""video"", ""codec_name"": ""h264"", ""width"": 1920, ""height"": 1080,
                  ""sample_aspect_ratio"": ""1:1"", ""r_frame_rate"": ""30000/1001"",
                  ""tags"": { ""BPS"": ""4500000"" },
                  ""side_data_list"": [ { ""side_data_type"": ""Display Matrix"", ""rotation"": -90 } ] },
                { ""index"": 2, ""codec_type"": ""audio"", ""codec_name"": ""aac"", ""sample_rate"": ""48000"", ""channels"": 2 }
              ],
              ""format"": { ""duration"": ""125.5"" }
            }";

            MediaInfo info = FfprobeMediaProber.Parse(json, "x.mkv", 1234);

            Assert.Equal(125.5, info.DurationSeconds);
            Assert.Equal(1234, info.SizeBytes);
            Assert.NotNull(info.Video);
            Assert.Equal(1, info.Video!.Index);
            Assert.Equal("h264", info.Video.CodecName);
            Assert.Equal(new Rational(30000, 1001), info.Video.FrameRate);
            Assert.Equal(4500000, info.Video.BitRate);
            Assert.Equal(270, info.Video.Rotation);
            Assert.Equal(1080, info.Video.FrameWidth);
            Assert.Equal(1920, info.Video.FrameHeight);
            Assert.Equal(1080.0 / 1920, info.Video.DisplayAspectRatio, 6);
            Assert.Equal(2, info.Audio!.Index);
            Assert.Equal(48000, info.Audio.SampleRate);
            Assert.Null(info.Audio.DurationSeconds);
        }

        [Fact]
        public void Parse_AnamorphicVideo_UsesSampleAspectRatio()
        {
            const string json = @"{
              ""streams"": [ { ""index"": 0, ""codec_type"": ""video"", ""codec_name"": ""mpeg2video"", ""width"": 720, ""height"": 480,
                               ""sample_aspect_ratio"": ""32:27"", ""r_frame_rate"": ""30000/1001"", ""bit_rate"": ""6000000"" } ],
              ""format"": { ""duration"": ""600"" }
            }";

            MediaInfo info = FfprobeMediaProber.Parse(json, "x.mpg", 1);

            Assert.Equal(16.0 / 9, info.Video!.DisplayAspectRatio, 6);
            Assert.Equal(6000000, info.Video.BitRate);
            Assert.Null(info.Audio);
        }

        [Fact]
        public void Parse_NoDuration_Throws()
        {
            Assert.Throws<MediaToolException>(() => FfprobeMediaProber.Parse(@"{ ""streams"": [], ""format"": {} }", "x", 1));
        }
    }
}
