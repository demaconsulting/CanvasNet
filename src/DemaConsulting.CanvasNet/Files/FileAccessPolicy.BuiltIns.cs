using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     The built-in policies of <see cref="FileAccessPolicy"/>: allow all, under roots, no symbolic links, combined,
///     delegate and anchored, plus the link match of no-symlinks. The policies
///     are private so that callers depend only on the factory members and the abstract contract.
/// </summary>
public abstract partial class FileAccessPolicy
{
    /// <summary>The separators a path is split at when its components are counted.</summary>
    private static readonly char[] ComponentSeparators = ['/', '\\'];

    /// <summary>
    ///     Determines whether the real path of a file is the real location of a trusted anchor followed by the path as
    ///     written below it, so no link lies below the anchor. Used by <see cref="NoSymlinks"/>, which must tell an
    ///     unknown anchor from a link.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Nothing is resolved by name here: the real location of the anchor and the on-disk spelling of the written
    ///         path are captured by the caller <b>before</b> the file is opened. An anchor renamed and replaced by a link
    ///         after that capture therefore leads the open elsewhere, and the real path no longer matches.
    ///     </para>
    ///     <para>
    ///         The paths are compared exactly, letter case included (<see cref="RealPath.PathsEqual"/>): the real path
    ///         and the anchor's real location are in their on-disk letter case, and the written path is compared both as
    ///         written and in its on-disk spelling, so a reference written in another letter case on a case-insensitive
    ///         volume still matches, while a link named like its target in another letter case does not.
    ///         <see cref="Path.GetRelativePath(string, string)"/> only computes the text expected below the anchor (the
    ///         anchor is a component prefix of the written path); a wrong text can only fail to match (fail closed).
    ///     </para>
    /// </remarks>
    /// <param name="anchor">The trusted folder as written, an ancestor-or-self of <paramref name="requestedPath"/>.</param>
    /// <param name="canonicalAnchor">
    ///     The real location of the anchor in its on-disk letter case, captured before the open, or
    ///     <see langword="null"/> when unknown.
    /// </param>
    /// <param name="requestedPath">The full path as written.</param>
    /// <param name="exactRequestedPath">
    ///     The written path in its on-disk spelling (letter case as stored), captured before
    ///     the open (<see cref="ExactSpelling"/>).
    /// </param>
    /// <param name="realPath">The real path of the opened file, in its on-disk letter case.</param>
    /// <returns>
    ///     <see langword="true"/> when no link lies below the anchor, <see langword="false"/> when one does, and
    ///     <see langword="null"/> when the real location of the anchor is unknown.
    /// </returns>
    internal static bool? MatchesWithoutLinks(
        string anchor, string? canonicalAnchor, string requestedPath, string exactRequestedPath, string realPath)
    {
        if (canonicalAnchor is null)
        {
            return null;
        }

        // Below the anchor the real path must equal the written path: any link there changes the real path
        var relative = Path.GetRelativePath(anchor, requestedPath);
        if (RealPath.PathsEqual(Expected(canonicalAnchor, relative), realPath))
        {
            return true;
        }

        // A written path in another letter case is compared in its on-disk spelling too. The
        // spelling keeps one component per component, so the part below the anchor is the same number of trailing
        // components of it; this only rewrites the expected text, so a link still shows up as a different real path
        if (relative == "." || string.Equals(exactRequestedPath, requestedPath, StringComparison.Ordinal))
        {
            return false;
        }

        var count = relative.Split(ComponentSeparators, StringSplitOptions.RemoveEmptyEntries).Length;
        var exactParts = exactRequestedPath.Split(ComponentSeparators, StringSplitOptions.RemoveEmptyEntries);
        return exactParts.Length >= count
            && RealPath.PathsEqual(
                Expected(canonicalAnchor, string.Join(Path.DirectorySeparatorChar, exactParts[^count..])),
                realPath);
    }

    /// <summary>
    ///     Gets the long spelling of a full path: the short (8.3) names of a Windows path that exist expanded
    ///     (<see cref="RealPath.ExpandShortNames"/>); a path without a short name, and any path elsewhere, is returned
    ///     as written. Resolves by name, so it only rewrites the text a path is compared with.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The long spelling.</returns>
    internal static string LongSpelling(string path) =>
        OperatingSystem.IsWindows() && path.Contains('~', StringComparison.Ordinal) ? RealPath.ExpandShortNames(path) : path;

