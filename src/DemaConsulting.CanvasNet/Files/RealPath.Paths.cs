using System.Text;

namespace DemaConsulting.CanvasNet.Files;

/// <summary>
///     The path rules of the Files subsystem that are plain text and managed code: the exact comparison of real paths,
///     the lexical comparison of paths as written, the shared folder of two paths, the Windows device names and
///     namespaces, and the classification of a Windows network location. The operating-system facts of an open file
///     come from FileScope (see <c>RealPath.cs</c>); nothing here touches the file system except
///     <see cref="IsNetworkLocation"/>, which asks the drive type of a mapped drive.
/// </summary>
/// <remarks>
///     <para>
///         <b>Exact comparison.</b> Real paths are compared exactly, letter case included, on every platform
///         (<see cref="IsUnder(string, string)"/>, <see cref="PathsEqual"/>), because a folder may be case-sensitive
///         even on Windows and macOS. A real path is compared in the letter case stored on disk, which is the spelling
///         FileScope reports for an open file (<c>ScopedFile.FinalPath</c>). Only paths as written are compared under
///         the platform rule (<see cref="PathComparison"/>). FileScope's own lexical comparison (<c>FsPath.IsUnder</c>)
///         follows the platform rule, so it cannot replace these exact rules.
///     </para>
///     <para>
///         All members are thread-safe.
///     </para>
/// </remarks>
internal static partial class RealPath
{
    /// <summary>The directory separators accepted when a path is split into components.</summary>
    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>
    ///     Gets the comparison under which two paths <b>as written</b> are taken to name the same place on this platform:
    ///     case-insensitive on Windows and macOS (their default file systems), ordinal elsewhere.
    /// </summary>
    /// <remarks>
    ///     Used only for written paths (the lexical pre-check of a policy, Windows drive roots); never for a decision
    ///     about a real path, which is compared exactly (see <see cref="IsUnder"/>), and never for cache keys, which are
    ///     ordinal (two spellings that differ in letter case may name two files), because a folder may be
    ///     case-sensitive even on Windows and macOS.
    /// </remarks>
    internal static StringComparison PathComparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    ///     Determines whether two real paths name the same location, comparing them exactly (letter case included); on
    ///     macOS both are compared in the composed Unicode form. A trailing directory separator does not matter.
    /// </summary>
    /// <param name="left">A full path.</param>
    /// <param name="right">Another full path.</param>
    /// <returns><see langword="true"/> when they are the same.</returns>
    internal static bool PathsEqual(string left, string right) =>
        string.Equals(
            Normalize(Path.TrimEndingDirectorySeparator(left)),
            Normalize(Path.TrimEndingDirectorySeparator(right)),
            StringComparison.Ordinal);

    /// <summary>
    ///     Determines whether a real path is a folder or lies below it, comparing exactly (letter case included); the
    ///     boundary is a directory separator, so a sibling whose name merely starts with the folder's name is not below
    ///     it. This is the test every file-access decision about a real path uses.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <param name="root">The full path of the folder.</param>
    /// <returns><see langword="true"/> when <paramref name="path"/> is <paramref name="root"/> or below it.</returns>
    internal static bool IsUnder(string path, string root) => IsSameOrBelow(path, root, StringComparison.Ordinal);

    /// <summary>
    ///     Determines whether a path as written is a folder or lies below it under the platform comparison
    ///     (<see cref="PathComparison"/>), with the same separator boundary as <see cref="IsUnder(string, string)"/>.
    /// </summary>
    /// <remarks>
    ///     Only for the lexical pre-check of a written path, which refuses a path outside every allowed folder before
    ///     anything is opened; it never allows a file on its own, because the real path is always checked exactly
    ///     after the open.
    /// </remarks>
    /// <param name="path">The full path as written.</param>
    /// <param name="root">The full path of the folder.</param>
    /// <returns><see langword="true"/> when <paramref name="path"/> is <paramref name="root"/> or below it.</returns>
    internal static bool IsUnderAsWritten(string path, string root) => IsSameOrBelow(path, root, PathComparison);

    /// <summary>
    ///     Determines whether any component of a path is a name Windows reserves for a device, so that opening the path
    ///     could reach the device instead of a file.
    /// </summary>
    /// <remarks>
    ///     A pure text check, so it gives the same answer on every platform; the resolvers apply it on Windows only. The
    ///     root of the path is not a component.
    /// </remarks>
    /// <param name="path">The path, with forward or backward slashes.</param>
    /// <returns><see langword="true"/> when a component is a reserved device name.</returns>
    internal static bool HasWindowsDeviceName(string path)
    {
        var root = Path.IsPathRooted(path) ? Path.GetPathRoot(path) ?? string.Empty : string.Empty;
        return path[root.Length..]
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Any(IsWindowsDeviceName);
    }

