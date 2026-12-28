using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DrDotNet.Lib.Log;

namespace DrDotNet.Lib
{
    /// <summary>The result of <see cref="Config.ConfigSet"/>. The numbers are the Bash return codes.</summary>
    public enum ConfigSetResult
    {
        /// <summary>The value was set (and saved, if it is not temporary).</summary>
        Set = 0,

        /// <summary>The name, or the value of a setting to save, is missing.</summary>
        Missing = 1,

        /// <summary>The configuration file cannot be read or written.</summary>
        FileError = 2,

        /// <summary>The setting does not exist. ConfigSet cannot make new settings.</summary>
        Unknown = 3,

        /// <summary>The setting is read-only (for example DRB_LIB). Set it in ~/.bashrc.</summary>
        ReadOnly = 4,
    }

    /// <summary>A configuration file that is necessary cannot be read.</summary>
    public sealed class ConfigException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public ConfigException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// The Dr. Bash configuration: the global settings in global.conf and the defaults. Port of lib/config.sh.
    /// </summary>
    /// <remarks>
    /// <para>The settings are shell variables. They start as the environment variables. Then each configuration file
    /// that is sourced sets the variables that it assigns, as when Bash sources the file. Thus a file wins over
    /// the environment. A setting that is not set, or that is empty, gives its default value.</para>
    /// <para>Other modules add their settings and their file with <see cref="AddConfigFile"/>
    /// (for example the media module, with media-scripts.conf).</para>
    /// </remarks>
    public sealed class Config
    {
        /// <summary>The Dr. Bash version. Bash: DRBASH_VERSION. Keep it the same as in lib/version.sh.</summary>
        public const string DrBashVersion = "0.7";

        private static readonly string[] ReadOnlySettings =
        {
            "DRB_DATA", "DRB_SRC", "DRB_LIB", "DRB_ENV", "DRB_BIN", "DRB_EDITION", "DRB_MEDIA_LIB",
        };

        private readonly Logger _log;
        private readonly Dictionary<string, string> _variables = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<KeyValuePair<string, string>> _files = new List<KeyValuePair<string, string>>();

        /// <summary>Creates the configuration from shell variables, without a configuration file.</summary>
        /// <param name="log">The logger for the messages.</param>
        /// <param name="environment">The variables at the start (normally the environment variables). HOME gives the defaults.</param>
        public Config(Logger log, IReadOnlyDictionary<string, string> environment)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
            if (environment == null)
                throw new ArgumentNullException(nameof(environment));
            foreach (KeyValuePair<string, string> variable in environment)
                _variables[variable.Key] = variable.Value;

            string home = Variable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _defaults["DRB_DATA"] = home + "/.config/DrBash";
            _defaults["DRB_SRC"] = "/usr/local";
            _defaults["DRB_LIB"] = "/usr/local/lib";
            _defaults["DRB_ENV"] = "/usr/local/env";
            _defaults["DRB_BIN"] = "/usr/local/bin";
            _defaults["DRB_LOG_COLOR"] = "true";
            _defaults["DRB_LOG_TIMESTAMPS"] = "true";
            _defaults["DRB_LOG_LABELS"] = "true";
        }

        /// <summary>
        /// Creates the configuration from the environment variables and sources global.conf, as lib/config.sh does when it is loaded.
        /// </summary>
        /// <param name="log">The logger for the messages.</param>
        /// <exception cref="ConfigException">global.conf cannot be read. The Bash script exits with status 1.</exception>
        public static Config Load(Logger log)
        {
            var environment = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
                environment[(string)variable.Key] = (string?)variable.Value ?? string.Empty;

            var config = new Config(log, environment);
            config.SourceConfigFile();
            return config;
        }

        /// <summary>The path of global.conf, after <see cref="SourceConfigFile"/>. Bash: GlobalConfigFile.</summary>
        public string GlobalConfigFile { get; private set; } = string.Empty;

        /// <summary>The user configuration directory. Bash: ConfigGet_DATA.</summary>
        public string Data => ConfigGet("DATA");

        /// <summary>The main Dr. Bash installation directory. Bash: ConfigGet_SRC.</summary>
        public string Src => ConfigGet("SRC");

        /// <summary>The Dr. Bash library directory. Bash: ConfigGet_LIB.</summary>
        public string Lib => ConfigGet("LIB");

