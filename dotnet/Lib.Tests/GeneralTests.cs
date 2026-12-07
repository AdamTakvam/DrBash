using System;
using System.Diagnostics;
using System.IO;
using DrDotNet.Lib;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    public class GeneralTests
    {
        private static string Shell(string command)
        {
            var start = new ProcessStartInfo("bash") { RedirectStandardOutput = true, UseShellExecute = false };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(command);
            using (Process process = Process.Start(start)!)
            {
                string output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                return output;
            }
        }

        [Fact]
        public void HasSudo_MatchesBash()
        {
            // The same check as HasSudo in lib/general.sh.
            string bash = Shell("g=\" $(id -nG) \"; [[ $g == *\" sudo \"* || $g == *\" root \"* ]] && echo yes || echo no");
            Assert.Equal(bash == "yes", General.HasSudo());
            Assert.Equal(General.HasSudo(), General.CanSudo());
        }

        [Fact]
        public void IsRoot_IsTheUserName()
        {
            Assert.Equal(Shell("whoami") == "root", General.IsRoot());
        }

        [Fact]
        public void IsRedirected_IsIsPiped()
        {
            Assert.Equal(General.IsPiped(), General.IsRedirected());
        }

        [Fact]
        public void IsInteractive_NeedsATerminalAndPS1()
        {
            if (General.IsPiped() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PS1")))
                Assert.False(General.IsInteractive());
        }

        [Fact]
        public void GetExecPath_IsTheProgramDirectory()
        {
            string? path = General.GetExecPath();
            Assert.NotNull(path);
            Assert.True(Directory.Exists(path));
            Assert.True(File.Exists(Path.Combine(path!, Path.GetFileName(Environment.ProcessPath!))));
        }
    }
}
