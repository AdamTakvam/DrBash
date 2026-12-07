using System.Globalization;

namespace DrDotNet.Lib
{
    /// <summary>File helpers. Port of lib/files.sh.</summary>
    public static class Files
    {
        /// <summary>
        /// Gives a file size for display: whole GB, MB or KB (rounded down), or bytes. A size must be more than 1024 of a
        /// unit to use it, so 1024 gives "1024B". Bash: GetDisplayFileSize.
        /// </summary>
        /// <param name="size">The size in bytes.</param>
        /// <returns>For example "3 GB", "12 MB", "1 KB" or "500B".</returns>
        public static string GetDisplayFileSize(long size)
        {
            const long kb = 1024;
            const long mb = kb * 1024;
            const long gb = mb * 1024;

            if (size > gb)
                return (size / gb).ToString(CultureInfo.InvariantCulture) + " GB";
            if (size > mb)
                return (size / mb).ToString(CultureInfo.InvariantCulture) + " MB";
            if (size > kb)
                return (size / kb).ToString(CultureInfo.InvariantCulture) + " KB";
            return size.ToString(CultureInfo.InvariantCulture) + "B";
        }
    }
}
