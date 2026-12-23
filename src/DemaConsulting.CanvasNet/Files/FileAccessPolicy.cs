using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     Decides whether a file that a document references may be read: the single hook through which a host restricts
///     the files <see cref="FileReferenceResolver"/> reads.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why it exists.</b> A document (an SVG image link, an OpenSCAD include, a Vega-Lite data URL) names other
///         files, and the right answer to "may this file be read" depends on the host: a desktop converter reads
///         anything its user can, a build server confines documents to the repository, a web service may refuse links
///         entirely. A policy expresses that answer once. It is asked <b>after</b> the file was opened and before any
///         byte is read, with the real path of the open handle (see <see cref="FileAccessRequest.RealPath"/>), so a
///         link swapped in between a check and the open cannot slip through.
///     </para>
///     <para>
///         <b>Built-in policies.</b> <see cref="AllowAll"/> (the default, named <c>any</c>) reads every regular local
///         file. <see cref="UnderRoots(string[])"/> (named <c>roots</c>) requires both the path as written and the
///         real path to lie inside one of the given folders, so a link is followed only when it stays inside them.
///         <see cref="NoSymlinks"/> (named <c>no-symlinks</c>) refuses a file whose real path differs from the path as
///         written below the folder the reference starts from. <see cref="Combine(FileAccessPolicy[])"/> requires every
///         part to allow the file, and <see cref="FromDelegate"/> wraps a function.
///     </para>
///     <para>
///         <b>What it confines.</b> A policy confines the files a document <b>references</b>. The roots, the link
///         rules, and the hard-link refusal apply to those files only. The top-level file the caller names (the file
///         passed to <c>Render</c>, <c>Probe</c>, or <c>Load</c>) and the path of an output are used as given: they are
///         never judged, confined, or checked for a link or a hard link by the policy.
///     </para>
///     <para>
///         <b>Always refused.</b> Whatever the policy, the resolver refuses a referenced file given as a network path
///         (UNC and <c>//host</c>), a device path (on Windows also a reserved device name such as <c>NUL</c>), an
///         alternate data stream or a path with control characters, anything that is not a regular file and, on Windows,
///         a link from a local path to a network share, and keeps every size and count limit. These refusals keep a
///         document from reaching devices and the network; the top-level file the caller names is opened as given. A
///         restrictive policy (any policy other than <see cref="AllowAll"/>) also confines the open itself (a
///         FileScope scope with the allowed folders and a link mode), refusing a hard-linked file and a file system
///         the scope cannot confine, and is never consulted without a real path: if the system reports none, the file
///         is refused with <see cref="FileReferenceFailureKind.RealPathUnavailable"/> (fail closed).
///     </para>
///     <para>
///         <b>Implementing a policy.</b> Derive from this class (or use <see cref="FromDelegate"/>), return a
///         <see cref="FileAccessDecision"/> and do not throw: an exception other than
///         <see cref="OperationCanceledException"/>, or a <see langword="null"/> decision, is treated as a denial.
///         Instances must be immutable and thread-safe, because one policy is typically shared by every render of a
///         host. Every built-in policy is.
///     </para>
///     <para>
///         <b>Resolvers.</b> A FileScope <see cref="IResourceResolver"/> (a <see cref="Scope"/>, in-memory resources, or a
///         layering of both, passed as <see cref="FileReferenceOptions.Resources"/>) is the way to decide what may be
///         read and where it comes from; this policy model is superseded by it for new code and stays supported
///         unchanged. <see cref="ToResolver(string)"/> turns a policy into such a resolver for a base directory, so a
///         host that has a policy can pass it where a resolver is expected.
///     </para>
/// </remarks>
public abstract partial class FileAccessPolicy
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="FileAccessPolicy"/> class.
    /// </summary>
    protected FileAccessPolicy()
    {
    }

    /// <summary>
    ///     Gets the policy that allows every regular local file (named <c>any</c>), like Pandoc: <c>..</c>, absolute
    ///     paths and symbolic links are followed. It is the default and never needs the real path of a file.
    /// </summary>
    public static FileAccessPolicy AllowAll { get; } = new AllowAllPolicy();

    /// <summary>
    ///     Gets the policy that refuses a file reached through a symbolic link or junction (named <c>no-symlinks</c>).
    /// </summary>
    /// <remarks>
    ///     The folder the reference starts from is the deepest folder shared by the path as written and the trusted base
    ///     directory of the request (the host-chosen base directory or search path the chain of references started
    ///     from, never a referring document's folder); it and every folder above it are trusted (the host chose them).
    ///     Below it, the real path of the opened file must equal the path as written, so a link anywhere below that
    ///     folder - a directory or the file itself - is denied, whatever its target; the open itself walks the path from
    ///     that folder without following a link (a FileScope scope in the block mode), so a link swapped in meanwhile
    ///     is refused as it is met. A file with more than one hard link is refused too (a hard link can be another name
    ///     for a file elsewhere), and so is a file on a network share or a file system the scope cannot confine. When
    ///     <see cref="FileReferenceResolver"/> asks, the real location of
    ///     the starting folder is the one it captured before opening the file (once per resolver), never resolved by
    ///     name after the open, so a starting folder renamed and replaced by a link in between is denied. Compose it
    ///     with <see cref="Combine"/>: inside a policy made with <see cref="FromDelegate"/> the resolver does not know
    ///     to capture that folder, and the policy then denies (fail closed).
    /// </remarks>
    public static FileAccessPolicy NoSymlinks { get; } = new NoSymlinksPolicy();

    /// <summary>
    ///     Gets the name of the policy, used in diagnostics: <c>any</c>, <c>roots</c>, <c>no-symlinks</c>, the names of
    ///     combined policies joined with <c>+</c>, or the name given to <see cref="FromDelegate"/>.
    /// </summary>
    public abstract string Name { get; }

    /// <summary>
    ///     Gets a value indicating whether the policy needs the real path of a file. Only <see cref="AllowAll"/> (alone
    ///     or combined only with itself) does not; every other policy fails closed where the real path is unavailable.
    /// </summary>
    internal virtual bool RequiresRealPath => true;

    /// <summary>
    ///     Creates the policy that allows a file only when both the path as written and its real path lie inside one of
    ///     the given folders (named <c>roots</c>).
    /// </summary>
    /// <remarks>
    ///     A root is a folder chosen by the host; it and everything above it are trusted, so a root that is itself a
    ///     link is fine. A file reached through a link is allowed when the link stays inside a root. The path as written
    ///     is checked before the file is opened, so a file outside every root is never opened (no existence oracle and
    ///     no device outside the roots is touched); the real path is checked after the open. Relative roots are made
    ///     full against the current directory now, and the real location of each root is captured <b>now</b>, when the
    ///     policy is created, and never looked up again: the real path of a file is compared only with that captured
    ///     location, so a root renamed and replaced by a link later cannot widen the policy. Create the roots before the
    ///     policy: a root that does not exist yet (or whose real location cannot be determined) allows no file, even
    ///     once it exists (fail closed).
    /// </remarks>
    /// <param name="roots">The folders; at least one, none null, empty or invalid.</param>
    /// <returns>The policy.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="roots"/> or one of its entries is null.</exception>
    /// <exception cref="ArgumentException">Thrown when there is no root, or a root is empty, white space or not a valid path.</exception>
    public static FileAccessPolicy UnderRoots(params string[] roots) => UnderRoots((IEnumerable<string>)roots);

    /// <summary>
    ///     Creates the policy that allows a file only when both the path as written and its real path lie inside one of
    ///     the given folders (named <c>roots</c>). See <see cref="UnderRoots(string[])"/>.
    /// </summary>
    /// <param name="roots">The folders; at least one, none null, empty or invalid. The sequence is copied.</param>
    /// <returns>The policy.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="roots"/> or one of its entries is null.</exception>
    /// <exception cref="ArgumentException">Thrown when there is no root, or a root is empty, white space or not a valid path.</exception>
    public static FileAccessPolicy UnderRoots(IEnumerable<string> roots) => new UnderRootsPolicy(roots);

    /// <summary>
    ///     Creates the policy that allows a file only when every given policy allows it.
    /// </summary>
    /// <remarks>
    ///     The policies are asked in order and the first denial wins, so put the cheapest or most specific first.
    ///     Nested combinations are flattened. A single policy is returned as it is. The name is the names of the parts
    ///     joined with <c>+</c>, for example <c>roots+no-symlinks</c>.
    /// </remarks>
    /// <param name="policies">The policies; at least one, none null.</param>
    /// <returns>The combined policy.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="policies"/> or one of its entries is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="policies"/> is empty.</exception>
    public static FileAccessPolicy Combine(params FileAccessPolicy[] policies)
    {
        ArgumentNullException.ThrowIfNull(policies);
        if (policies.Length == 0)
        {
            throw new ArgumentException("At least one policy is required.", nameof(policies));
        }

        // Nested combinations are flattened, so the name and the order of evaluation read as one list
        var parts = new List<FileAccessPolicy>();
        foreach (var policy in policies)
        {
            if (policy is null)
            {
                throw new ArgumentNullException(nameof(policies), "A policy must not be null.");
            }

            if (policy is CombinedPolicy combined)
            {
                parts.AddRange(combined.Parts);
            }
            else
            {
                parts.Add(policy);
            }
        }

        return parts.Count == 1 ? parts[0] : new CombinedPolicy(parts);
    }

    /// <summary>
    ///     Creates a policy from a function, for a host rule that needs no class of its own.
    /// </summary>
    /// <param name="name">The name used in diagnostics; must not be empty or white space.</param>
    /// <param name="check">
    ///     The function that decides; it must be thread-safe and should not throw (an exception, or a
    ///     <see langword="null"/> result, is treated as a denial).
    /// </param>
    /// <returns>The policy. It always needs the real path of a file.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> or <paramref name="check"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty or white space.</exception>
    public static FileAccessPolicy FromDelegate(string name, Func<FileAccessRequest, FileAccessDecision> check)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(check);
        return new DelegatePolicy(name, check);
    }

    /// <summary>
    ///     Decides whether an opened file may be read.
    /// </summary>
    /// <param name="request">The facts of the opened file. Never null when called by <see cref="FileReferenceResolver"/>.</param>
    /// <returns>The decision; must not be null.</returns>
    public abstract FileAccessDecision Check(FileAccessRequest request);

    /// <summary>
    ///     Decides, before a file is opened, whether the path as written can be denied already: a lexical check that
    ///     keeps a file outside the allowed area from being opened at all.
    /// </summary>
    /// <param name="requestedPath">The full path as written.</param>
    /// <returns>A denial, or <see langword="null"/> when the open may go ahead (the real check follows the open).</returns>
    internal virtual FileAccessDecision? PreCheck(string requestedPath) => null;

    /// <summary>
    ///     Gets how the open of a file should be confined, so that the file is opened through a FileScope scope that
    ///     enforces what the policy would otherwise only judge afterwards: the folders the file must stay in and what
    ///     happens to a symbolic link or junction. The policy is still asked about the opened file; the scope refuses
    ///     earlier, and without following a link that was swapped in.
    /// </summary>
    /// <param name="requestedPath">The full path as written.</param>
    /// <param name="baseDirectory">The trusted directory the lookup chain started from.</param>
    /// <returns>The confinement, or <see langword="null"/> when the file is opened without one (a trusted open).</returns>
    internal virtual ContainmentPlan? PlanFor(string requestedPath, string baseDirectory) => null;

    /// <summary>
    ///     Gets this policy judged from a fixed chain origin, for the files a nested document reads itself.
    /// </summary>
    /// <remarks>
    ///     A source that draws a linked model or chart reads its own files through a resolver whose base directory is the
    ///     folder of that nested file; without an anchor, <see cref="NoSymlinks"/> would trust that folder, which may have
    ///     been swapped for a link after the outer check. The anchored policy hands every request to this policy with
    ///     <see cref="FileAccessRequest.BaseDirectory"/> replaced by <paramref name="origin"/>, the host-chosen origin of
    ///     the outer chain. A policy that never needs a real path (<see cref="AllowAll"/>) and a policy that is already
    ///     anchored are returned as they are, so the outermost origin wins.
    /// </remarks>
    /// <param name="origin">The full path of the host-chosen directory the outer chain started from.</param>
    /// <returns>The anchored policy.</returns>
    internal virtual FileAccessPolicy AnchoredAt(string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        return RequiresRealPath ? new AnchoredPolicy(this, origin) : this;
    }

    /// <summary>
    ///     Names the trusted folders whose real location the policy compares against after the open, so the resolver can
    ///     capture them <b>before</b> the open (<see cref="FileAccessRequest.Snapshot"/>) and the policy never resolves a
    ///     folder by name after it.
    /// </summary>
    /// <param name="requestedPath">The full path as written.</param>
    /// <param name="baseDirectory">The trusted directory the lookup chain started from.</param>
    /// <returns>The folders, as written; none by default.</returns>
    internal virtual IEnumerable<string> AnchorsOf(string requestedPath, string baseDirectory) => [];

    /// <summary>
    ///     Returns the name of the policy.
    /// </summary>
    /// <returns>The value of <see cref="Name"/>.</returns>
    public override string ToString() => Name;
}