        /// <summary>The Dr. Bash environment directory. Bash: ConfigGet_ENV.</summary>
        public string Env => ConfigGet("ENV");

        /// <summary>The Dr. Bash programs directory. Bash: ConfigGet_BIN.</summary>
        public string Bin => ConfigGet("BIN");

        /// <summary>Colored text in logs (future). Null if the value is not a boolean. Bash: ConfigGetBool_LOG_COLOR.</summary>
        public bool? LogColor => ConfigEvalBool(ConfigGet("LOG_COLOR"));

        /// <summary>Timestamps in logs (future). Null if the value is not a boolean. Bash: ConfigGetBool_LOG_TIMESTAMPS.</summary>
        public bool? LogTimestamps => ConfigEvalBool(ConfigGet("LOG_TIMESTAMPS"));

        /// <summary>The log level in each message (future). Null if the value is not a boolean. Bash: ConfigGetBool_LOG_LABELS.</summary>
        public bool? LogLabels => ConfigEvalBool(ConfigGet("LOG_LABELS"));

        /// <summary>The version text, for example "Dr. Bash 0.7 (Full)". Bash: GetDrBashVersion.</summary>
        public string GetDrBashVersion()
        {
            return "Dr. Bash " + DrBashVersion + " (" + GetDrBashEdition() + ")";
        }

        /// <summary>DRB_EDITION, or else Full if the media module is installed, or else Lite. Bash: GetDrBashEdition.</summary>
        public string GetDrBashEdition()
        {
            string edition = Variable("DRB_EDITION") ?? string.Empty;
            if (edition.Length > 0)
                return edition;
            return GetDrBashModules().Length > 0 ? "Full" : "Lite";
        }

        /// <summary>"media" if the media module is installed in <see cref="Src"/>, or else an empty string. Bash: GetDrBashModules.</summary>
        public string GetDrBashModules()
        {
            return Directory.Exists(Path.Combine(Src, "media.shd")) ? "media" : string.Empty;
        }

        /// <summary>
        /// Sources global.conf in <see cref="Data"/>. Bash: SourceConfigFile.
        /// </summary>
        /// <exception cref="ConfigException">The file cannot be read. The error is also logged.</exception>
        public void SourceConfigFile()
        {
            GlobalConfigFile = Path.Combine(Data, "global.conf");
            AddConfigFile("DRB_LOG", GlobalConfigFile, new Dictionary<string, string>());
            if (!CanRead(GlobalConfigFile))
            {
                string message = "FATAL: Configuration file does not exist or is not readable: " + GlobalConfigFile + "\n" +
                    "Note: The location of the configuration file can be controlled via the DRB_DATA environment variable.";
                _log.LogError(message);
                throw new ConfigException(message);
            }
            Source(GlobalConfigFile);
        }

        /// <summary>
        /// Sets the variables that a file assigns, as when Bash sources it. A line that is not an assignment is logged as an error and skipped.
        /// </summary>
        /// <param name="path">The file.</param>
        public void Source(string path)
        {
            var errors = new List<string>();
            foreach (KeyValuePair<string, string> assignment in ShellSyntax.ParseAssignments(File.ReadAllText(path), Variable, errors))
                _variables[assignment.Key] = assignment.Value;
            foreach (string error in errors)
                _log.LogError(path + ": " + error);
        }

        /// <summary>
        /// Adds the settings of a module: the file that stores the settings whose names start with a prefix, and their defaults.
        /// In Bash, the media module defines MediaConfigFile and its _MEDIA_*_DEF defaults.
        /// </summary>
        /// <param name="prefix">The start of the setting names, for example DRB_MEDIA.</param>
        /// <param name="file">The file that stores the settings.</param>
        /// <param name="defaults">The default values, by full setting name (DRB_MEDIA_REPO).</param>
        public void AddConfigFile(string prefix, string file, IReadOnlyDictionary<string, string> defaults)
        {
            if (defaults == null)
                throw new ArgumentNullException(nameof(defaults));
            _files.RemoveAll(entry => entry.Key == prefix);
            _files.Add(new KeyValuePair<string, string>(prefix, file));
            foreach (KeyValuePair<string, string> setting in defaults)
                _defaults[setting.Key] = setting.Value;
        }

