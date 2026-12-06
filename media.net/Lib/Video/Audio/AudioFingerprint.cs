using System;

namespace DrMedia.Lib.Video.Audio
{
    /// <summary>
    /// A Chromaprint audio fingerprint: one 32-bit value for each short step of audio.
    /// </summary>
    /// <remarks>
    /// Chromaprint (https://acoustid.org/chromaprint) is the fingerprint library of the AcoustID
    /// project, which MusicBrainz uses to identify recordings. It mixes the audio to mono,
    /// resamples it to 11025 Hz, and records how the energy of each musical note changes with
    /// time. Each bit of a value is the result of one test on that pattern. Thus a fingerprint
    /// does not change much with volume, normalization, sample rate, or lossy compression,
    /// but different audio gives a completely different fingerprint.
    /// </remarks>
    public sealed class AudioFingerprint
    {
        /// <summary>
        /// The audio time between two values: 1365 samples at 11025 Hz
        /// (Chromaprint uses 4096-sample frames that overlap by two thirds).
        /// </summary>
        public const double SecondsPerItem = 1365.0 / 11025.0;

        /// <summary>Creates a fingerprint.</summary>
        public AudioFingerprint(uint[] items)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
        }

        /// <summary>The fingerprint values, in time order.</summary>
        public uint[] Items { get; }

        /// <summary>
        /// The fraction of items that are different from each other (0 to 1). Music and speech
        /// give values near 1. Silence gives one value again and again, thus a value near 0.
        /// Two samples of silence give identical fingerprints, but that does not prove that the
        /// files have the same audio.
        /// </summary>
        public double Variety => Items.Length == 0 ? 0 : (double)new System.Collections.Generic.HashSet<uint>(Items).Count / Items.Length;
    }
}
