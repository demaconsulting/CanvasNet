using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Tool;

/// <summary>
///     Context class that handles command-line arguments and program output.
/// </summary>
/// <remarks>
///     The command line is split into the global options (honored in any position), the command name
///     (the first token that is not an option or an option value), and the command arguments (every
///     other token, in their original order, which the selected command parses itself).
/// </remarks>
internal sealed class Context : IDisposable
{
    /// <summary>
    ///     The most notes, and the most echo lines, <see cref="WriteDiagnostics"/> writes before it counts the rest.
    /// </summary>
    internal const int MaxReportedLines = 20;

    /// <summary>
    ///     Log file stream writer (if logging is enabled).
    /// </summary>
    private StreamWriter? _logWriter;

    /// <summary>
    ///     Indicates whether errors have been reported.
    /// </summary>
    private bool _hasErrors;

    /// <summary>
    ///     Gets a value indicating whether the version flag was specified.
    /// </summary>
    public bool Version { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the help flag was specified.
    /// </summary>
    public bool Help { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the silent flag was specified.
    /// </summary>
    public bool Silent { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the validate flag was specified.
    /// </summary>
    public bool Validate { get; private init; }

    /// <summary>
    ///     Gets a value indicating whether the JSON flag was specified.
    /// </summary>
    /// <remarks>
    ///     A command that supports machine-readable output writes its result as one JSON document (see
    ///     <see cref="ResultWriter"/>) instead of text when this is <see langword="true"/>.
    /// </remarks>
    public bool Json { get; private init; }

    /// <summary>
    ///     Gets the validation results file path.
    /// </summary>
    public string? ResultsFile { get; private init; }

    /// <summary>
    ///     Gets the heading depth for markdown output (default is 1).
    /// </summary>
    public int HeadingDepth { get; private init; } = 1;

    /// <summary>
    ///     Gets the command name: the first command-line token that is neither an option nor an option
    ///     value, or <see langword="null"/> when the command line has none.
    /// </summary>
    public string? Command { get; private init; }

    /// <summary>
    ///     Gets the command arguments: every command-line token after the command name except the global
    ///     options and their values, in their original order.
    /// </summary>
    public IReadOnlyList<string> CommandArguments { get; private init; } = [];

    /// <summary>
    ///     Gets the proposed exit code for the application (0 for success, 1 for errors).
    /// </summary>
    public int ExitCode => _hasErrors ? 1 : 0;

    /// <summary>
    ///     Private constructor - use Create factory method instead.
    /// </summary>
    private Context()
    {
    }

    /// <summary>
    ///     Creates a Context instance from command-line arguments.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>A new Context instance.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when a global option is malformed, or when an unknown option appears before the command name.
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when the specified log file cannot be opened.</exception>
    public static Context Create(string[] args)
    {
        // Validate input
        ArgumentNullException.ThrowIfNull(args);

        var parser = new ArgumentParser();
        parser.ParseArguments(args);

        var result = new Context
        {
            Version = parser.Version,
            Help = parser.Help,
            Silent = parser.Silent,
            Validate = parser.Validate,
            Json = parser.Json,
            ResultsFile = parser.ResultsFile,
            HeadingDepth = parser.HeadingDepth,
            Command = parser.Command,
            CommandArguments = parser.CommandArguments
        };

        // Open log file if specified
        if (parser.LogFile != null)
        {
            result.OpenLogFile(parser.LogFile);
        }

        return result;
    }

    /// <summary>
    ///     Opens the log file for writing
    /// </summary>
    /// <param name="logFile">Log file path</param>
    /// <remarks>
    ///     The folder of the log file is created when it does not exist, and an existing log file is replaced when it is
    ///     opened (FileScope's <c>CreateOrReplace</c>: a crash-safe replacement that never writes through a link).
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the folder cannot be created or the file cannot be opened.
    /// </exception>
    private void OpenLogFile(string logFile)
    {
        try
        {
            // Create the log file (and the folder of the log file when it does not exist) through FileScope, replacing a
            // file that is there; open with AutoFlush enabled so log entries are immediately written to disk even if the
            // application terminates unexpectedly before Dispose is called
            using var scope = Scope.Trusted();
            _logWriter = new StreamWriter(scope.CreateOrReplace(logFile)) { AutoFlush = true };
        }
        // Generic catch is justified here to wrap any file system exception with context.
        // Expected exceptions include IOException, UnauthorizedAccessException, ArgumentException,
        // NotSupportedException, and other file system-related exceptions.
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to open log file '{logFile}': {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     Helper class for parsing command-line arguments
    /// </summary>
    private sealed class ArgumentParser
    {
        /// <summary>
        ///     Every global option name the parser accepts; keep in step with <see cref="ParseArgument"/>.
        /// </summary>
        /// <remarks>
        ///     An option that takes a value must not swallow another global option of the tool as that value (for example
        ///     <c>--log --silent</c>), so the next token is checked against this exact list. Other values that start
        ///     with <c>-</c> are still accepted.
        /// </remarks>
        private static readonly HashSet<string> KnownOptions =
        [
            with(StringComparer.Ordinal),
            "-v", "--version",
            "-?", "-h", "--help",
            "--silent",
            "--validate",
            "--json",
            "--log",
            "--results", "--result",
            "--depth"
        ];

        /// <summary>
        ///     The command arguments collected while parsing.
        /// </summary>
        private readonly List<string> _commandArguments = [];

        /// <summary>
        ///     The first global option removed in front of each command argument, by the index of that argument.
        /// </summary>
        private readonly Dictionary<int, string> _globalsBefore = [];

        /// <summary>
        ///     The canonical names of the global options that take a value and have been given.
        /// </summary>
        private readonly HashSet<string> _valueOptionsSeen = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     Gets a value indicating whether the version flag was specified.
        /// </summary>
        public bool Version { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the help flag was specified.
        /// </summary>
        public bool Help { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the silent flag was specified.
        /// </summary>
        public bool Silent { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the validate flag was specified.
        /// </summary>
        public bool Validate { get; private set; }

        /// <summary>
        ///     Gets a value indicating whether the JSON flag was specified.
        /// </summary>
        public bool Json { get; private set; }

        /// <summary>
        ///     Gets the log file path.
        /// </summary>
        public string? LogFile { get; private set; }

        /// <summary>
        ///     Gets the validation results file path.
        /// </summary>
        public string? ResultsFile { get; private set; }

        /// <summary>
        ///     Gets the heading depth for markdown output.
        /// </summary>
        public int HeadingDepth { get; private set; } = 1;

        /// <summary>
        ///     Gets the command name, or <see langword="null"/> when none was given.
        /// </summary>
        public string? Command { get; private set; }

        /// <summary>
        ///     Gets the command arguments in their original order, with the places the global options were removed.
        /// </summary>
        public IReadOnlyList<string> CommandArguments => new CommandArgumentList(_commandArguments, _globalsBefore);

        /// <summary>
        ///     Parses command-line arguments
        /// </summary>
        /// <param name="args">Command-line arguments.</param>
        public void ParseArguments(string[] args)
        {
            // Validate input
            ArgumentNullException.ThrowIfNull(args);

            int i = 0;
            while (i < args.Length)
            {
                var arg = args[i++];
                i = ParseArgument(arg, args, i);
            }
        }

        /// <summary>
        ///     Parses a single argument
        /// </summary>
        /// <param name="arg">Argument to parse</param>
        /// <param name="args">All arguments</param>
        /// <param name="index">Current index</param>
        /// <returns>Updated index</returns>
        private int ParseArgument(string arg, string[] args, int index)
        {
            // Remember where a global option was removed from the command's arguments, so that a command option that
            // is waiting for its value there is reported as missing it (-o --json out.png)
            if (Command != null && KnownOptions.Contains(arg))
            {
                _globalsBefore.TryAdd(_commandArguments.Count, arg);
            }

            switch (arg)
            {
                case "-v":
                case "--version":
                    Version = true;
                    return index;

                case "-?":
                case "-h":
                case "--help":
                    Help = true;
                    return index;

                case "--silent":
                    Silent = true;
                    return index;

                case "--validate":
                    Validate = true;
                    return index;

                case "--json":
                    Json = true;
                    return index;

                case "--log":
                    RequireFirstOccurrence("--log");
                    LogFile = GetRequiredStringArgument(arg, args, index, "a filename argument");
                    return index + 1;

                case "--results":
                case "--result":
                    RequireFirstOccurrence("--results");
                    ResultsFile = GetRequiredStringArgument(arg, args, index, "a results filename argument");
                    return index + 1;

                case "--depth":
                    RequireFirstOccurrence("--depth");
                    HeadingDepth = GetRequiredIntArgument(arg, args, index, "a heading depth argument", 1, 6);
                    return index + 1;

                default:
                    AcceptCommandToken(arg);
                    return index;
            }
        }

        /// <summary>
        ///     Requires that a global option that takes a value has not been given before, under any of its names.
        /// </summary>
        /// <param name="name">The canonical name of the option.</param>
        /// <exception cref="ArgumentException">Thrown when the option was already given.</exception>
        private void RequireFirstOccurrence(string name)
        {
            if (!_valueOptionsSeen.Add(name))
            {
                throw new ArgumentException($"Option '{name}' was given more than once.");
            }
        }

        /// <summary>
        ///     Accepts a token that is not a global option: the command name, or a command argument.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <exception cref="ArgumentException">Thrown when the token is an option and no command name has been seen.</exception>
        private void AcceptCommandToken(string token)
        {
            // After the command name, everything that is not a global option belongs to the command
            if (Command != null)
            {
                _commandArguments.Add(token);
                return;
            }

            // Before the command name only global options are valid; a lone dash is an ordinary token
            if (token.Length > 1 && token[0] == '-')
            {
                throw new ArgumentException($"Unsupported argument '{token}'");
            }

            Command = token;
        }

        /// <summary>
        ///     Gets a required string argument value
        /// </summary>
        /// <param name="arg">Argument name</param>
        /// <param name="args">All arguments</param>
        /// <param name="index">Current index</param>
        /// <param name="description">Description of what's required</param>
        /// <returns>Argument value</returns>
        /// <exception cref="ArgumentException">
        ///     Thrown when the value is missing or is one of the tool's own global option names.
        /// </exception>
        private static string GetRequiredStringArgument(string arg, string[] args, int index, string description)
        {
            // A missing value, or another global option of the tool in its place, is a missing value
            if (index >= args.Length || KnownOptions.Contains(args[index]))
            {
                throw new ArgumentException($"{arg} requires {description}");
            }

            return args[index];
        }

        /// <summary>
        ///     Gets a required integer argument value
        /// </summary>
        /// <param name="arg">Argument name</param>
        /// <param name="args">All arguments</param>
        /// <param name="index">Current index</param>
        /// <param name="description">Description of what's required</param>
        /// <param name="min">Minimum valid value (inclusive)</param>
        /// <param name="max">Maximum valid value (inclusive)</param>
        /// <returns>Argument value as an integer in [min, max]</returns>
        private static int GetRequiredIntArgument(string arg, string[] args, int index, string description, int min = 1, int max = int.MaxValue)
        {
            var value = GetRequiredStringArgument(arg, args, index, description);
            if (!int.TryParse(value, out var result) || result < min || result > max)
            {
                throw new ArgumentException($"{arg} requires an integer between {min} and {max} for {description}");
            }

            return result;
        }
    }

    /// <summary>
    ///     Writes a line of output to the console and log file (if logging is enabled).
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <remarks>
    ///     Output is written to stdout. When <see cref="Silent"/> is <c>true</c>, stdout output is
    ///     suppressed, but the message is still written to the log file when one is open.
    /// </remarks>
    public void WriteLine(string message)
    {
        // Write to console unless silent mode is enabled
        if (!Silent)
        {
            Console.WriteLine(message);
        }

        // Write to log file if logging is enabled
        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Writes a JSON document (a command result or a failure document) to the console and log file (if logging is
    ///     enabled).
    /// </summary>
    /// <param name="json">The JSON document to write.</param>
    /// <remarks>
    ///     A JSON document is data, not chatter: it is written to stdout even when <see cref="Silent"/> is
    ///     <c>true</c>, because <c>--silent</c> only silences human-readable output. The document is also written to
    ///     the log file when one is open, exactly as <see cref="WriteLine"/> does.
    /// </remarks>
    public void WriteJson(string json)
    {
        // Always write the document: --silent silences only human-readable output
        Console.WriteLine(json);

        // Write to log file if logging is enabled
        _logWriter?.WriteLine(json);
    }

    /// <summary>
    ///     Writes a non-fatal warning to the error console and log file (if logging is enabled).
    /// </summary>
    /// <param name="message">The warning message to write.</param>
    /// <remarks>
    ///     A warning does not set the error state, so the command can complete successfully while still drawing
    ///     attention to a best-effort operation that was skipped.
    /// </remarks>
    public void WriteWarning(string message)
    {
        if (!Silent)
        {
            if (Console.IsErrorRedirected)
            {
                Console.Error.WriteLine(message);
            }
            else
            {
                var previousColor = Console.ForegroundColor;
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.Error.WriteLine(message);
                Console.ForegroundColor = previousColor;
            }
        }

        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Writes the notes of a successful command (render, convert, inspect, montage, or compare) to the error
    ///     console, so that a feature that was left out of the
    ///     picture, and the <c>echo</c> output of a model, are not silent in the text output.
    /// </summary>
    /// <param name="diagnostics">
    ///     The notes reported while loading, each with where it came from (an input path or a side name, or
    ///     <see langword="null"/>); the page of a note that has one is added to its origin.
    /// </param>
    /// <param name="echo">The lines a model printed while it was evaluated.</param>
    /// <remarks>
    ///     <para>
    ///         Nothing is written with <see cref="Json"/>: the JSON result carries the same notes in its
    ///         <c>diagnostics</c> and <c>echo</c>, and standard output must stay one JSON document. The notes do not
    ///         set the error state, so the exit code stays 0.
    ///     </para>
    ///     <para>
    ///         An <c>unsupported</c> note is written as <c>Unsupported: &lt;code&gt;: &lt;message&gt;</c>, an <c>info</c> note
    ///         (for information only, such as <c>vega-lite-info</c>) as <c>Info: &lt;code&gt;: &lt;message&gt;</c> without a color, and any other
    ///         severity as <c>Warning: &lt;code&gt;: &lt;message&gt;</c>, followed by <c>(origin)</c> when there is one. An echo
    ///         line is written as the model printed it (<c>ECHO: ...</c>). Every control character of a note or an echo
    ///         line (ESC, NUL, and the rest of C0 and C1, line separators, bidirectional controls) is escaped as
    ///         <c>\uXXXX</c> (<c>\n</c>, <c>\r</c>, and <c>\t</c> as in OpenSCAD), so that a model cannot drive the terminal.
    ///         At most <see cref="MaxReportedLines"/>
    ///         notes and as many echo lines are written; the rest are counted in one closing line.
    ///     </para>
    /// </remarks>
    public void WriteDiagnostics(IEnumerable<(string? Origin, ImageDiagnostic Diagnostic)> diagnostics, IEnumerable<string> echo)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(echo);
        if (Json)
        {
            return;
        }

        var lines = echo.ToList();
        foreach (var line in lines.Take(MaxReportedLines))
        {
            WriteNote(line, null);
        }

        if (lines.Count > MaxReportedLines)
        {
            WriteNote($"... and {lines.Count - MaxReportedLines} more echo lines (use --json for all)", null);
        }

        var notes = diagnostics.ToList();
        foreach (var (origin, diagnostic) in notes.Take(MaxReportedLines))
        {
            // A note for information only is written plainly, so it does not read as a warning
            var (prefix, color) = diagnostic.Severity switch
            {
                "unsupported" => ("Unsupported", ConsoleColor.Yellow),
                "info" => ("Info", (ConsoleColor?)null),
                _ => ("Warning", ConsoleColor.Yellow)
            };
            var where = string.Join(
                ", ",
                new[] { origin, diagnostic.Page is { } page ? $"page {page}" : null }.Where(part => !string.IsNullOrEmpty(part)));
            WriteNote($"{prefix}: {diagnostic.Code}: {diagnostic.Message}{(where.Length > 0 ? $" ({where})" : string.Empty)}", color);
        }

        if (notes.Count > MaxReportedLines)
        {
            WriteNote($"... and {notes.Count - MaxReportedLines} more diagnostics (use --json for all)", ConsoleColor.Yellow);
        }
    }

    /// <summary>
    ///     Escapes the characters of a note that could drive a terminal or disguise the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>
    ///     The text with each control character (C0, DEL, and C1, such as ESC and NUL), line and paragraph separator,
    ///     and bidirectional control written as <c>\n</c>, <c>\r</c>, <c>\t</c>, or <c>\uXXXX</c>; every other
    ///     character, including a backslash, is unchanged.
    /// </returns>
    internal static string EscapeControlCharacters(string text)
    {
        if (!text.Any(NeedsEscape))
        {
            return text;
        }

        var builder = new System.Text.StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            if (!NeedsEscape(c))
            {
                builder.Append(c);
                continue;
            }

            builder.Append(c switch
            {
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\\u{(int)c:x4}")
            });
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Determines whether a character is escaped by <see cref="EscapeControlCharacters"/>.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a control, a line or paragraph separator, or a bidirectional control.</returns>
    private static bool NeedsEscape(char c)
    {
        return char.IsControl(c)
               || c is '\u2028' or '\u2029' or '\u061c' or '\u200e' or '\u200f'
               || c is >= '\u202a' and <= '\u202e'
               || c is >= '\u2066' and <= '\u2069';
    }

    /// <summary>
    ///     Writes a line to the error console (unless silent) and to the log file (if logging is enabled), without
    ///     setting the error state.
    /// </summary>
    /// <param name="message">The line.</param>
    /// <param name="color">The color to use when standard error is an interactive console, or <see langword="null"/> for none.</param>
    private void WriteNote(string message, ConsoleColor? color)
    {
        // A model or a file can put anything in a note, so nothing that could drive the terminal is written as it is
        message = EscapeControlCharacters(message);
        if (!Silent)
        {
            if (color is not { } noteColor || Console.IsErrorRedirected)
            {
                Console.Error.WriteLine(message);
            }
            else
            {
                var previousColor = Console.ForegroundColor;
                Console.ForegroundColor = noteColor;
                Console.Error.WriteLine(message);
                Console.ForegroundColor = previousColor;
            }
        }

        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Writes an error message to the error console and log file (if logging is enabled).
    /// </summary>
    /// <param name="message">The error message to write.</param>
    /// <remarks>
    ///     <c>_hasErrors</c> is set to <c>true</c> unconditionally, so <see cref="ExitCode"/> will
    ///     return 1 regardless of whether <see cref="Silent"/> suppresses the console output.
    ///     Stderr output is suppressed when <see cref="Silent"/> is <c>true</c>, but the message
    ///     is still written to the log file when one is open. The message is colored red only when
    ///     standard error is an interactive console, so redirected error output stays free of
    ///     control characters.
    /// </remarks>
    public void WriteError(string message)
    {
        // Mark that we have encountered errors
        _hasErrors = true;

        // Write to error console unless silent mode is enabled
        if (!Silent)
        {
            if (Console.IsErrorRedirected)
            {
                Console.Error.WriteLine(message);
            }
            else
            {
                var previousColor = Console.ForegroundColor;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine(message);
                Console.ForegroundColor = previousColor;
            }
        }

        // Write to log file if logging is enabled
        _logWriter?.WriteLine(message);
    }

    /// <summary>
    ///     Disposes resources used by the Context.
    /// </summary>
    public void Dispose()
    {
        // Close and dispose the log file writer if it exists
        _logWriter?.Dispose();
        _logWriter = null;
    }
}
