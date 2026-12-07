using DrDotNet.Lib;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // The expected values come from lib/files.sh.
    public class FilesTests
    {
        [Theory]
        [InlineData(0, "0B")]
        [InlineData(500, "500B")]
        [InlineData(1024, "1024B")]
        [InlineData(1025, "1 KB")]
        [InlineData(1048576, "1024 KB")]
        [InlineData(1048577, "1 MB")]
        [InlineData(1073741825, "1 GB")]
        [InlineData(5000000000, "4 GB")]
        public void GetDisplayFileSize_MatchesBash(long size, string expected)
        {
            Assert.Equal(expected, Files.GetDisplayFileSize(size));
        }
    }
}
