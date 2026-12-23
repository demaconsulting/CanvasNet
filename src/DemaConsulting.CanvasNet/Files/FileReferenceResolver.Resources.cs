using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     Resolver mode of <see cref="FileReferenceResolver"/>: references are handed to a FileScope
///     <see cref="IResourceResolver"/>, which finds the file and decides whether it may be read.
/// </summary>
/// <remarks>
///     <para>
///         <b>Division of labor.</b> This type keeps what every consumer of the engine relies on: the empty and
///         control-character check of the reference text (the C1 range included), the bounded read, the file-count limit,
///         the cache that opens a file once, and one exception type with CanvasNet's wording. Everything else (which
///         roots, links, hard links, remote references and device names are refused, and where a relative reference is
///         looked up) is the resolver's, and its refusal arrives as a <see cref="PathFault"/> that is mapped to a
///         <see cref="FileReferenceFailureKind"/> and kept in <see cref="FileReferenceException.Fault"/>.
///     </para>
///     <para>
///         <b>Fail closed.</b> A reference is a miss only when the resolver says that no such resource exists
///         (<see cref="PathFault.NotFound"/> or <see cref="PathFault.Hidden"/>); every other refusal ends the lookup
///         with an exception, and an exception thrown by the resolver is a failure to read, never a miss. The opened
///         resource is always disposed, also when the file limit refuses it or reading fails.
///     </para>
///     <para>
///         <b>Keys.</b> A file is identified by the path of its location (ordinal), so the same file reached by two
///         spellings of one reference is read once. The file limit is checked before the open when the location can be
///         worked out lexically (a relative reference) and after the open otherwise (a rooted reference), in which case
///         the opened resource is disposed unread.
///     </para>
/// </remarks>
public sealed partial class FileReferenceResolver
{
    /// <summary>The policy name shown in the message of a refusal by the resolver.</summary>
    private const string ResourcePolicyName = "Resources";

    /// <summary>The resolver of resolver mode, or <see langword="null"/>.</summary>
    private readonly IResourceResolver? _resources;

    /// <summary>
    ///     Gets a value indicating whether the caller supplied a FileScope resolver (resolver mode).
    /// </summary>
    private bool UsesResources => _resources is not null;

    /// <summary>
    ///     Checks that <see cref="FileReferenceOptions.Resources"/> is not combined with another way to find files.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">Thrown when the options mix resolver mode with another mode.</exception>
    private static void ValidateResourceMode(FileReferenceOptions options)
    {
        if (options.Resources is null)
        {
            return;
        }

        if (options.BaseDirectory is not null
            || options.SearchPaths.Count > 0
            || options.FileResolver is not null
            || !ReferenceEquals(options.FileAccess, FileAccessPolicy.AllowAll))
        {
            throw new ArgumentException(
                "Resources cannot be combined with BaseDirectory, SearchPaths, FileResolver or a FileAccess policy: "
                + "the resolver is the source and the policy.",
                nameof(options));
        }
    }

    /// <summary>
    ///     Finds, opens, bounds and reads the file a reference names through the resolver.
    /// </summary>
    /// <param name="reference">The reference as written.</param>
    /// <param name="shown">The printable reference.</param>
    /// <param name="relativeTo">The referring file, or <see langword="null"/> for the top-level document.</param>
    /// <returns>The file, or <see langword="null"/> when the resolver has no such resource.</returns>
    /// <exception cref="FileReferenceException">Thrown on a refusal, an unreadable or too large file, or the file limit.</exception>
    private FileReference? ResolveResource(string reference, string shown, FileReference? relativeTo)
    {
        var referrer = relativeTo?.Location ?? _options.Referrer;

        // The file limit is enforced before the open whenever the location is known lexically, so an extra file is
        // never opened; a rooted reference has no such location and is checked after the open
        string? planned = referrer.TryResolve(reference, out var target, out _) ? target.Path : null;
        if (planned is not null)
        {
            EnforceFileLimit(planned, shown);
        }

        _cancellation.ThrowIfCancellationRequested();
        Resource? resource;
        PathDecision decision;
        bool opened;
        try
        {
            opened = _resources!.TryOpen(reference, referrer, out resource, out decision);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The resolver may be host code: it must not leak a raw exception through the contract
            throw new FileReferenceException(FileReferenceFailureKind.CannotRead, shown, null, ex);
        }

        if (!opened || resource is null)
        {
            if (decision.IsMissing())
            {
                return null;
            }

            if (planned is not null)
            {
                _counted.Add(planned);
            }

            throw Refused(shown, decision);
        }

        using (resource)
        {
            return LoadResource(resource, shown);
        }
    }

