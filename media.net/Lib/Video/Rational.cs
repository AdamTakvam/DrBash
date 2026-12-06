using System;
using System.Globalization;

namespace DrMedia.Lib.Video
{
    /// <summary>
    /// A fraction such as a frame rate (30000/1001) or an aspect ratio (16:9), kept as
    /// whole numbers so that two values can be compared exactly.
    /// </summary>
    public readonly struct Rational : IEquatable<Rational>
    {
        /// <summary>Creates a fraction and reduces it to lowest terms.</summary>
        public Rational(long numerator, long denominator)
        {
            if (denominator == 0)
            {
                // ffprobe writes "0/0" when it does not know a value. Keep it as 0/0 (unknown).
                Numerator = 0;
                Denominator = 0;
                return;
            }
            if (denominator < 0)
            {
                numerator = -numerator;
                denominator = -denominator;
            }
            long gcd = Gcd(Math.Abs(numerator), denominator);
            Numerator = numerator / gcd;
            Denominator = denominator / gcd;
        }

        /// <summary>The numerator.</summary>
        public long Numerator { get; }

        /// <summary>The denominator. It is 0 when the value is unknown.</summary>
        public long Denominator { get; }

        /// <summary>True when the value is known and greater than zero.</summary>
        public bool IsPositive => Denominator != 0 && Numerator > 0;

        /// <summary>The value as a floating-point number, or NaN when it is unknown.</summary>
        public double ToDouble() => Denominator == 0 ? double.NaN : (double)Numerator / Denominator;

        /// <summary>Parses "30000/1001", "16:9", or "25".</summary>
        public static bool TryParse(string? text, out Rational value)
        {
            value = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            int separator = text.IndexOfAny(new[] { '/', ':' });
            string numeratorText = separator < 0 ? text : text.Substring(0, separator);
            string denominatorText = separator < 0 ? "1" : text.Substring(separator + 1);

            if (!long.TryParse(numeratorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long numerator) ||
                !long.TryParse(denominatorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long denominator))
                return false;

            value = new Rational(numerator, denominator);
            return true;
        }

        /// <inheritdoc />
        public bool Equals(Rational other) => Numerator == other.Numerator && Denominator == other.Denominator;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is Rational other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

        /// <summary>Exact equality.</summary>
        public static bool operator ==(Rational left, Rational right) => left.Equals(right);

        /// <summary>Exact inequality.</summary>
        public static bool operator !=(Rational left, Rational right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => Denominator == 1
            ? Numerator.ToString(CultureInfo.InvariantCulture)
            : string.Format(CultureInfo.InvariantCulture, "{0}/{1}", Numerator, Denominator);

        private static long Gcd(long a, long b)
        {
            while (b != 0)
            {
                long t = a % b;
                a = b;
                b = t;
            }
            return a == 0 ? 1 : a;
        }
    }
}
