using System;
using System.Diagnostics;
using System.IO;

namespace DrMedia.Tests.Shared
{
    /// <summary>
    /// Synthetic video clips made with ffmpeg (test patterns and generated tones), shared by the
    /// tests of one test class. The clips are deleted when the tests are complete.
    /// </summary>
    public sealed class TestClips : IDisposable
    {
        // Two different melodies of stepped notes. Smooth tone glides are not like music: lossy
        // encoders change their fingerprints more, and different glides look more alike.
        private const string Music1 = "aevalsrc=0.3*sin(2*PI*220*pow(2\\,mod(floor(t*3)*5\\,12)/12)*t)" +
            "+0.2*sin(2*PI*330*pow(2\\,mod(floor(t*2)*7\\,12)/12)*t)+0.1*sin(2*PI*110*pow(2\\,mod(floor(t*0.5)*3\\,12)/12)*t):s=44100:d=130";
        private const string Music2 = "aevalsrc=0.3*sin(2*PI*247*pow(2\\,mod(floor(t*4)*7\\,12)/12)*t)" +
            "+0.2*sin(2*PI*196*pow(2\\,mod(floor(t*1.5)*5\\,12)/12)*t)+0.1*sin(2*PI*131*pow(2\\,mod(floor(t*0.7)*2\\,12)/12)*t):s=44100:d=130";

        public TestClips()
        {
            Directory = Path.Combine(Path.GetTempPath(), "drmedia-tests-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);

            // 130 seconds of a moving test pattern with a melody.
            Ffmpeg("-f lavfi -i testsrc2=size=320x240:rate=30:duration=130 -f lavfi -i " + Music1 +
                " -c:v libx264 -preset veryfast -c:a aac -shortest", Original);

            // The same clip, smaller, encoded again at lower quality, with quieter audio at a lower sample rate.
            Ffmpeg("-i " + Quote(Original) + " -vf scale=240:180 -c:v libx264 -crf 26 -preset veryfast" +
                " -af volume=-6dB -ar 22050 -c:a libmp3lame", Reencoded);

            // The same video with a different sound track.
            Ffmpeg("-i " + Quote(Original) + " -f lavfi -i " + Music2 +
                " -map 0:v -map 1:a -c:v copy -c:a aac -shortest", NewSoundtrack);

            // A different video with the same sound track.
            Ffmpeg("-f lavfi -i mandelbrot=size=320x240:rate=30 -i " + Quote(Original) +
                " -map 0:v -map 1:a -t 130 -c:v libx264 -preset veryfast -crf 30 -c:a copy", OtherVideo);

            // The same video with silence.
            Ffmpeg("-i " + Quote(Original) + " -f lavfi -i anullsrc=r=44100:cl=stereo" +
                " -map 0:v -map 1:a -c:v copy -c:a aac -shortest", Silent);
        }

        public string Directory { get; }

        public string Original => Path.Combine(Directory, "original.mp4");
        public string Reencoded => Path.Combine(Directory, "reencoded.mkv");
        public string NewSoundtrack => Path.Combine(Directory, "new-soundtrack.mp4");
        public string OtherVideo => Path.Combine(Directory, "other-video.mp4");
        public string Silent => Path.Combine(Directory, "silent.mp4");

        public void Dispose()
        {
            try
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (IOException)
            {
                // Leave the files. They are in the temporary directory.
            }
        }

        private static string Quote(string path) => "\"" + path + "\"";

        private static void Ffmpeg(string arguments, string output)
        {
            var startInfo = new ProcessStartInfo("ffmpeg", "-v error -nostdin -y " + arguments + " " + Quote(output))
            {
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using Process process = Process.Start(startInfo)!;
            string errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException("ffmpeg could not make " + output + ": " + errors);
        }
    }
}
