using System;
using System.Numerics;

namespace DrMedia.Lib.Video.Audio
{
    /// <summary>The best alignment of two audio fingerprints.</summary>
    public sealed class FingerprintMatch
    {
        /// <summary>Creates a match result.</summary>
        public FingerprintMatch(double bitErrorRate, int offsetItems, int comparedItems)
        {
            BitErrorRate = bitErrorRate;
            OffsetItems = offsetItems;
            ComparedItems = comparedItems;
        }

        /// <summary>
        /// The fraction of fingerprint bits that are different at the best alignment.
        /// The same audio gives a low value. Unrelated audio gives approximately 0.5,
        /// because each bit then agrees by chance half of the time.
        /// </summary>
        public double BitErrorRate { get; }

        /// <summary>
        /// The similarity from 0 to 100. The value 0 is the result for unrelated audio
        /// (bit error rate 0.5 or more) and 100 is the result for identical fingerprints.
        /// </summary>
        public double Score => Math.Max(0, 1 - (2 * BitErrorRate)) * 100;

        /// <summary>
        /// The position in the candidate fingerprint where the reference fingerprint
        /// matches best, in fingerprint items. It is negative when the reference starts
        /// before the candidate.
        /// </summary>
        public int OffsetItems { get; }

        /// <summary><see cref="OffsetItems"/> in seconds.</summary>
        public double OffsetSeconds => OffsetItems * AudioFingerprint.SecondsPerItem;

        /// <summary>The number of fingerprint items compared at the best alignment.</summary>
        public int ComparedItems { get; }
    }

    /// <summary>
    /// Finds the alignment at which two fingerprints agree best, and how well they agree.
    /// </summary>
    /// <remarks>
    /// This is the comparison method of the AcoustID project: align the two value sequences,
    /// then count the bits that are different (the bit error rate). Two copies of a video do not
    /// start at exactly the same time (a few frames more or less at the start, or encoder delay),
    /// so this method tries each alignment in the search range and keeps the best one.
    /// </remarks>
    public static class FingerprintMatcher
    {
        /// <summary>The smallest overlap, as a fraction of the shorter fingerprint, that an alignment must have.</summary>
        private const double MinimumOverlap = 0.8;

        /// <summary>Finds the best alignment of a reference fingerprint in a candidate fingerprint.</summary>
        /// <param name="reference">The fingerprint of the sample to find.</param>
        /// <param name="candidate">The fingerprint to search. It is usually longer than the reference.</param>
        /// <returns>The best alignment, or null if a fingerprint is empty.</returns>
        public static FingerprintMatch? FindBestMatch(AudioFingerprint reference, AudioFingerprint candidate)
        {
            if (reference == null)
                throw new ArgumentNullException(nameof(reference));
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));

            uint[] a = reference.Items;
            uint[] b = candidate.Items;
            if (a.Length == 0 || b.Length == 0)
                return null;

            int minimumOverlap = Math.Max(1, (int)Math.Ceiling(Math.Min(a.Length, b.Length) * MinimumOverlap));

            FingerprintMatch? best = null;
            // offset = the index in b of a[0].
            for (int offset = minimumOverlap - a.Length; offset <= b.Length - minimumOverlap; offset++)
            {
                int start = Math.Max(0, -offset);
                int end = Math.Min(a.Length, b.Length - offset);
                int overlap = end - start;
                if (overlap < minimumOverlap)
                    continue;

                long differentBits = 0;
                for (int i = start; i < end; i++)
                    differentBits += BitOperations.PopCount(a[i] ^ b[i + offset]);

                double bitErrorRate = differentBits / (32.0 * overlap);
                if (best == null || bitErrorRate < best.BitErrorRate)
                    best = new FingerprintMatch(bitErrorRate, offset, overlap);
            }
            return best;
        }
    }
}
