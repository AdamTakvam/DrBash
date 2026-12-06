using System;
using System.IO;
using Xunit;
using DrMedia.Lib.Dedupe;

namespace DrMedia.Lib.Tests.Dedupe
{
    public class DedupeSettingsTests : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "drmedia-settings-" + Guid.NewGuid().ToString("N") + ".json");

        public void Dispose() => File.Delete(_path);

        private DedupeSettings Load(string json)
        {
            File.WriteAllText(_path, json);
            return DedupeSettings.Load(_path);
        }

        [Fact]
        public void Defaults_AreTheSpecifiedValues()
        {
            var settings = new DedupeSettings();

            Assert.False(settings.Prechecks.Size.Enabled);
            Assert.True(settings.Prechecks.Runtime.Enabled);
            Assert.Equal(2, settings.Prechecks.Runtime.ToleranceSeconds);
            Assert.True(settings.Prechecks.FrameRate.Enabled);
            Assert.True(settings.Prechecks.AspectRatio.Enabled);
            Assert.False(settings.Prechecks.VideoCodec.Enabled);
            Assert.False(settings.Prechecks.Bitrate.Enabled);
            Assert.Equal(90, settings.Frames.MatchThreshold);
            Assert.Equal(70, settings.Audio.MatchThreshold);
        }

        [Fact]
        public void PartialSection_KeepsOtherDefaults()
        {
            DedupeSettings settings = Load(@"{ ""Prechecks"": { ""Size"": { ""Enabled"": true } } }");

            Assert.True(settings.Prechecks.Size.Enabled);
            Assert.Equal(1048576, settings.Prechecks.Size.ToleranceBytes);
            Assert.True(settings.Prechecks.Runtime.Enabled);
            Assert.Equal(90, settings.Frames.MatchThreshold);
        }

        [Fact]
        public void CommentsAndTrailingCommas_ArePermitted()
        {
            DedupeSettings settings = Load("// comment\n{ \"Frames\": { \"MatchThreshold\": 80, }, /* x */ }");

            Assert.Equal(80, settings.Frames.MatchThreshold);
        }

        [Fact]
        public void UnknownName_Fails()
        {
            Assert.Throws<SettingsException>(() => Load(@"{ ""Prechecks"": { ""Size"": { ""Enabeld"": true } } }"));
        }

        [Theory]
        [InlineData(@"{ ""Frames"": { ""MatchThreshold"": 101 } }")]
        [InlineData(@"{ ""Audio"": { ""MatchThreshold"": -1 } }")]
        [InlineData(@"{ ""Prechecks"": { ""Runtime"": { ""ToleranceSeconds"": -2 } } }")]
        [InlineData(@"{ ""Prechecks"": null }")]
        [InlineData(@"{ ""Tools"": { ""FfmpegPath"": """" } }")]
        [InlineData(@"not json")]
        public void InvalidValue_Fails(string json)
        {
            Assert.Throws<SettingsException>(() => Load(json));
        }

        [Fact]
        public void MissingFile_Fails()
        {
            Assert.Throws<SettingsException>(() => DedupeSettings.Load("/nonexistent/appsettings.json"));
        }

        [Fact]
        public void ShippedSettingsFile_IsValidAndEqualsDefaults()
        {
            string shipped = Path.Combine(AppContext.BaseDirectory, "appsettings.json");

            DedupeSettings settings = DedupeSettings.Load(shipped);
            var defaults = new DedupeSettings();

            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(defaults), System.Text.Json.JsonSerializer.Serialize(settings));
        }
    }
}
