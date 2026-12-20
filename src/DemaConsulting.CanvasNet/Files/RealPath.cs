using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     How a file-access policy wants a file opened: the folders the open is confined to and what it does with a
///     symbolic link or junction, which the open gives to a FileScope scope.
/// </summary>
/// <param name="Roots">The folders, as written; at least one. The folder of a root may itself be a link (it is trusted).</param>
/// <param name="LinkMode">
///     <see cref="LinkMode.Within"/> follows a link that stays inside a root and refuses one that leaves it;
///     <see cref="LinkMode.Block"/> refuses every link below a root.
/// </param>
/// <param name="AcceptReducedGuarantees">
///     <see langword="true"/> when the host named the roots itself (an allowed root of <c>UnderRoots</c>), which counts as
///     consent to read a file on a network share or a file system FileScope does not know to be local with reduced
///     guarantees; the open then retries a scope that was refused for that reason with the guarantees accepted. Without
///     it (<c>NoSymlinks</c> alone, whose folder is only where a reference starts) such a root fails closed.
/// </param>
internal sealed record ContainmentPlan(IReadOnlyList<string> Roots, LinkMode LinkMode, bool AcceptReducedGuarantees = false);

/// <summary>
///     Why an open did not deliver a file.
/// </summary>
internal enum OpenFailure
{
    /// <summary>The file was opened.</summary>
    None,

    /// <summary>The file (or a folder above it) does not exist, a dangling link included: the next candidate is tried.</summary>
    Missing,

    /// <summary>The entry exists but is not a regular file (a directory, a device, a named pipe).</summary>
    NotRegularFile,

    /// <summary>The scope refused the file: outside the roots, a refused link, a hard link, or a file system it cannot confine.</summary>
    Refused,

    /// <summary>The scope refused the path itself (a path form it never opens).</summary>
    InvalidPath,

    /// <summary>The operating system refused or failed the open of an existing file.</summary>
    Unreadable,
}

/// <summary>
///     The outcome of opening one file through FileScope.
/// </summary>
/// <param name="File">The opened file when <paramref name="Failure"/> is <see cref="OpenFailure.None"/>; the caller disposes it.</param>
/// <param name="Failure">What went wrong, or <see cref="OpenFailure.None"/>.</param>
/// <param name="Reason">For <see cref="OpenFailure.Refused"/>, the reason phrase; it names no host path.</param>
/// <param name="Hint">For <see cref="OpenFailure.Refused"/>, the one fix suggested, or <see langword="null"/>.</param>
/// <param name="Cause">The underlying exception of a failure, if any.</param>
/// <param name="ReducedGuarantees">
///     <see langword="true"/> when the file was opened with reduced guarantees (it, or a root, is on a network share or a
///     file system that is not known to be local, and the plan accepted that).
/// </param>
internal sealed record OpenAttempt(
    ScopedFile? File, OpenFailure Failure, string? Reason, string? Hint, Exception? Cause, bool ReducedGuarantees = false)
{
    /// <summary>
    ///     Creates the attempt of a file that was opened.
    /// </summary>
    /// <param name="file">The opened file.</param>
    /// <returns>The attempt.</returns>
    public static OpenAttempt Opened(ScopedFile file) => new(file, OpenFailure.None, null, null, null, file.ReducedGuarantees);

    /// <summary>
    ///     Creates the attempt of a failure.
    /// </summary>
    /// <param name="failure">The failure.</param>
    /// <param name="cause">The underlying exception, if any.</param>
    /// <param name="reason">The reason phrase of a refusal.</param>
    /// <param name="hint">The hint of a refusal.</param>
    /// <returns>The attempt.</returns>
    public static OpenAttempt Failed(OpenFailure failure, Exception? cause = null, string? reason = null, string? hint = null) =>
        new(null, failure, reason, hint, cause);
}