    /// <summary>
    ///     Gets the on-disk spelling of a full path: short (8.3) names expanded (<see cref="LongSpelling"/>) and every
    ///     existing component in the letter case stored on disk (<see cref="RealPath.ExactSpelling"/>). Resolves by
    ///     name, so it is called before a file is opened; it only rewrites the text a real path is compared with.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The on-disk spelling.</returns>
    internal static string ExactSpelling(string path) => RealPath.ExactSpelling(LongSpelling(path));

    /// <summary>
    ///     Computes the real path a file must have when no link lies below the anchor.
    /// </summary>
    /// <param name="canonicalAnchor">The real location of the anchor.</param>
    /// <param name="relative">The path below the anchor (<c>.</c> for the anchor itself).</param>
    /// <returns>The expected real path.</returns>
    private static string Expected(string canonicalAnchor, string relative) =>
        relative == "." ? canonicalAnchor : Path.Join(canonicalAnchor, relative);

    /// <summary>
    ///     The policy that allows every file (<see cref="AllowAll"/>).
    /// </summary>
    private sealed class AllowAllPolicy : FileAccessPolicy
    {
        /// <inheritdoc/>
        public override string Name => "any";

        /// <inheritdoc/>
        internal override bool RequiresRealPath => false;

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request) => FileAccessDecision.Allow;
    }

    /// <summary>
    ///     The policy that confines files to folders (<see cref="UnderRoots(IEnumerable{string})"/>).
    /// </summary>
    private sealed class UnderRootsPolicy : FileAccessPolicy
    {
        /// <summary>The hint of every denial.</summary>
        private const string RootsHint = "add the folder the file is in to the allowed roots";

        /// <summary>The denial of a file in a root that did not exist when the policy was created.</summary>
        private static readonly FileAccessDecision DeadRootDenial = FileAccessDecision.Deny(
            "the allowed root it is in did not exist when the policy was created, so it allows nothing",
            "create the folder before creating the policy");

        /// <summary>The roots.</summary>
        private readonly Root[] _roots;

        /// <summary>
        ///     Initializes the policy, validating and copying the roots.
        /// </summary>
        /// <param name="roots">The folders.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="roots"/> or an entry is null.</exception>
        /// <exception cref="ArgumentException">Thrown when there is no root, or a root is empty or not a valid path.</exception>
        public UnderRootsPolicy(IEnumerable<string> roots)
        {
            ArgumentNullException.ThrowIfNull(roots);
            var list = new List<Root>();
            foreach (var root in roots)
            {
                if (root is null)
                {
                    throw new ArgumentNullException(nameof(roots), "A root must not be null.");
                }

                if (string.IsNullOrWhiteSpace(root))
                {
                    throw new ArgumentException("A root must not be empty or white space.", nameof(roots));
                }

                // The lexical full path is fixed now, so a later change of the current directory does not move a root.
                // A root in a device namespace other than an ordinary extended-length drive or volume path
                // (\\?\GLOBALROOT\..., \\.\...) is no folder a file may be confined to; it is not even resolved
                string full;
                try
                {
                    full = Path.GetFullPath(root);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    throw new ArgumentException("A root is not a valid path.", nameof(roots), ex);
                }

                if (OperatingSystem.IsWindows() && RealPath.IsWindowsDeviceNamespace(full) && !RealPath.IsOrdinaryExtendedPath(full))
                {
                    throw new ArgumentException("A root must not be in a device namespace.", nameof(roots));
                }

                list.Add(new Root(full));
            }

            if (list.Count == 0)
            {
                throw new ArgumentException("At least one root is required.", nameof(roots));
            }

            _roots = [.. list];
        }

        /// <inheritdoc/>
        public override string Name => "roots";

        /// <inheritdoc/>
        internal override FileAccessDecision? PreCheck(string requestedPath)
        {
            if (!IsWrittenPathInside(requestedPath))
            {
                return FileAccessDecision.Deny("the path as written is outside the allowed roots", RootsHint);
            }

            // A path inside a root that did not exist when the policy was created (and inside no root that did) is
            // denied here, whatever other roots exist: that root allows nothing, and nothing is opened to find out
            return Array.Exists(_roots, root => root.Canonical is null && root.ContainsWrittenPath(requestedPath))
                && !Array.Exists(_roots, root => root.Canonical is not null && root.ContainsWrittenPath(requestedPath))
                    ? DeadRootDenial
                    : null;
        }

        /// <inheritdoc/>
        /// <remarks>
        ///     Every root that existed when the policy was created, as written: the open stays inside them and follows a
        ///     link only while it stays inside one. The real location of each root that the policy compares against was
        ///     captured when it was created, so a root renamed and replaced by a link later still cannot widen the policy.
        ///     The roots are named by the host, which is consent to read a file on a network share or a file system that
        ///     is not known to be local with reduced guarantees (<see cref="ContainmentPlan.AcceptReducedGuarantees"/>);
        ///     the open reports such a read.
        /// </remarks>
        internal override ContainmentPlan? PlanFor(string requestedPath, string baseDirectory) =>
            new([.. _roots.Where(root => root.Canonical is not null).Select(root => root.Lexical)], LinkMode.Within, true);

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            // Both spellings must be inside: the written path (so an outside link that points in is still refused, as the
            // pre-check refused it before the open) and the real path of the handle (so a link that leads out is refused).
            // The on-disk spelling of the written path is the one captured before the open, when there is one. The written
            // path is compared under the platform rule; the real path exactly, letter case included
            if (!IsWrittenPathInside(request.RequestedPath, request.Snapshot?.ExactRequestedPath))
            {
                return FileAccessDecision.Deny("the path as written is outside the allowed roots", RootsHint);
            }

            if (Array.Exists(_roots, root => root.ContainsRealPath(request.RealPath)))
            {
                return FileAccessDecision.Allow;
            }

            // A root that did not exist when the policy was created has no captured real location and allows nothing
            return Array.Exists(_roots, root => root.Canonical is null && root.ContainsWrittenPath(request.RequestedPath))
                ? DeadRootDenial
                : FileAccessDecision.Deny("its real path is outside the allowed roots", RootsHint);
        }

        /// <summary>
        ///     Determines whether a path as written lies inside a root, in the root's written or real spelling, under the
        ///     platform comparison (case-insensitive on Windows and macOS): the lexical pre-filter, which never allows a
        ///     file on its own.
        /// </summary>
        /// <param name="path">The full path as written.</param>
        /// <param name="exactPath">
        ///     The on-disk spelling of the path captured before the open (letter case as stored); <see langword="null"/>
        ///     when there is none (before the open, or for a request built by other code).
        /// </param>
        /// <returns><see langword="true"/> when the path is inside a root.</returns>
        private bool IsWrittenPathInside(string path, string? exactPath = null)
        {
            if (Array.Exists(_roots, root => root.ContainsWrittenPath(path)))
            {
                return true;
            }

            // A path written with short (8.3) names or in another letter case is compared in its on-disk spelling too
            // (short names exist on Windows only); without a captured spelling only the short names are expanded
            var expanded = exactPath ?? LongSpelling(path);
            return !string.Equals(expanded, path, StringComparison.Ordinal)
                && Array.Exists(_roots, root => root.ContainsWrittenPath(expanded));
        }

        /// <summary>
        ///     One root: its full path as given, and its real location in its on-disk letter case, captured once, when the
        ///     policy is created.
        /// </summary>
        /// <remarks>
        ///     The real location is never looked up again, so a root renamed and replaced by a link later (even between
        ///     the open of a file and its check) cannot widen the policy: the real path of a file is compared only with
        ///     the location captured here, exactly, letter case included, so a folder whose name differs from the root
        ///     only in letter case (on a case-sensitive folder) is outside it. A root written in another letter case on a
        ///     case-insensitive volume still works, because its location is captured in the case stored on disk. A root
        ///     that does not exist (or whose real location cannot be determined) when the policy is created has no
        ///     captured location and allows no file (fail closed), even once it is created.
        /// </remarks>
        private sealed class Root
        {
            /// <summary>
            ///     Initializes a new instance of the <see cref="Root"/> class, capturing the real location of the root in
            ///     its on-disk letter case.
            /// </summary>
            /// <param name="lexical">The full path of the root as given.</param>
            public Root(string lexical)
            {
                Lexical = lexical;
                Canonical = RealPath.TryGetFolderLocation(lexical);
            }

            /// <summary>Gets the full path of the root as given.</summary>
            public string Lexical { get; }

            /// <summary>
            ///     Gets the real location in its on-disk letter case, captured when the policy was created, or
            ///     <see langword="null"/>.
            /// </summary>
            public string? Canonical { get; }

            /// <summary>
            ///     Determines whether a path as written lies inside the root, in its given or its captured real spelling,
            ///     under the platform comparison (the lexical pre-filter only).
            /// </summary>
            /// <param name="path">The full path.</param>
            /// <returns><see langword="true"/> when it is inside.</returns>
            public bool ContainsWrittenPath(string path) =>
                RealPath.IsUnderAsWritten(path, Lexical) || (Canonical is { } canonical && RealPath.IsUnderAsWritten(path, canonical));

            /// <summary>
            ///     Determines whether a real path lies inside the real location captured when the policy was created,
            ///     comparing exactly, letter case included.
            /// </summary>
            /// <param name="path">The real path, in its on-disk letter case.</param>
            /// <returns><see langword="true"/> when it is inside.</returns>
            public bool ContainsRealPath(string path) => Canonical is { } canonical && RealPath.IsUnder(path, canonical);
        }
    }

    /// <summary>
    ///     The policy that refuses links below the folder a reference starts from (<see cref="NoSymlinks"/>).
    /// </summary>
    private sealed class NoSymlinksPolicy : FileAccessPolicy
    {
        /// <inheritdoc/>
        public override string Name => "no-symlinks";

        /// <inheritdoc/>
        internal override IEnumerable<string> AnchorsOf(string requestedPath, string baseDirectory) =>
            [AnchorOf(requestedPath, baseDirectory)];

        /// <inheritdoc/>
        /// <remarks>
        ///     The anchor is the root of a scope that refuses every link below it (the anchor itself and everything above
        ///     it are trusted), and the open walks the path from the held root handle without following links, so a link
        ///     swapped in below the anchor is refused as it is met.
        /// </remarks>
        internal override ContainmentPlan? PlanFor(string requestedPath, string baseDirectory) =>
            new([AnchorOf(requestedPath, baseDirectory)], LinkMode.Block);

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            // After an open by the resolver only what it captured before the open is used: an anchor it did not capture
            // is unknown (fail closed), and nothing is resolved by name. A request built by other code has no open in
            // progress, so the anchor and the on-disk spelling of the written path are resolved now
            var anchor = AnchorOf(request.RequestedPath, request.BaseDirectory);
            string? canonicalAnchor;
            string exactRequestedPath;
            if (request.Snapshot is { } snapshot)
            {
                snapshot.AnchorLocations.TryGetValue(anchor, out canonicalAnchor);
                exactRequestedPath = snapshot.ExactRequestedPath;
            }
            else
            {
                canonicalAnchor = RealPath.TryGetFolderLocation(anchor);
                exactRequestedPath = ExactSpelling(request.RequestedPath);
            }

            return MatchesWithoutLinks(anchor, canonicalAnchor, request.RequestedPath, exactRequestedPath, request.RealPath) switch
            {
                null => FileAccessDecision.Deny(
                    "the real path of the folder the reference starts from cannot be determined",
                    "make sure the folder exists and can be opened"),
                true => FileAccessDecision.Allow,
                false => FileAccessDecision.Deny(
                    "its real path differs from the path as written, so the path passes through a symbolic link or junction",
                    "reference the file at its real location, or use a policy that follows links"),
            };
        }

        /// <summary>
        ///     Gets the anchor of a reference: the deepest folder shared by the written path and the trusted base
        ///     directory (the origin of the chain, never a referring document's folder). It and everything above it are
        ///     trusted, so links there (macOS <c>/var</c>, an 8.3 or linked home folder) do not count. Components are
        ///     compared exactly (<see cref="RealPath.CommonAncestor"/>), so a folder that differs from the base directory's
        ///     only in letter case is not trusted as part of it.
        /// </summary>
        /// <param name="requestedPath">The full path as written.</param>
        /// <param name="baseDirectory">The trusted base directory.</param>
        /// <returns>The anchor.</returns>
        private static string AnchorOf(string requestedPath, string baseDirectory) =>
            RealPath.CommonAncestor(requestedPath, baseDirectory)
            ?? Path.GetPathRoot(requestedPath)
            ?? requestedPath;
    }

    /// <summary>
    ///     The policy that requires every part to allow a file (<see cref="Combine"/>).
    /// </summary>
    /// <param name="parts">The parts, in order of evaluation; at least two, none combined.</param>
    private sealed class CombinedPolicy(IReadOnlyList<FileAccessPolicy> parts) : FileAccessPolicy
    {
        /// <summary>
        ///     Gets the parts, in order of evaluation.
        /// </summary>
        public IReadOnlyList<FileAccessPolicy> Parts { get; } = parts;

        /// <inheritdoc/>
        public override string Name { get; } = string.Join('+', parts.Select(part => part.Name));

        /// <inheritdoc/>
        internal override bool RequiresRealPath => Parts.Any(part => part.RequiresRealPath);

        /// <inheritdoc/>
        internal override FileAccessDecision? PreCheck(string requestedPath) =>
            Parts.Select(part => part.PreCheck(requestedPath)).FirstOrDefault(decision => decision is not null);

        /// <inheritdoc/>
        internal override IEnumerable<string> AnchorsOf(string requestedPath, string baseDirectory) =>
            Parts.SelectMany(part => part.AnchorsOf(requestedPath, baseDirectory));

        /// <inheritdoc/>
        /// <remarks>
        ///     The plans of the parts are merged into one: a link is blocked when any part blocks it, and the scope is
        ///     rooted at the deepest folder that holds the written path (every part is satisfied inside it, and the links
        ///     below it are judged). Where a part's folder lies above that root, the part still judges the opened file.
        /// </remarks>
        internal override ContainmentPlan? PlanFor(string requestedPath, string baseDirectory)
        {
            var plans = Parts.Select(part => part.PlanFor(requestedPath, baseDirectory)).OfType<ContainmentPlan>().ToList();
            if (plans.Count <= 1)
            {
                return plans.FirstOrDefault();
            }

            var roots = plans.SelectMany(plan => plan.Roots).ToList();
            var deepest = roots
                .Where(root => RealPath.IsUnderAsWritten(requestedPath, root))
                .OrderByDescending(root => root.Length)
                .FirstOrDefault() ?? roots[0];

            // The consent of a policy that names its roots covers the merged root only when that root lies inside one of
            // them; a folder another part chose is never accepted with reduced guarantees on its account
            var accept = plans.Any(plan => plan.AcceptReducedGuarantees
                && plan.Roots.Any(root => RealPath.IsUnderAsWritten(deepest, root)));
            return new ContainmentPlan(
                [deepest], plans.Any(plan => plan.LinkMode == LinkMode.Block) ? LinkMode.Block : LinkMode.Within, accept);
        }

        /// <inheritdoc/>
        internal override void Collect(
            string baseDirectory, List<(FileAccessPolicy Policy, ContainmentPlan Plan)> plans, List<FileAccessPolicy> asked)
        {
            // Every part counts on its own: the scope gets the merged confinement and the other parts are asked
            foreach (var part in Parts)
            {
                part.Collect(baseDirectory, plans, asked);
            }
        }

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request)
        {
            // The first denial wins; a part that answers nothing is a failure of the policy, which the resolver denies
            foreach (var part in Parts)
            {
                var decision = part.Check(request)
                    ?? throw new InvalidOperationException($"The file-access policy '{part.Name}' returned no decision.");
                if (!decision.IsAllowed)
                {
                    return decision;
                }
            }

            return FileAccessDecision.Allow;
        }
    }

    /// <summary>
    ///     The policy backed by a function (<see cref="FromDelegate"/>).
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="check">The function.</param>
    private sealed class DelegatePolicy(string name, Func<FileAccessRequest, FileAccessDecision> check) : FileAccessPolicy
    {
        /// <inheritdoc/>
        public override string Name => name;

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request) => check(request);
    }

    /// <summary>
    ///     A policy judged from a fixed chain origin (<see cref="AnchoredAt(string)"/>).
    /// </summary>
    /// <param name="inner">The policy that decides.</param>
    /// <param name="origin">The origin given to it as the base directory of every request.</param>
    private sealed class AnchoredPolicy(FileAccessPolicy inner, string origin) : FileAccessPolicy
    {
        /// <inheritdoc/>
        public override string Name => inner.Name;

        /// <inheritdoc/>
        internal override bool RequiresRealPath => inner.RequiresRealPath;

        /// <inheritdoc/>
        internal override FileAccessDecision? PreCheck(string requestedPath) => inner.PreCheck(requestedPath);

        /// <inheritdoc/>
        /// <remarks>
        ///     The folders are those of the outer chain's origin, the same base directory <see cref="Check"/> hands to
        ///     the inner policy, so the resolver of the nested document captures exactly what the inner policy compares
        ///     against.
        /// </remarks>
        internal override IEnumerable<string> AnchorsOf(string requestedPath, string baseDirectory) =>
            inner.AnchorsOf(requestedPath, origin);

        /// <inheritdoc/>
        internal override ContainmentPlan? PlanFor(string requestedPath, string baseDirectory) =>
            inner.PlanFor(requestedPath, origin);

        /// <inheritdoc/>
        internal override FileAccessPolicy AnchoredAt(string origin)
        {
            // The outermost origin wins: a nested document never moves the anchor of its outer chain
            ArgumentNullException.ThrowIfNull(origin);
            return this;
        }

        /// <inheritdoc/>
        public override FileAccessDecision Check(FileAccessRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            return inner.Check(request with { BaseDirectory = origin });
        }
    }
}
