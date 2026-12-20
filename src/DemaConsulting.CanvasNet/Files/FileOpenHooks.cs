using DemaConsulting.FileScope;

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
    /// <summary>The hooks of the current asynchronous flow (a test's), or <see langword="null"/>.</summary>
    private static readonly AsyncLocal<FileOpenHooks?> CurrentHooks = new();

    /// <summary>
    ///     Gets the hooks that a <see cref="FileReferenceResolver"/> created without hooks of its own uses: the ones set
    ///     by <see cref="Scoped(FileOpenHooks)"/> in the current asynchronous flow, or <see langword="null"/> (always, in
    ///     production code). They let a test of a format library that creates its own resolver reach the seams.
    /// </summary>
    public static FileOpenHooks? Current => CurrentHooks.Value;

    /// <summary>
    ///     Sets the hooks for the resolvers created in the current asynchronous flow until the result is disposed.
    /// </summary>
    /// <param name="hooks">The hooks.</param>
    /// <returns>The scope; dispose it to restore the previous hooks.</returns>
    public static IDisposable Scoped(FileOpenHooks hooks)
    {
        var previous = CurrentHooks.Value;
        CurrentHooks.Value = hooks;
        return new Restore(previous);
    }

    /// <summary>
    ///     Sets hooks that report every file as read with reduced guarantees (as a file on a network share is), for the
    ///     resolvers created in the current asynchronous flow until the result is disposed.
    /// </summary>
    /// <returns>The scope; dispose it to restore the previous hooks.</returns>
    public static IDisposable ScopedReducedGuarantees() => Scoped(new FileOpenHooks { ReducedGuaranteesOf = _ => true });

    /// <summary>Restores the previous hooks when disposed.</summary>
    /// <param name="previous">The hooks to restore.</param>
    private sealed class Restore(FileOpenHooks? previous) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => CurrentHooks.Value = previous;
    }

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

    /// <summary>
    ///     Gets the function that creates the contained scope of an open, given the plan and whether the guarantees are
    ///     accepted, so a test can make FileScope refuse a root as a network share (throw a
    ///     <c>PathAccessException</c> with the fault <c>NetworkRefused</c> when they are not accepted), or
    ///     <see langword="null"/> to create the scope through FileScope.
    /// </summary>
    public Func<ContainmentPlan, bool, Scope>? CreateScope { get; init; }

    /// <summary>
    ///     Gets the function that replaces whether the open of a file ran with reduced guarantees (it is given the full
    ///     path), so a test can simulate a file on a network share, or <see langword="null"/> to use what FileScope
    ///     reported.
    /// </summary>
    public Func<string, bool>? ReducedGuaranteesOf { get; init; }
}
