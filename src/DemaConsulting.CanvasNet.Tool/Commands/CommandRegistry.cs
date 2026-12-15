using DemaConsulting.CanvasNet.Viewer;

namespace DemaConsulting.CanvasNet.Tool.Commands;

/// <summary>
///     The table of commands the tool offers, with command resolution, dispatch, and help rendering.
/// </summary>
/// <remarks>
///     The registry is an instance (not static) so that tests can build a registry containing a
///     purpose-made command, for example one that throws an unexpected exception to prove that the
///     entry point re-throws it. The name <c>help</c> is reserved: it prints the top-level help, the help of
///     a command, or a help topic (see <c>CommandRegistry.Help.cs</c>).
/// </remarks>
internal sealed partial class CommandRegistry
{
    /// <summary>
    ///     The reserved name of the built-in help command.
    /// </summary>
    private const string HelpCommandName = "help";

    /// <summary>
    ///     The largest edit distance at which a command name is suggested for an unknown command.
    /// </summary>
    private const int MaxSuggestionDistance = 2;

    /// <summary>
    ///     The global options, shown in every help screen.
    /// </summary>
    internal static readonly OptionSpec[] GlobalOptions =
    [
        new("--version", ["-v"], false, "Display version information"),
        new("--help", ["-?", "-h"], false, "Display this help message"),
        new("--silent", [], false, "Suppress human-readable console output (--json output is still written)"),
        new("--validate", [], false, "Run self-validation"),
        new("--json", [], false, "Write the result as one JSON document to standard output"),
        new("--results", ["--result"], true, "Write validation results to file (.trx or .xml)", "file"),
        new("--depth", [], true, "Set heading depth for markdown output (default: 1)", "#"),
        new("--log", [], true, "Write output to log file", "file")
    ];

    /// <summary>
    ///     The phrases of the library's hints that name a setting the command line sets with an option of its own, and the
    ///     words of the command line for them.
    /// </summary>
    /// <remarks>
    ///     The library words its hints for every caller (<c>strict mode</c>, <c>ScadViewOptions.MaxTriangles</c>, <c>a
    ///     smaller scale, width, or height</c>); the tool names the options that set the same thing. The codes come from
    ///     the one mapping of the library and are never changed here. The hints of the imaging operations (the contact
    ///     sheet, the comparison, the rotation and padding limits, the output name and format, no-clobber, and the SVG
    ///     copy size) are mapped the same way. Tests of the tool pin every phrase against the exact hint of the library,
    ///     so a change of the library's wording is caught.
    /// </remarks>
    private static readonly (string Library, string CommandLine)[] CommandLinePhrases =
    [
        ("Without strict mode", "Without --strict"),
        ("ScadViewOptions.MaxTriangles", "--max-triangles"),
        ("a smaller scale, width, or height", "a smaller --scale, --width, or --height"),
        ("Use a scale of ", "Use --scale "),
        ("or a smaller width or height", "or a smaller --width or --height"),
        ("Use a smaller scale, or link", "Use a smaller --scale, or link"),
        ("a smaller cell size, more columns, or less spacing and padding", "a smaller --cell, more --columns, or less --spacing and --padding"),
        ("Resize the inputs to one size: to the size of the first or the second, or to a width and height.", "Use --resize-to a (or b, or WxH) to bring them to one size."),
        ("fit it within 4096x4096 before rotating or deskewing", "--fit 4096x4096 before --rotate or --deskew"),
        ("Use a smaller padding,", "Use a smaller --pad,"),
        ("When rendering all pages,", "With --all-pages,"),
        ("or name the format explicitly.", "or choose the format with --format."),
        ("Clear WriteOptions.NoClobber to overwrite it", "Remove --no-clobber to overwrite it")
    ];

    /// <summary>
    ///     The registered commands in registration order.
    /// </summary>
    private readonly List<ICommand> _commands = [];

    /// <summary>
    ///     Gets the registered commands in registration order.
    /// </summary>
    public IReadOnlyList<ICommand> Commands => _commands;

    /// <summary>
    ///     Creates the registry containing every command the tool ships with.
    /// </summary>
    /// <returns>A new registry.</returns>
    /// <remarks>
    ///     The set of shipped commands grows as commands are added to the tool; a command is added to
    ///     this method in the change that implements it.
    /// </remarks>
    public static CommandRegistry CreateDefault()
    {
        var registry = new CommandRegistry();
        registry.Register(new DiscoveryCommands.Formats());
        registry.Register(new DiscoveryCommands.Info());
        registry.Register(new RenderCommand());
        foreach (var verb in ImagePipelineParser.VerbNames)
        {
            registry.Register(new RenderCommand(verb));
        }

        registry.Register(new CompareCommand());
        registry.Register(new MontageCommand());
        registry.Register(new InspectCommand());
        registry.Register(new FlattenCommand());
        registry.Register(new PandocFilterCommand());

        return registry;
    }

    /// <summary>
    ///     Registers a command.
    /// </summary>
    /// <param name="command">The command to register.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="command"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the command's name or one of its aliases is already registered, is repeated within
    ///     the command, or is the reserved name <c>help</c>.
    /// </exception>
    public void Register(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Every name the command answers to must be unique across the registry and within the command
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in command.Aliases.Prepend(command.Name))
        {
            if (string.Equals(name, HelpCommandName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The command name '{name}' is reserved.");
            }

            if (!seen.Add(name) || Find(name) != null)
            {
                throw new InvalidOperationException($"The command name '{name}' is already registered.");
            }
        }

        _commands.Add(command);
    }