        /// <summary>The value of a shell variable, or null if it is not set.</summary>
        /// <param name="name">The full variable name (DRB_MEDIA_REPO, HOME).</param>
        public string? Variable(string name)
        {
            return _variables.TryGetValue(name, out string? value) ? value : null;
        }

        /// <summary>Tells if a shell variable is set (it can be empty). Bash: VariableExists.</summary>
        /// <param name="name">The full variable name.</param>
        public bool VariableExists(string? name)
        {
            return !string.IsNullOrEmpty(name) && _variables.ContainsKey(name);
        }

        /// <summary>
        /// Validates a variable by the type in the variable NAME_TYPE: bool, params, abs_path, rel_path, path, string,
        /// or @REGEX (a regular expression). Without NAME_TYPE, the type is string. Bash: _ValidateConfigValue.
        /// </summary>
        /// <param name="name">The full variable name.</param>
        /// <returns>True if the variable is set and its value is of its type.</returns>
        public bool ValidateConfigValue(string name)
        {
            if (!VariableExists(name))
                return false;
            string value = _variables[name];
            string type = Variable(name + "_TYPE") ?? "string";

            _log.LogDebug("Validating config variable: " + name);
            bool valid;
            if (type.StartsWith("@", StringComparison.Ordinal))
            {
                _log.LogDebug("Validating config value " + value + " using custom regex: " + type.Substring(1));
                valid = MatchesErePattern(value, type.Substring(1));
            }
            else
            {
                switch (type)
                {
                    case "bool":
                        _log.LogDebug("Validating config value " + value + " as bool");
                        valid = ExtendedRegex.IsMatch(value, "^([01]|true|false|yes|no)$", ignoreCase: true);
                        break;
                    case "params":
                        _log.LogDebug("Validating config value " + value + " as params[]");
                        valid = ExtendedRegex.IsMatch(value, "([[:alnum:] .-]+)");
                        break;
                    case "abs_path":
                        _log.LogDebug("Validating config value " + value + " as absolute path");
                        valid = value.StartsWith("/", StringComparison.Ordinal);
                        break;
                    case "rel_path":
                        _log.LogDebug("Validating config value " + value + " as relative path");
                        valid = value.Length > 0 && !value.StartsWith("/", StringComparison.Ordinal);
                        break;
                    case "path":
                        _log.LogDebug("Validating config value " + value + " as path");
                        valid = value.Length > 0;
                        break;
                    case "":
                    case "string":
                        _log.LogDebug("Validating config value " + value + " as string");
                        return true;
                    default:
                        _log.LogError("Unrecognized config type: " + type + ". Failing validation.");
                        return false;
                }
            }

            if (!valid)
                _log.LogError("Validation of config variable " + name + " failed!");
            return valid;
        }

        /// <summary>Reads a boolean value (any case): true, yes or 1, or false, no or 0. Bash: ConfigEvalBool.</summary>
        /// <param name="value">The value.</param>
        /// <returns>True, false, or null for any other value (Bash: return code 2).</returns>
        public static bool? ConfigEvalBool(string? value)
        {
            switch ((value ?? string.Empty).ToLowerInvariant())
            {
                case "true":
                case "yes":
                case "1":
                    return true;
                case "false":
                case "no":
                case "0":
                    return false;
                default:
                    return null;
            }
        }

        /// <summary>
        /// The value of a setting, or its default if it is not set or empty. Bash: ConfigGet.
        /// </summary>
        /// <param name="name">The setting name, with or without the DRB_ prefix.</param>
        /// <returns>The value, the default, or an empty string.</returns>
        public string ConfigGet(string? name)
        {
            if (string.IsNullOrEmpty(name))
                return string.Empty;
            string fullName = FullName(name);
            string value = Variable(fullName) ?? string.Empty;
            if (value.Length > 0)
                return value;
            return _defaults.TryGetValue(fullName, out string? defaultValue) ? defaultValue : string.Empty;
        }