/// <summary>
///     The operating-system facts of the Files subsystem, obtained through FileScope: the open of a referenced file
///     with a link policy, the real path of the open file, the real location of a folder, and the on-disk spelling of
///     a path. The path text rules and comparisons are in <c>RealPath.Paths.cs</c>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why it exists.</b> A decision about a file is only free of races when it is made about the file that will
///         be read: the real path must come from the <b>open handle</b>, not from the name, which another process can
///         change between a check and the open. FileScope provides that: <c>Scope.OpenRead</c> opens a regular file,
///         reports its final path from the handle, and, in a contained scope, walks the path one name at a time from a
///         held root handle without following links and decides on the opened handle, so a link swapped in
///         concurrently cannot redirect the open outside the roots. This unit maps the refusals of the scope to the
///         failures of the Files subsystem and keeps no P/Invoke code of its own.
///     </para>
///     <para>
///         <b>What a scope adds.</b> A contained scope also refuses a hard-linked file (a hard link inside a root can
///         name a file outside every root), an entry on a network share or a file system it does not know to be local,
///         and a folder of another mounted file system inside a root; a scope is never created with reduced guarantees
///         here, so a policy that confines files fails closed where it cannot give them.
///     </para>
///     <para>
///         All members are thread-safe: each call creates and disposes its own scope, so no root handle outlives the
///         call (a root folder can be deleted as soon as the file is closed).
///     </para>
/// </remarks>
internal static partial class RealPath
{
    /// <summary>The hint of a refusal that a policy that follows links does not make.</summary>
    private const string LinkHint = "reference the file at its real location, or use a policy that follows links";

    /// <summary>The hint of a refusal for a network share or a file system that is not known to be local.</summary>
    private const string NetworkHint =
        "name the share folder as an allowed root (--file-access roots,no-symlinks --allow-root <folder>, or FileAccessPolicy.UnderRoots) to read it with reduced guarantees, or use the default policy (--file-access any)";

    /// <summary>
    ///     Opens a regular file for reading through a FileScope scope, and reports the file or the reason it was not
    ///     delivered. A scope that follows links and enforces no roots is used when there is no plan.
    /// </summary>
    /// <remarks>
    ///     The path is a full path as written (<c>.</c> and <c>..</c> collapsed). The stream of the returned file reads
    ///     the entry that was opened and checked, so what happens to the name later does not change what is read.
    /// </remarks>
    /// <param name="fullPath">The full path of the file.</param>
    /// <param name="plan">The confinement the policy asks for, or <see langword="null"/> for a trusted open.</param>
    /// <param name="hooks">The test seam that creates the scope, or <see langword="null"/> (production code passes none).</param>
    /// <returns>The attempt; the caller disposes <see cref="OpenAttempt.File"/>.</returns>
    internal static OpenAttempt Open(string fullPath, ContainmentPlan? plan, FileOpenHooks? hooks = null)
    {
        Scope scope;
        try
        {
            scope = CreateScope(plan, hooks);
        }
        catch (PathAccessException ex) when (ex.Fault == PathFault.NetworkRefused)
        {
            // The scope was refused for a root on a network share or a file system it does not know to be local, and the
            // plan did not name that root itself (NoSymlinks alone): nothing can be guaranteed, so the file is refused,
            // after the entry is told apart as for every refusal
            return Classify(fullPath) ?? OpenAttempt.Failed(
                OpenFailure.Refused,
                ex,
                "the folder the reference starts from is on a network share or a file system that is not known to be local, so it cannot be confined",
                NetworkHint);
        }
        catch (Exception ex) when (ex is PathException or PathAccessException)
        {
            // The scope could not be created: a root that does not exist, or one the scope cannot confine (a network
            // share or a file system it does not know to be local: on macOS only APFS volumes are, so a root such as
            // /dev cannot be). The policy cannot be applied, so a file is refused; what the entry is (missing, not a file)
            // is still told, as for every refusal
            return Classify(fullPath) ?? OpenAttempt.Failed(
                OpenFailure.Refused,
                ex,
                "the allowed folder cannot be confined: it does not exist or is not on a known local file system",
                "use an existing folder on a local file system as the allowed root");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Classify(fullPath) ?? OpenAttempt.Failed(
                OpenFailure.Refused,
                ex,
                "the allowed folder cannot be opened to confine the file",
                "use an existing folder the process can open as the allowed root");
        }

        using (scope)
        {
            try
            {
                return OpenAttempt.Opened(scope.OpenRead(fullPath));
            }
            catch (FileNotFoundException)
            {
                // The file is missing (a dangling link included): the next candidate is tried
                return OpenAttempt.Failed(OpenFailure.Missing);
            }
            catch (DirectoryNotFoundException)
            {
                return OpenAttempt.Failed(OpenFailure.Missing);
            }
            catch (PathAccessException ex) when (ex.Fault == PathFault.NotRegularFile)
            {
                return OpenAttempt.Failed(OpenFailure.NotRegularFile, ex);
            }
            catch (PathAccessException ex)
            {
                // A refusal never hides what the entry is: a link that leads nowhere is a missing file and a directory or
                // device is not a file under every policy, whatever the scope would have refused about it
                return Classify(fullPath) ?? Refusal(ex);
            }
            catch (PathException ex)
            {
                return OpenAttempt.Failed(OpenFailure.InvalidPath, ex);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Any other failure to open an existing file is a located read failure that ends the search
                return OpenAttempt.Failed(OpenFailure.Unreadable, ex);
            }
        }
    }