    /// <summary>
    ///     Finds a command by its name or one of its aliases.
    /// </summary>
    /// <param name="nameOrAlias">The command name or alias; matched ignoring case.</param>
    /// <returns>The matching command, or <see langword="null"/> when there is none.</returns>
    public ICommand? Find(string nameOrAlias)
    {
        return _commands.FirstOrDefault(c =>
            string.Equals(c.Name, nameOrAlias, StringComparison.OrdinalIgnoreCase)
            || c.Aliases.Any(a => string.Equals(a, nameOrAlias, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    ///     Runs the command selected on the command line of <paramref name="context"/>.
    /// </summary>
    /// <param name="context">The context holding the command name and the command arguments.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ToolException">
    ///     Thrown with code <c>usage-error</c> when no command was given or the command is unknown (the
    ///     message suggests the closest command name), and with the command's own code when the command
    ///     fails; <see cref="ToolException.Command"/> is filled in when the command left it empty. A
    ///     <see cref="ViewerException"/> of the library is reported as a <see cref="ToolException"/> with the same code,
    ///     message, location, and detail code, and with its hint in the words of the command line (see
    ///     <see cref="CommandLineHint"/>), so that the error report names the command and its options.
    /// </exception>
    /// <remarks>
    ///     Any other exception thrown by a command propagates unchanged: it is a defect, and the entry
    ///     point reports and re-throws it.
    /// </remarks>
    public void Run(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A command name is required to dispatch anything
        var name = context.Command
                   ?? throw new ToolException(
                       ErrorCodes.UsageError,
                       "No command was specified.",
                       "Run 'canvasnet --help' to list the available commands.");

        // The built-in help command prints help for a command or a topic
        if (string.Equals(name, HelpCommandName, StringComparison.OrdinalIgnoreCase))
        {
            RunHelp(context);
            return;
        }

        // Resolve the command, suggesting the closest name when it is unknown
        var command = Find(name) ?? throw CreateUnknownCommandException(name);

        try
        {
            command.Run(context, context.CommandArguments);
        }
        catch (ToolException ex)
        {
            // Record which command failed so the error report can name it, then let it propagate
            ex.Command ??= command.Name;
            throw;
        }
        catch (ViewerException ex)
        {
            // An expected failure of the Viewer library: the same code, message, location and detail code, now naming the
            // command, with the hint in the words of the command line
            throw new ToolException(ex.Code, ex.Message, CommandLineHint(ex.Hint), ex.InnerException)
            {
                Command = command.Name,
                Location = ex.Location,
                DetailCode = ex.DetailCode
            };
        }
    }

    /// <summary>
    ///     Words a hint of the library in the terms of the command line.
    /// </summary>
    /// <param name="hint">The hint of the library, or <see langword="null"/>.</param>
    /// <returns>The hint with the options of the tool named, or <see langword="null"/> when there is no hint.</returns>
    internal static string? CommandLineHint(string? hint)
    {
        if (hint is null)
        {
            return null;
        }

        foreach (var (library, commandLine) in CommandLinePhrases)
        {
            hint = hint.Replace(library, commandLine, StringComparison.Ordinal);
        }

        return hint;
    }

    /// <summary>
    ///     Creates the exception reported for an unknown command, suggesting the closest known name.
    /// </summary>
    /// <param name="name">The unknown command name as typed by the user.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    ///     When the name is a help topic (for example <c>scad</c>), the hint points at <c>canvasnet help</c> instead
    ///     of suggesting a command.
    /// </remarks>
    private ToolException CreateUnknownCommandException(string name)
    {
        // A topic name typed as a command is a likely mistake of someone looking for the topic
        if (HelpTopics.Find(name) is { } topic)
        {
            return new ToolException(
                ErrorCodes.UsageError,
                $"Unknown command '{name}'.",
                $"'{name}' is a help topic: run 'canvasnet help {topic.Name}'. Run 'canvasnet --help' to list the available commands.")
            {
                Command = name
            };
        }

        var suggestion = ClosestName(name, _commands.SelectMany(c => c.Aliases.Prepend(c.Name)).Append(HelpCommandName));
        var hint = suggestion != null
            ? $"Did you mean '{suggestion}'? Run 'canvasnet --help' to list the available commands."
            : "Run 'canvasnet --help' to list the available commands.";
        return new ToolException(ErrorCodes.UsageError, $"Unknown command '{name}'.", hint) { Command = name };
    }

    /// <summary>
    ///     Finds the candidate closest to a typed name, when one is near enough to be a likely typo.
    /// </summary>
    /// <param name="name">The name as typed.</param>
    /// <param name="candidates">The valid names.</param>
    /// <returns>The closest candidate, or <see langword="null"/> when none is within <see cref="MaxSuggestionDistance"/> edits.</returns>
    internal static string? ClosestName(string name, IEnumerable<string> candidates)
    {
        return candidates
            .Select(c => (Name: c, Distance: EditDistance(name.ToLowerInvariant(), c.ToLowerInvariant())))
            .Where(c => c.Distance <= MaxSuggestionDistance)
            .OrderBy(c => c.Distance)
            .Select(c => c.Name)
            .FirstOrDefault();
    }

    /// <summary>
    ///     Computes the Levenshtein edit distance between two strings.
    /// </summary>
    /// <param name="a">The first string.</param>
    /// <param name="b">The second string.</param>
    /// <returns>The minimum number of single-character insertions, deletions, and substitutions turning <paramref name="a"/> into <paramref name="b"/>.</returns>
    /// <remarks>
    ///     Shared with <see cref="ArgumentReader"/>, which uses it to suggest the closest option.
    /// </remarks>
    internal static int EditDistance(string a, string b)
    {
        // Classic two-row dynamic-programming formulation
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), substitution);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