    /// <summary>
    ///     Turns an opened resource into a file, through the cache and the file limit.
    /// </summary>
    /// <param name="resource">The opened resource; disposed by the caller.</param>
    /// <param name="shown">The printable reference.</param>
    /// <returns>The file.</returns>
    /// <exception cref="FileReferenceException">Thrown when the file cannot be delivered.</exception>
    private FileReference LoadResource(Resource resource, string shown)
    {
        var location = resource.Location;
        var key = location.Path;

        // A resource that was read before is answered from the cache: the bytes are never read twice
        if (_outcomes.TryGetValue(key, out var known) && known is not null)
        {
            return Deliver(known, shown, key);
        }

        EnforceFileLimit(key, shown);
        _counted.Add(key);
        var outcome = ReadResource(resource, location);
        _outcomes[key] = outcome;
        return Deliver(outcome, shown, key);
    }

    /// <summary>
    ///     Reads an opened resource under the size limit.
    /// </summary>
    /// <param name="resource">The opened resource.</param>
    /// <param name="location">Its location.</param>
    /// <returns>The outcome.</returns>
    private Outcome ReadResource(Resource resource, ContentLocation location)
    {
        // A length the resolver reports is checked first, so an oversized file is refused without reading it
        if (resource.Length is { } length && length > _options.MaxFileBytes)
        {
            return Outcome.Failed(FileReferenceFailureKind.TooLarge, null, null);
        }

        try
        {
            var bytes = ReadBounded(resource.Stream, _options.MaxFileBytes, _cancellation);
            return bytes is null
                ? Outcome.Failed(FileReferenceFailureKind.TooLarge, null, null)
                : new Outcome(
                    new FileReference(
                        location.Path,
                        null,
                        location.Folder.Path,
                        bytes,
                        false,
                        null,
                        resource.ReducedGuarantees,
                        location,
                        resource.Identity,
                        isResource: true),
                    null,
                    null,
                    null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Outcome.Failed(FileReferenceFailureKind.CannotRead, null, ex);
        }
    }

    /// <summary>
    ///     Maps the refusal of a resolver to the exception of this type, in CanvasNet's wording.
    /// </summary>
    /// <param name="shown">The printable reference.</param>
    /// <param name="decision">The refusal.</param>
    /// <returns>The exception.</returns>
    private static FileReferenceException Refused(string shown, PathDecision decision)
    {
        var (kind, reason) = decision.Fault switch
        {
            // The resolver's boundary: roots, links, hard links, mounts, filters
            PathFault.OutsideRoots or PathFault.Escapes or PathFault.Rooted or PathFault.RootRelative
                or PathFault.LinkRefused or PathFault.HardLinkRefused or PathFault.MountCrossing or PathFault.Denied
                or PathFault.Changed or PathFault.Ambiguous =>
                (FileReferenceFailureKind.AccessDenied, decision.Message),

            // Never a local file
            PathFault.NetworkRefused => (FileReferenceFailureKind.NetworkPath, "network paths are not permitted"),
            PathFault.RemoteRefused => (FileReferenceFailureKind.NetworkPath, "remote locations are not permitted"),

            // Path forms that are never valid
            PathFault.DeviceNamespace => (FileReferenceFailureKind.InvalidPath, "device paths are not permitted"),
            PathFault.ReservedName => (FileReferenceFailureKind.InvalidPath, "the path names a device"),
            PathFault.AlternateStream or PathFault.DriveRelative =>
                (FileReferenceFailureKind.InvalidPath, "the path contains a colon"),
            PathFault.InvalidName or PathFault.ShortName or PathFault.TooLong =>
                (FileReferenceFailureKind.InvalidPath, "the path is not a valid path"),
            PathFault.Unsupported => (FileReferenceFailureKind.InvalidPath, "the path form is not permitted"),

            // What was found, and the limits
            PathFault.NotRegularFile => (FileReferenceFailureKind.NotARegularFile, null),
            PathFault.TooLarge => (FileReferenceFailureKind.TooLarge, null),
            PathFault.TooMany => (FileReferenceFailureKind.TooManyFiles, null),
            _ => (FileReferenceFailureKind.CannotRead, (string?)null),
        };

        return new FileReferenceException(kind, shown, reason)
        {
            Fault = decision.Fault,
            Hint = decision.Hint,
            PolicyName = kind == FileReferenceFailureKind.AccessDenied ? ResourcePolicyName : null,
        };
    }
}
