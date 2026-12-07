using System.Collections.Generic;
using System.IO;
using DrDotNet.Lib;
using DrDotNet.Lib.Log;
using Xunit;

namespace DrDotNet.Lib.Tests
{
    public class HelpTests
    {
        private readonly StringWriter _out = new StringWriter { NewLine = "\n" };
        private readonly Logger _log;

        public HelpTests()
        {
            _log = new Logger(_out, new StringWriter());
        }

        private static string White(string text)
        {
            return Logger.Header(text);
        }

        [Fact]
        public void PrintHelp_NothingSet_GivesTheFlags()
        {
            new Help().PrintHelp(_log);
            Assert.Equal(
                White("FLAGS:") + "\t(Optional)\n" +
                "    -v   Verbose output\n" +
                "    -vv  Debug mode (implies -v)\n" +
                "    -q   Quiet: Suppresses all output (overrides -v and -vv)\n" +
                "    -h   Print this help screen.\n",
                _out.ToString());
        }

        [Fact]
        public void PrintHelp_AllSet()
        {
            var help = new Help
            {
                AppName = "demo",
                HelpDescription = "Does a demo.",
                HelpUsage = "<FILE>",
                HelpFlags = "\t-x\tExtra.",
            };
            help.HelpParams.Add(new KeyValuePair<string, string>("FILE", "The file to show."));

            help.PrintHelp(_log);

            Assert.Equal(
                "Does a demo.\n\n" +
                White("Usage:") + " demo [Flags] <FILE>\n" +
                White("FLAGS:") + "\t(Optional)\n" +
                "    -v   Verbose output\n" +
                "    -vv  Debug mode (implies -v)\n" +
                "    -q   Quiet: Suppresses all output (overrides -v and -vv)\n" +
                "    -h   Print this help screen.\n" +
                "    -x   Extra.\n" +
                White("FILE:") + " The file to show.\n\n",
                _out.ToString());
        }
    }
}