        /// <summary>
        /// Sets a setting, and saves it in its configuration file unless <paramref name="temporary"/> is true. Bash: ConfigSet.
        /// The value is not validated. A setting with a default that is not in the file yet is added to the file.
        /// When the file changes, a copy of the old file is kept as FILE.bak.
        /// </summary>
        /// <param name="name">The setting name, with or without the DRB_ prefix.</param>
        /// <param name="value">The new value. Only a temporary value can be empty.</param>
        /// <param name="temporary">True to set the value only for this program (Bash: TEMP).</param>
        public ConfigSetResult ConfigSet(string? name, string? value, bool temporary = false)
        {
            // Bash checks its second argument: the name if the value is temporary, or else the value.
            if (name == null || value == null || (temporary ? name.Length == 0 : value.Length == 0))
                return ConfigSetResult.Missing;

            string fullName = FullName(name);
            string? file = null;
            bool inFile = false;
            string[] lines = new string[0];
            // The installer writes "export NAME=value"
            var assignment = new Regex(@"^\s*(?:export\s+)?(?=" + Regex.Escape(fullName) + "=)", RegexOptions.CultureInvariant);
            if (!temporary)
            {
                ConfigSetResult found = GetConfigFile(fullName, out file);
                if (found != ConfigSetResult.Set)
                    return found;
                if (!CanRead(file!) || !CanWrite(file!))
                    return ConfigSetResult.FileError;

                lines = File.ReadAllText(file!).Split('\n');
                inFile = Array.Exists(lines, assignment.IsMatch);
                if (!inFile && !_defaults.ContainsKey(fullName))
                    return ConfigSetResult.Unknown;
            }

            string? oldValue = Variable(fullName);
            _variables[fullName] = value;
            if (temporary || (inFile && oldValue == value))
                return ConfigSetResult.Set;

            string newLine = fullName + "=" + ShellSyntax.Quote(value);
            try
            {
                if (inFile)
                {
                    File.Copy(file!, file + ".bak", overwrite: true);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        Match prefix = assignment.Match(lines[i]);
                        if (prefix.Success)
                            lines[i] = prefix.Value + newLine;
                    }
                    File.WriteAllText(file!, string.Join("\n", lines));
                }
                else
                {
                    string text = File.ReadAllText(file!);
                    var append = new StringBuilder();
                    if (text.Length > 0 && !text.EndsWith("\n", StringComparison.Ordinal))
                        append.Append('\n');
                    append.Append(newLine).Append('\n');
                    File.AppendAllText(file!, append.ToString());
                }
            }
            catch (IOException)
            {
                return ConfigSetResult.FileError;
            }
            catch (UnauthorizedAccessException)
            {
                return ConfigSetResult.FileError;
            }
            return ConfigSetResult.Set;
        }

        /// <summary>
        /// Finds the configuration file of a setting. Bash: _GetConfigFile.
        /// </summary>
        /// <param name="fullName">The full setting name.</param>
        /// <param name="file">The file, if the result is <see cref="ConfigSetResult.Set"/>.</param>
        /// <returns>Set if the file is known, ReadOnly for a top-level setting (Bash: 2), or Unknown (Bash: 1 and 3).</returns>
        internal ConfigSetResult GetConfigFile(string fullName, out string? file)
        {
            file = null;
            if (Array.IndexOf(ReadOnlySettings, fullName) >= 0)
                return ConfigSetResult.ReadOnly;
            foreach (KeyValuePair<string, string> entry in _files)
            {
                if (fullName.StartsWith(entry.Key, StringComparison.Ordinal))
                {
                    file = entry.Value;
                    return ConfigSetResult.Set;
                }
            }
            return ConfigSetResult.Unknown;
        }

        /// <summary>Tells if a file exists and can be opened for reading (Bash: [ -r FILE ] on a file).</summary>
        /// <param name="path">The file.</param>
        public static bool CanRead(string path)
        {
            if (!File.Exists(path))
                return false;
            try
            {
                using (File.OpenRead(path))
                    return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool CanWrite(string path)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Write))
                    return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        // Bash: grep -qE, which fails (and the value is not valid) if the pattern is not valid.
        private bool MatchesErePattern(string value, string pattern)
        {
            try
            {
                return ExtendedRegex.IsMatch(value, pattern);
            }
            catch (ArgumentException ex)
            {
                _log.LogError("Invalid regular expression: " + pattern + " (" + ex.Message + ")");
                return false;
            }
        }

        private static string FullName(string name)
        {
            return name.StartsWith("DRB_", StringComparison.Ordinal) ? name : "DRB_" + name;
        }
    }
}