    /// <summary>
    ///     Determines whether one path component is a name Windows reserves for a device: <c>CON</c>, <c>PRN</c>,
    ///     <c>AUX</c>, <c>NUL</c>, <c>COM0</c>-<c>COM9</c>, <c>LPT0</c>-<c>LPT9</c>, <c>COM</c> or <c>LPT</c> with a
    ///     superscript 1, 2 or 3, <c>CONIN$</c> and <c>CONOUT$</c>, in any letter case. Windows ignores what follows the
    ///     name, so an extension (<c>NUL.txt</c>), trailing spaces or dots (<c>NUL .</c>) and a stream suffix
    ///     (<c>NUL:</c>) still name the device.
    /// </summary>
    /// <remarks>
    ///     FileScope's <c>PortableName.IsValid</c> refuses the same reserved names but also every other character a
    ///     portable name may not have and does not know <c>CONIN$</c> and <c>CONOUT$</c> or a stream suffix, so it cannot
    ///     replace this text rule.
    /// </remarks>
    /// <param name="component">The path component.</param>
    /// <returns><see langword="true"/> when it is a reserved device name.</returns>
    internal static bool IsWindowsDeviceName(string component)
    {
        // The name is what precedes a stream suffix and an extension, without trailing spaces
        var name = component;
        var colon = name.IndexOf(':', StringComparison.Ordinal);
        name = colon >= 0 ? name[..colon] : name;
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        name = (dot >= 0 ? name[..dot] : name).TrimEnd(' ');
        return name.Length switch
        {
            3 => name.Equals("CON", StringComparison.OrdinalIgnoreCase)
                || name.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                || name.Equals("AUX", StringComparison.OrdinalIgnoreCase)
                || name.Equals("NUL", StringComparison.OrdinalIgnoreCase),
            4 => (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                && (char.IsAsciiDigit(name[3]) || name[3] is '\u00B9' or '\u00B2' or '\u00B3'),
            _ => name.Equals("CONIN$", StringComparison.OrdinalIgnoreCase)
                || name.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    ///     Determines whether a full path is in a Windows device namespace: the Win32 device namespace (<c>\\.\</c>), an
    ///     extended-length path (<c>\\?\</c>), or the NT object namespace (<c>\??\</c>), with either slash.
    /// </summary>
    /// <remarks>A pure text check; the resolvers apply it on Windows only.</remarks>
    /// <param name="path">The full path.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsWindowsDeviceNamespace(string path) =>
        path.Length >= 4
        && path[0] is '\\' or '/'
        && path[1] is '\\' or '/' or '?'
        && path[2] is '.' or '?'
        && path[3] is '\\' or '/';

    /// <summary>
    ///     Determines whether a full path is an ordinary extended-length path: <c>\\?\</c> followed by a drive
    ///     (<c>\\?\C:\docs</c>) or a volume GUID (<c>\\?\Volume{GUID}\docs</c>). These name a file on a local volume with
    ///     no device names mapped; every other extended-length or device-namespace root (<c>\\?\GLOBALROOT\</c>,
    ///     <c>\\?\UNC\</c>, <c>\\?\pipe\</c>, <c>\\.\</c>, <c>\??\</c>) is not ordinary.
    /// </summary>
    /// <remarks>A pure text check, the one rule both resolvers use to exempt an extended-length directory.</remarks>
    /// <param name="path">The full path.</param>
    /// <returns><see langword="true"/> when it is an ordinary extended-length path.</returns>
    internal static bool IsOrdinaryExtendedPath(string path)
    {
        if (!path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return false;
        }

        // A drive: \\?\X: alone or followed by a backslash
        var rest = path.AsSpan(4);
        if (rest.Length >= 2 && char.IsAsciiLetter(rest[0]) && rest[1] == ':')
        {
            return rest.Length == 2 || rest[2] == '\\';
        }

        // A volume: \\?\Volume{GUID} alone or followed by a backslash
        const string VolumePrefix = "Volume{";
        const int GuidLength = 36;
        var close = VolumePrefix.Length + GuidLength;
        return rest.StartsWith(VolumePrefix, StringComparison.OrdinalIgnoreCase)
            && rest.Length > close
            && rest[close] == '}'
            && Guid.TryParseExact(rest.Slice(VolumePrefix.Length, GuidLength), "D", out _)
            && (rest.Length == close + 1 || rest[close + 1] == '\\');
    }

    /// <summary>
    ///     Gets the deepest folder that two full paths share, comparing whole components exactly (letter case included);
    ///     only the roots are compared under the platform rule (a Windows drive letter names the same drive in either
    ///     letter case).
    /// </summary>
    /// <remarks>
    ///     The components are compared exactly because the result is a trusted folder (the anchor of the no-symlinks
    ///     rule): on a case-sensitive folder <c>ALLOWED</c> and <c>allowed</c> are two folders, and only a folder that
    ///     really is an ancestor of both paths may be trusted. Two spellings that differ only in letter case therefore
    ///     share a shallower folder, which trusts less (fail closed).
    /// </remarks>
    /// <param name="first">A full path.</param>
    /// <param name="second">Another full path.</param>
    /// <returns>The shared folder, or <see langword="null"/> when the paths are on different roots (Windows drives).</returns>
    internal static string? CommonAncestor(string first, string second)
    {
        var root = Path.GetPathRoot(first);
        if (string.IsNullOrEmpty(root) || !string.Equals(root, Path.GetPathRoot(second), PathComparison))
        {
            return null;
        }

        var firstParts = first[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var secondParts = second[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var count = 0;
        while (count < firstParts.Length && count < secondParts.Length
            && string.Equals(firstParts[count], secondParts[count], StringComparison.Ordinal))
        {
            count++;
        }

        return count == 0 ? root : Path.Join(root, string.Join(Path.DirectorySeparatorChar, firstParts, 0, count));
    }

    /// <summary>
    ///     Determines whether a full path is a network location on Windows: a UNC path (<c>\\server\share</c> or
    ///     <c>\\?\UNC\server\share</c>), or a path on a mapped network drive (also as <c>\\?\Z:\</c>). A mapped network
    ///     drive is a network location, so a host working on <c>Z:\</c> keeps working when its files are compared with
    ///     their real paths (which name the share). Any other device-namespace path (<c>\\.\</c>, a volume GUID,
    ///     <c>\\?\GLOBALROOT\</c>) and a local drive are not. Always <see langword="false"/> on other systems.
    /// </summary>
    /// <remarks>
    ///     FileScope reports a network share or an unknown file system only as a refusal of a contained scope
    ///     (<c>PathFault.NetworkRefused</c>); it offers no query of the file-system type of a path, which the trusted
    ///     reference resolver needs to refuse a local path whose opened file lies on a share.
    /// </remarks>
    /// <param name="fullPath">The full path.</param>
    /// <returns><see langword="true"/> when the path is a network location.</returns>
    internal static bool IsNetworkLocation(string fullPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        // An ordinary extended-length path on a drive is classified by its drive, and \\?\UNC\ is a share
        if (fullPath.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IsOrdinaryExtendedPath(fullPath))
        {
            fullPath = fullPath[4..];
        }

        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return fullPath.Length > 2 && fullPath[2] != '.' && fullPath[2] != '?';
        }

        // A drive is asked for its type; a drive that cannot be asked is treated as local (the real path then decides)
        var root = Path.GetPathRoot(fullPath);
        if (root is not { Length: 3 } || root[1] != ':')
        {
            return false;
        }

        try
        {
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Determines whether a path is a folder or lies below it: equal to the folder once a trailing separator is
    ///     removed, or starting with the folder followed by a directory separator.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <param name="root">The full path of the folder.</param>
    /// <param name="comparison">The comparison: ordinal for real paths, the platform's for written paths.</param>
    /// <returns><see langword="true"/> when <paramref name="path"/> is <paramref name="root"/> or below it.</returns>
    private static bool IsSameOrBelow(string path, string root, StringComparison comparison)
    {
        // A root keeps its separator (C:\ and / stay whole), so the boundary is the root itself or the root and a separator
        var normalizedPath = Normalize(path);
        var normalizedRoot = Normalize(root);
        if (string.Equals(
                Path.TrimEndingDirectorySeparator(normalizedPath), Path.TrimEndingDirectorySeparator(normalizedRoot), comparison))
        {
            return true;
        }

        var boundary = Path.EndsInDirectorySeparator(normalizedRoot) ? normalizedRoot : normalizedRoot + Path.DirectorySeparatorChar;
        return normalizedPath.StartsWith(boundary, comparison);
    }

    /// <summary>
    ///     Brings a path into the composed Unicode form on macOS, whose file systems may hand back decomposed names;
    ///     elsewhere returns it unchanged.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The normalized path.</returns>
    private static string Normalize(string path) =>
        OperatingSystem.IsMacOS() && !path.IsNormalized(NormalizationForm.FormC) ? path.Normalize(NormalizationForm.FormC) : path;
}
