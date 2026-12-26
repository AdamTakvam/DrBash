using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    // Ports lib/test.run.sh (the tests with shell functions use programs instead), and adds tests for FindCmd and Require.
    public class RunnerTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "drdotnet-run-" + Guid.NewGuid().ToString("N"));
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly StringWriter _err = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;
        private readonly Dictionary<string, string> _environment = new Dictionary<string, string> { ["HOME"] = "/home/u" };

        public RunnerTests()
        {
            Directory.CreateDirectory(_dir);
            _log = new Logger(_out, _err);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }

        private Runner NewRunner()
        {
            return new Runner(_log, new Config(_log, _environment));
        }

        private string MakeExecutable(string relativePath)
        {
            string path = Path.Combine(_dir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "#!/bin/sh\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return path;
        }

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

        // -------------------- Run --------------------

        [Fact]
        public void Run_PassesShellCharactersLiterally()
        {
            string output;
            int status = NewRunner().RunRead(RunMode.User, out output, "printf", "<%s>", "$HOME", "`id`", "a\"b", "c'd", "*");
            Assert.Equal(0, status);
            Assert.Equal("<$HOME><`id`><a\"b><c'd><*>", output);
        }

        [Fact]
        public void Run_DoesNotSplitArgumentsWithSpaces()
        {
            string output;
            NewRunner().RunRead(RunMode.User, out output, "printf", "<%s>", "--title=My Movie", "-x");
            Assert.Equal("<--title=My Movie><-x>", output);
        }

        [Fact]
        public void Run_GivesTheExitStatus()
        {
            Assert.Equal(1, NewRunner().Run(RunMode.User, "false"));
            Assert.Equal(0, NewRunner().Run(RunMode.User, "true"));
        }

        [Fact]
        public void Run_Quiet_KeepsTheExitStatusAndTheOutputThatIsRead()
        {
            _log.Quiet = true;
            Assert.Equal(1, NewRunner().Run(RunMode.User, "false"));
            string output;
            NewRunner().RunRead(RunMode.User, out output, "printf", "x");
            Assert.Equal("x", output);
        }

        [Fact]
        public void RunLine_UsesShellSyntax()
        {
            string file = Path.Combine(_dir, "line.txt");
            Assert.Equal(0, NewRunner().RunLine(RunMode.User, "printf a > " + file + "; printf '|b' >> " + file));
            Assert.Equal("a|b", File.ReadAllText(file));
        }

        [Fact]
        public void Run_Debug_WritesTheCommandAndDoesNotRunIt()
        {
            string file = Path.Combine(_dir, "not made");
            _log.LogEnableDebug();
            Assert.Equal(0, NewRunner().Run(RunMode.User, "touch", file));
            Assert.False(File.Exists(file));
            Assert.Contains("> " + Shell("type -P touch") + " '" + file + "' ", _err.ToString());
            Assert.Contains("Not executing", _err.ToString());
        }

        [Fact]
        public void Run_MissingCommand_Gives98()
        {
            Assert.Equal(98, NewRunner().Run(RunMode.User, "this-command-does-not-exist-anywhere"));
            Assert.Contains("Command not found: this-command-does-not-exist-anywhere", _err.ToString());
        }

        [Fact]
        public void Run_NoCommand_Gives99()
        {
            Assert.Equal(99, NewRunner().Run(RunMode.User, ""));
            Assert.Equal(99, NewRunner().RunLine(RunMode.User, ""));
        }

        [Fact]
        public void Run_RootWithoutSudo_RunsAsTheUser()
        {
            if (General.CanSudo())
                return;
            _log.LogEnableVerbose();
            Assert.Equal(0, NewRunner().Run(RunMode.Root, "true"));
            Assert.Contains("Root-level execution requested by program, but user doesn't have sudo permissions", _err.ToString());
            Assert.Contains("Executing command with user privileges", _out.ToString());
        }

        [Fact]
        public void RootEnvironment_HasTheSettingsAndNothingElse()
        {
            var environment = new Hashtable
            {
                ["DRB_LIB"] = "/a b/lib", ["HOME"] = "/home/u", ["LC_ALL"] = "C", ["SECRET_KEY"] = "secret", ["PATH"] = "/bin", ["HOMEPAGE"] = "x",
            };
            Assert.Equal(new[] { "DRB_LIB=/a b/lib", "HOME=/home/u", "LC_ALL=C" }, Runner.RootEnvironment(environment));
        }

        [Fact]
        public void Run_Root_PassesHomeThroughTheRealSudo()
        {
            // Only where sudo does not ask for a password (as in CI)
            if (!General.CanSudo() || Shell("sudo -n true 2>/dev/null && echo yes") != "yes")
                return;
            string home = Environment.GetEnvironmentVariable("HOME")!;
            string output;
            Assert.Equal(0, NewRunner().RunRead(RunMode.Root, out output, "bash", "-c", "echo \"$EUID $HOME $1\"", "x", "a  b"));
            Assert.Equal("0 " + home + " a  b\n", output);

            string file = Path.Combine(_dir, "line.txt");
            Assert.Equal(0, NewRunner().RunLine(RunMode.Root, "bash -c 'echo $EUID $HOME' > '" + file + "'"));
            Assert.Equal("0 " + home + "\n", File.ReadAllText(file));
        }

        // -------------------- FindCmd and CanRun --------------------

        [Fact]
        public void FindCmd_InThePath_GivesTheFullPath()
        {
            // sudo only searches its own secure_path, so a command in our PATH must come back as a full path.
            Runner runner = NewRunner();
            Assert.Equal(Shell("type -P ls"), runner.FindCmd("ls"));
            Assert.Equal(Shell("type -P ls"), runner.FindCmd("ls -l"));
            Assert.True(runner.CanRun("ls"));
        }

        [Fact]
        public void FindCmd_WithADirectory_MustBeThere()
        {
            Runner runner = NewRunner();
            Assert.Equal("/bin/sh", runner.FindCmd("/bin/sh"));
            Assert.Null(runner.FindCmd("/nope/ls"));
            Assert.False(runner.CanRun("/nope/ls"));
            Assert.False(runner.CanRun(""));
            Assert.False(runner.CanRun(null));
        }

        [Fact]
        public void FindCmd_LooksInTheDrBashDirectories()
        {
            string bin = MakeExecutable("bin/drb-test-bin");
            string src = MakeExecutable("src/media.shd/deep/drb-test-src");
            string lib = MakeExecutable("lib/drb-test-lib");
            string libSh = MakeExecutable("lib/drb-test-libsh.sh");
            _environment["DRB_BIN"] = Path.Combine(_dir, "bin");
            _environment["DRB_SRC"] = Path.Combine(_dir, "src");
            _environment["DRB_LIB"] = Path.Combine(_dir, "lib");
            Runner runner = NewRunner();

            Assert.Equal(bin, runner.FindCmd("drb-test-bin"));
            Assert.Equal(src, runner.FindCmd("drb-test-src"));
            Assert.Equal(lib, runner.FindCmd("drb-test-lib"));
            Assert.Equal(libSh, runner.FindCmd("drb-test-libsh"));
        }

        [Fact]
        public void FindCmd_UnsetDrBashVariables_AreSkipped()
        {
            MakeExecutable("bin/drb-test-bin");
            Assert.Null(NewRunner().FindCmd("drb-test-bin"));
        }

        [Fact]
        public void FindCmd_NotExecutable_IsNotFound()
        {
            string path = MakeExecutable("bin/drb-test-plain");
            File.SetUnixFileMode(path, UnixFileMode.UserRead);
            _environment["DRB_BIN"] = Path.Combine(_dir, "bin");
            Assert.Null(NewRunner().FindCmd("drb-test-plain"));
        }

        // -------------------- Require --------------------

        [Fact]
        public void Require_NoPackage_Gives99()
        {
            Assert.Equal(99, NewRunner().Require());
            Assert.Contains("No package name specified!", _err.ToString());
        }

        [Fact]
        public void Require_InstalledPackage_DoesNothing()
        {
            if (Shell("type -P apt").Length == 0)
                return;
            Assert.Equal(0, NewRunner().Require("coreutils"));
            Assert.Equal("", _out.ToString());
        }

        [Fact]
        public void Require_DieAndMissing_StopsWithStatus0()
        {
            if (Shell("type -P apt").Length == 0)
                return;
            RequireException e = Assert.Throws<RequireException>(() => NewRunner().Require("-die", "drb-no-such-package"));
            Assert.Equal(0, e.ExitCode);
            Assert.Equal("", _out.ToString());
        }
    }
}
