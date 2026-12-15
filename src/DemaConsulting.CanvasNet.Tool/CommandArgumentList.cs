using System.Collections;

namespace DemaConsulting.CanvasNet.Tool;

/// <summary>
///     The arguments of a command, with the places where <see cref="Context"/> removed a global option.
/// </summary>
/// <remarks>
///     <see cref="Context"/> accepts a global option (<c>--json</c>, <c>--depth 2</c>, ...) anywhere on the command
///     line and takes it out of the command's arguments, so <c>-o --json out.png</c> would otherwise reach the
///     command as <c>-o out.png</c>. The list keeps, for each place a global option was removed, the option that stood
///     there, so that <see cref="ArgumentReader"/> can treat it as the option name it is: a value option that is
///     followed by it is missing its value. The list itself holds only the arguments of the command, in order.
/// </remarks>
internal sealed class CommandArgumentList : IReadOnlyList<string>
{
    /// <summary>
    ///     The arguments of the command.
    /// </summary>
    private readonly List<string> _arguments;

    /// <summary>
    ///     Initializes a new instance of the <see cref="CommandArgumentList"/> class.
    /// </summary>
    /// <param name="arguments">The arguments of the command, without the global options.</param>
    /// <param name="globalsBefore">
    ///     The first global option removed in front of the argument at each index; an index equal to the number of
    ///     arguments means it was removed after the last one.
    /// </param>
    public CommandArgumentList(IEnumerable<string> arguments, IReadOnlyDictionary<int, string> globalsBefore)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(globalsBefore);

        _arguments = [.. arguments];
        GlobalsBefore = globalsBefore;
    }

    /// <summary>
    ///     Gets the first global option removed in front of the argument at each index.
    /// </summary>
    public IReadOnlyDictionary<int, string> GlobalsBefore { get; }

    /// <inheritdoc />
    public int Count => _arguments.Count;

    /// <inheritdoc />
    public string this[int index] => _arguments[index];

    /// <inheritdoc />
    public IEnumerator<string> GetEnumerator()
    {
        return _arguments.GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
