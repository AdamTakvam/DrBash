using System;
using System.Collections.Generic;
using DrDotNet.Lib.Log;

namespace DrDotNet.Lib
{
    /// <summary>
    /// Writes a help screen in the standard format. Set the properties, then call <see cref="PrintHelp"/>. Port of lib/help.sh.
    /// </summary>
    /// <remarks>
    /// The Bash script uses global variables (APPNAME, HelpDescription, and so on). Here they are properties. A program
    /// with its own help screen does not use this class (findvideo.sh has its own PrintHelp).
    /// </remarks>
    public sealed class Help
    {
        /// <summary>The name of the program (mandatory). Bash: APPNAME.</summary>
        public string AppName { get; set; } = string.Empty;

        /// <summary>A short overview of what the program does (mandatory). Bash: HelpDescription.</summary>
        public string HelpDescription { get; set; } = string.Empty;

        /// <summary>What the user must know before the program is used. Bash: HelpContext (not written by PrintHelp in Bash either).</summary>
        public string HelpContext { get; set; } = string.Empty;

        /// <summary>
        /// The parameters on the Usage line (mandatory). Convention: [OPTIONAL] MANDATORY &lt;POSITIONAL&gt; literal. If it is empty, the
        /// Usage line is not written. Bash: HelpUsage.
        /// </summary>
        public string HelpUsage { get; set; } = string.Empty;

        /// <summary>More rows for the flags table: a tab, the flag, a tab, the description, a line break between rows. Bash: HelpFlags.</summary>
        public string HelpFlags { get; set; } = string.Empty;

        /// <summary>The parameter names and their descriptions. Bash: HelpParams.</summary>
        public IList<KeyValuePair<string, string>> HelpParams { get; } = new List<KeyValuePair<string, string>>();

        /// <summary>Writes the help screen. Bash: PrintHelp.</summary>
        /// <param name="log">The logger.</param>
        public void PrintHelp(Logger log)
        {
            if (log == null)
                throw new ArgumentNullException(nameof(log));

            if (HelpDescription.Length > 0)
                log.Log(HelpDescription + "\n");
            // Fixed bugs: Bash did not end the Usage line, so FLAGS: was written on the same line, and it did not write the
            // text of HelpUsage.
            if (HelpUsage.Length > 0)
                log.Log(Logger.Header("Usage:") + " " + AppName + " [Flags] " + HelpUsage);
            log.Log(Logger.Header("FLAGS:") + "\t(Optional)");
            log.LogTable(Logger.LogParamsHelp() + "\n  \t-h\tPrint this help screen." + (HelpFlags.Length > 0 ? "\n  " + HelpFlags : string.Empty));
            foreach (KeyValuePair<string, string> param in HelpParams)
            {
                // Fixed bug: Bash checked HelpParams as a plain variable, which is empty for an associative array, and then
                // wrote fixed sample text ("INPUT 1:", "Long description."). This writes each parameter.
                log.Log(Logger.Header(param.Key + ":") + " " + param.Value);
                log.Log();
            }
        }
    }
}