    /// <summary>
    ///     Gets the real location of an existing folder in the letter case stored on disk (a linked folder reports its
    ///     target).
    /// </summary>
    /// <remarks>
    ///     FileScope reads a folder to resolve it, so a folder the process may search but not read (execute-only on Linux
    ///     and macOS) has no location here; the policies treat a folder without a location as unknown and fail closed.
    /// </remarks>
    /// <param name="fullPath">The full path of the folder.</param>
    /// <returns>The real location, or <see langword="null"/> when the folder does not exist, is not a folder or cannot be resolved.</returns>
    internal static string? TryGetFolderLocation(string fullPath)
    {
        try
        {
            // FileScope resolves the real path; a folder that may be searched but not read (execute-only) cannot be
            // resolved by it and has no location here (the caller then fails closed)
            using var scope = Scope.Trusted(ScopeBase);
            return scope.TryGetRealPath(fullPath, out var real, out _) && Directory.Exists(real) ? real : null;
        }
        catch (Exception ex) when (ex is PathException or PathAccessException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Gets the on-disk spelling of a full path: every component in the letter case stored on disk. Resolves by name,
    ///     so it is called before a file is opened; it only rewrites the text a real path is compared with.
    /// </summary>
    /// <remarks>
    ///     A path with a component that does not exist, that matches several entries ignoring case, or whose folder
    ///     cannot be listed is returned as written, with the short (8.3) names that exist expanded by the framework (it
    ///     can then only fail to match).
    /// </remarks>
    /// <param name="fullPath">The full path.</param>
    /// <returns>The on-disk spelling, or the path as written.</returns>
    internal static string ExactSpelling(string fullPath)
    {
        // The short (8.3) names that exist are expanded first, which FileScope does not do (a contained scope refuses a
        // short name), so the spelling starts from the long names
        var expanded = OperatingSystem.IsWindows() && fullPath.Contains('~', StringComparison.Ordinal)
            ? ExpandShortNames(fullPath)
            : fullPath;
        try
        {
            return FsPath.GetOnDiskCase(expanded);
        }
        catch (Exception ex) when (ex is PathException or IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            return expanded;
        }
    }

    /// <summary>
    ///     Expands the short (8.3) names of an existing Windows path into their long spelling. The framework does it when
    ///     it makes a path full (it asks the file system for the long name of a path that contains a <c>~</c>), which is
    ///     the one place managed code reaches that fact; a component that does not exist stays as written.
    /// </summary>
    /// <param name="fullPath">The full path.</param>
    /// <returns>The long spelling, or the path as written when it cannot be expanded.</returns>
    internal static string ExpandShortNames(string fullPath)
    {
        try
        {
            return Path.GetFullPath(fullPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return fullPath;
        }
    }

    /// <summary>
    ///     Creates the scope of one open. A scope that FileScope refuses because a root is on a network share or a file
    ///     system it does not know to be local is created again with the guarantees accepted when the plan names its roots
    ///     itself (the host's own choice of the root is the consent); every other refusal is raised as it is. A scope that
    ///     needs no such acceptance is never created with it, so local roots keep every guarantee.
    /// </summary>
    /// <param name="plan">The confinement, or <see langword="null"/> for a trusted scope.</param>
    /// <param name="hooks">The test seam that creates the scope, or <see langword="null"/>.</param>
    /// <returns>The scope; the caller disposes it.</returns>
    private static Scope CreateScope(ContainmentPlan? plan, FileOpenHooks? hooks)
    {
        if (plan is null)
        {
            return Scope.Trusted(ScopeBase);
        }

        try
        {
            return Build(plan, false, hooks);
        }
        catch (PathAccessException ex) when (plan.AcceptReducedGuarantees && ex.Fault == PathFault.NetworkRefused)
        {
            return Build(plan, true, hooks);
        }
    }

    /// <summary>
    ///     Builds a contained scope of a plan.
    /// </summary>
    /// <param name="plan">The confinement.</param>
    /// <param name="acceptReducedGuarantees">Whether the scope accepts reduced guarantees.</param>
    /// <param name="hooks">The test seam that creates the scope, or <see langword="null"/>.</param>
    /// <returns>The scope.</returns>
    private static Scope Build(ContainmentPlan plan, bool acceptReducedGuarantees, FileOpenHooks? hooks)
    {
        if (hooks?.CreateScope is { } create)
        {
            return create(plan, acceptReducedGuarantees);
        }

        if (!acceptReducedGuarantees)
        {
            return Scope.Contained(ScopeBase, plan.Roots, plan.LinkMode);
        }

        return Scope.Create(new ScopeOptions
        {
            BaseDirectory = ScopeBase,
            Roots = plan.Roots,
            LinkMode = plan.LinkMode,
            AcceptReducedGuarantees = true,
        });
    }

    /// <summary>
    ///     Gets the base folder of every scope: the root of the system drive (<c>/</c> elsewhere). Every path given to a
    ///     scope is a full path, so the base is never used to resolve one; it only has to be fully qualified and an
    ///     ordinary path whatever device-namespace form a file's path has, and the process working directory is never
    ///     read.
    /// </summary>
    private static string ScopeBase { get; } =
        OperatingSystem.IsWindows() ? Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\" : "/";

    /// <summary>
    ///     Gets the real path of a file or folder by name, for the diagnostics of a refusal only: a decision is never made
    ///     from it, because the name may name something else by the time it is used.
    /// </summary>
    /// <param name="fullPath">The full path.</param>
    /// <returns>The real path, or <see langword="null"/> when it cannot be resolved.</returns>
    internal static string? TryGetRealPathForDiagnostics(string fullPath)
    {
        try
        {
            using var scope = Scope.Trusted(ScopeBase);
            return scope.TryGetRealPath(fullPath, out var real, out _) ? real : null;
        }
        catch (Exception ex) when (ex is PathException or PathAccessException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Finds out, after a scope refused a path, whether the entry is missing or is not a regular file, which is the
    ///     answer under every policy (a dangling link is a missing file; a directory or a device is not a file). The
    ///     entry is queried for its facts only, through a scope that follows links and enforces no roots: nothing is read
    ///     and nothing is opened beyond the query, and a file that does exist stays a refusal.
    /// </summary>
    /// <param name="fullPath">The full path as written.</param>
    /// <returns>
    ///     <see cref="OpenFailure.Missing"/> or <see cref="OpenFailure.NotRegularFile"/>, or <see langword="null"/> when
    ///     the entry is a regular file or cannot be told.
    /// </returns>
    private static OpenAttempt? Classify(string fullPath)
    {
        try
        {
            using var scope = Scope.Trusted(ScopeBase);
            if (scope.TryGetInfo(fullPath, out var info, out _))
            {
                return info is not null && info.Kind != EntryKind.File ? OpenAttempt.Failed(OpenFailure.NotRegularFile) : null;
            }

            // No facts and no exception: the entry cannot be reached (a link that leads nowhere), unless the scope refuses
            // the path, which it reports by throwing
            return scope.Exists(fullPath) ? null : OpenAttempt.Failed(OpenFailure.Missing);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return OpenAttempt.Failed(OpenFailure.Missing);
        }
        catch (Exception ex) when (ex is PathException or PathAccessException or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Maps the refusal of a scope to the reason phrase and hint of a denial. The phrases name no host path.
    /// </summary>
    /// <param name="ex">The refusal.</param>
    /// <returns>The attempt.</returns>
    private static OpenAttempt Refusal(PathAccessException ex) => ex.Fault switch
    {
        PathFault.OutsideRoots => OpenAttempt.Failed(
            OpenFailure.Refused,
            ex,
            "its real path is outside the allowed roots",
            "add the folder the file is in to the allowed roots"),
        PathFault.LinkRefused => OpenAttempt.Failed(
            OpenFailure.Refused,
            ex,
            "its real path differs from the path as written, so the path passes through a symbolic link or junction",
            LinkHint),
        PathFault.HardLinkRefused => OpenAttempt.Failed(
            OpenFailure.Refused,
            ex,
            "the file has more than one hard link, so it may be another name for a file outside the allowed folders",
            "reference a copy of the file, or use a policy that does not confine files"),
        PathFault.NetworkRefused => OpenAttempt.Failed(
            OpenFailure.Refused,
            ex,
            "the file is on a network share or on a file system that is not known to be local, so its folders cannot be confined",
            NetworkHint),
        PathFault.MountCrossing => OpenAttempt.Failed(
            OpenFailure.Refused,
            ex,
            "the file is on another mounted file system than the folder it is in",
            "use files on a local file system inside the allowed folders"),
        _ => OpenAttempt.Failed(OpenFailure.Refused, ex, "the file-access scope refused the file", null),
    };
}
