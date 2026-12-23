using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     Describes where a <see cref="FileReferenceResolver"/> looks for referenced files, which of them it may read, and
///     how large and how many they may be.
/// </summary>
/// <remarks>
///     <para>
///         There are three mutually exclusive ways to find files. Without <see cref="FileResolver"/> and
///         <see cref="Resources"/> the file system is used: a relative reference is looked up in the referring file's
///         directory (or <see cref="BaseDirectory"/>) and then in each entry of <see cref="SearchPaths"/>; an absolute
///         reference names exactly one file. Every file that is found is checked by <see cref="FileAccess"/> after it was
///         opened. With a <see cref="FileResolver"/> the file system is never touched and the policy is not consulted:
///         the callback is asked for normalized logical paths and is the policy. With <see cref="Resources"/> every
///         reference is handed to a FileScope <see cref="IResourceResolver"/> together with the logical location of the
///         referring file: the resolver is the source and the policy, whatever it is made of (memory, a confined
///         <see cref="Scope"/>, or a layering of both).
///     </para>
///     <para>
///         <see cref="BaseDirectory"/>, <see cref="SearchPaths"/>, <see cref="FileResolver"/> and <see cref="FileAccess"/>
///         are the earlier modes and stay supported; prefer <see cref="Resources"/> for new code. Combining
///         <see cref="Resources"/> with any of them is an error.
///     </para>
///     <para>The record is immutable once built and may be shared by any number of resolvers and threads.</para>
/// </remarks>
public sealed record FileReferenceOptions
{
    /// <summary>
    ///     The default value of <see cref="MaxFileBytes"/>: 16 MiB.
    /// </summary>
    public const long DefaultMaxFileBytes = 16L * 1024 * 1024;

    /// <summary>
    ///     Gets the directory a relative reference of the top-level document is resolved against, or
    ///     <see langword="null"/> for none. It is a starting point, not a boundary: <c>..</c> and absolute references
    ///     may leave it, subject to <see cref="FileAccess"/>. Ignored in resolver-callback mode.
    /// </summary>
    public string? BaseDirectory { get; init; }

    /// <summary>
    ///     Gets the full path of the top-level referring document, or <see langword="null"/> when it has no file. It is
    ///     passed to the policy as <see cref="FileAccessRequest.Referrer"/> for references of that document.
    /// </summary>
    public string? ReferrerPath { get; init; }

    /// <summary>
    ///     Gets the additional directories searched, in order, for a relative reference that is not found next to the
    ///     referring document. They are search locations only, not roots: to confine reads to them, add them to
    ///     <see cref="FileAccessPolicy.UnderRoots(IEnumerable{string})"/>. In resolver-callback mode each entry that is
    ///     itself a valid relative logical path is used as a logical directory prefix and the others are ignored. Must
    ///     not be null.
    /// </summary>
    public IReadOnlyList<string> SearchPaths { get; init; } = [];

    /// <summary>
    ///     Gets the callback that supplies files instead of the file system, or <see langword="null"/> to use the file
    ///     system. It receives a normalized logical path (forward slashes, no leading slash, <c>.</c> and <c>..</c>
    ///     collapsed, never above the logical root) and returns a readable stream, or <see langword="null"/> when it has
    ///     no such file. The stream is disposed by the resolver. The callback is invoked on the calling thread, at most
    ///     once per distinct logical path per resolver. <see cref="FileAccess"/> is not consulted in this mode.
    /// </summary>
    public Func<string, Stream?>? FileResolver { get; init; }

    /// <summary>
    ///     Gets the policy that decides whether an opened file may be read. The default,
    ///     <see cref="FileAccessPolicy.AllowAll"/>, reads every regular local file. Must not be null.
    /// </summary>
    public FileAccessPolicy FileAccess { get; init; } = FileAccessPolicy.AllowAll;

    /// <summary>
    ///     Gets the largest file, in bytes, that may be read, whatever the policy. A longer file is refused with
    ///     <see cref="FileReferenceFailureKind.TooLarge"/>; reading stops one chunk past the limit, so a stream that
    ///     never ends cannot exhaust memory. Must be positive. The default is <see cref="DefaultMaxFileBytes"/>.
    /// </summary>
    public long MaxFileBytes { get; init; } = DefaultMaxFileBytes;

    /// <summary>
    ///     Gets the largest number of distinct files one resolver may open or request, whatever the policy, or
    ///     <see langword="null"/> (the default) for no limit. Once reached, a file that is not yet known is refused with
    ///     <see cref="FileReferenceFailureKind.TooManyFiles"/> before it is opened or requested. A file counts once it
    ///     was opened or requested, whatever the outcome (denied, too large, not a regular file, unreadable); a file
    ///     that does not exist does not count. Must not be negative.
    /// </summary>
    public int? MaxFiles { get; init; }

    /// <summary>
    ///     Gets the FileScope resolver that supplies every file (resolver mode), or <see langword="null"/> (the default)
    ///     for the file system or <see cref="FileResolver"/>. It decides what may be read: roots, links, remote
    ///     references and the like are its refusals, which this resolver reports as <see cref="FileReferenceException"/>
    ///     with the underlying <see cref="FileReferenceException.Fault"/>. The resolver is never disposed by this one.
    ///     Mutually exclusive with <see cref="BaseDirectory"/>, <see cref="SearchPaths"/>, <see cref="FileResolver"/> and a
    ///     <see cref="FileAccess"/> other than the default (<see cref="FileReferenceResolver"/> throws
    ///     <see cref="ArgumentException"/>).
    /// </summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>
    ///     Gets the logical location of the top-level referring document in resolver mode: its folder is where a
    ///     relative reference of that document is looked up. The default is the root. Ignored without
    ///     <see cref="Resources"/>.
    /// </summary>
    public ContentLocation Referrer { get; init; }
}
