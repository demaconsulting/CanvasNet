namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     Test seams around the open of a referenced file, so tests can change the file system or the reported real path
///     between the open and the check, deterministically and without timing.
/// </summary>
/// <remarks>
///     Used only through the internal constructor of <see cref="FileReferenceResolver"/>; production code never
///     supplies hooks. Every member is optional.
/// </remarks>
internal sealed class FileOpenHooks
{
    /// <summary>
    ///     Gets the action run with the full path just before the file is opened.
    /// </summary>
    public Action<string>? BeforeOpen { get; init; }

    /// <summary>
    ///     Gets the action run with the full path after the file was opened and before its facts are used.
    /// </summary>
    public Action<string>? AfterOpen { get; init; }

    /// <summary>
    ///     Gets the function that replaces the real path reported for an open file (it is given the real path FileScope
    ///     reported; a <see langword="null"/> result means "unavailable"), or <see langword="null"/> to use the reported
    ///     path.
    /// </summary>
    public Func<string, string?>? RealPathOf { get; init; }

    /// <summary>
    ///     Gets the function that replaces the real location reported for a trusted folder (a root or an anchor), which
    ///     is captured before the open (a <see langword="null"/> result means "unknown"), or <see langword="null"/> to
    ///     ask FileScope.
    /// </summary>
    public Func<string, string?>? DirectoryLocationOf { get; init; }
}
