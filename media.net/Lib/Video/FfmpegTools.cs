using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace DrMedia.Lib.Video
{
    /// <summary>Where to find the FFmpeg programs, and how long one call can run.</summary>
    public sealed class FfmpegTools
    {
        /// <summary>The ffmpeg program. A bare name is found through PATH.</summary>
        public string FfmpegPath { get; set; } = "ffmpeg";

        /// <summary>The ffprobe program. A bare name is found through PATH.</summary>
        public string FfprobePath { get; set; } = "ffprobe";

        /// <summary>The maximum time for one call to ffmpeg or ffprobe, in seconds.</summary>
        public int TimeoutSeconds { get; set; } = 300;
    }

    /// <summary>An FFmpeg program failed, or it did not supply the expected data.</summary>
    public sealed class MediaToolException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public MediaToolException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    /// <summary>Runs an FFmpeg program and collects its binary output.</summary>
    internal static class ToolRunner
    {
        public static byte[] Run(string program, IEnumerable<string> arguments, int timeoutSeconds)
        {
            var startInfo = new ProcessStartInfo(program)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
            };
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = new Process { StartInfo = startInfo };
            try
            {
                process.Start();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new MediaToolException($"Cannot start '{program}': {ex.Message}", ex);
            }
            process.StandardInput.Close();

            // Read both streams at the same time. If one pipe fills while we wait on the
            // other, the program stops and the call never ends.
            using var output = new MemoryStream();
            Task copyOutput = process.StandardOutput.BaseStream.CopyToAsync(output);
            Task<string> readErrors = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutSeconds * 1000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process stopped after the timeout but before the kill.
                }
                throw new MediaToolException($"'{program}' did not finish in {timeoutSeconds} seconds.");
            }

            Task.WaitAll(copyOutput, readErrors);
            if (process.ExitCode != 0)
            {
                string errors = readErrors.Result.Trim();
                throw new MediaToolException($"'{program}' failed with exit code {process.ExitCode}: {errors}");
            }
            return output.ToArray();
        }
    }
}
