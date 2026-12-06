using DrMedia.Lib.Tests;
using Xunit;
using DrMedia.Lib.Dedupe;

namespace DrMedia.Lib.Tests.Dedupe
{
    // The full comparison with the real ffmpeg and ffprobe programs, on synthetic clips.
    public class EndToEndTests : IClassFixture<TestClips>
    {
        private readonly TestClips _clips;
        private readonly DuplicateDetector _detector = new DuplicateDetector(new DedupeSettings());

        public EndToEndTests(TestClips clips)
        {
            _clips = clips;
        }

        [Fact]
        public void ReencodedCopy_IsDuplicate()
        {
            DedupeReport report = _detector.Compare(_clips.Original, _clips.Reencoded);

            Assert.True(report.IsDuplicate, report.ToString());
            Assert.InRange(report[CheckNames.Frames]!.Score!.Value, 90, 100);
            Assert.InRange(report[CheckNames.Audio]!.Score!.Value, 75, 100);
        }

        [Fact]
        public void NewSoundtrack_FramesMatchButAudioDoesNot()
        {
            DedupeReport report = _detector.Compare(_clips.Original, _clips.NewSoundtrack);

            Assert.False(report.IsDuplicate, report.ToString());
            Assert.Equal(CheckOutcome.Match, report[CheckNames.Frames]!.Outcome);
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Audio]!.Outcome);
        }

        [Fact]
        public void DifferentVideo_FramesDoNotMatch()
        {
            DedupeReport report = _detector.Compare(_clips.Original, _clips.OtherVideo);

            Assert.False(report.IsDuplicate, report.ToString());
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Frames]!.Outcome);
            Assert.InRange(report[CheckNames.Frames]!.Score!.Value, 0, 60);
        }

        [Fact]
        public void TwoSilentCopies_AreDuplicates()
        {
            string copy = System.IO.Path.Combine(_clips.Directory, "silent-copy.mp4");
            System.IO.File.Copy(_clips.Silent, copy, overwrite: true);

            DedupeReport report = _detector.Compare(_clips.Silent, copy);

            Assert.True(report.IsDuplicate, report.ToString());
            Assert.Equal(CheckOutcome.Match, report[CheckNames.Audio]!.Outcome);
        }

        [Fact]
        public void SilentCopy_IsNotDuplicate()
        {
            DedupeReport report = _detector.Compare(_clips.Silent, _clips.Original);

            Assert.False(report.IsDuplicate, report.ToString());
            Assert.Equal(CheckOutcome.NoMatch, report[CheckNames.Audio]!.Outcome);
        }
    }
}
