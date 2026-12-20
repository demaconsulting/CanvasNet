using System.Diagnostics;
using DemaConsulting.CanvasNet.Files;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Helpers for the tests of <see cref="FileReferenceResolver"/>, <see cref="FileAccessPolicy"/> and the real-path
///     unit: removing a directory link, creating a named pipe, finding a short (8.3) path, and a policy that records the
///     requests it is asked about.
/// </summary>
internal static class FileTestSupport
{
    /// <summary>The reason given when a test needs a Windows-only capability on another system.</summary>
    public const string WindowsOnly = "This scenario exists only on Windows.";

    /// <summary>The reason given when a test needs a Linux or macOS capability on another system.</summary>
    public const string UnixOnly = "This scenario exists only on Linux and macOS.";

    /// <summary>The reason given when a permission test runs where permissions are not enforced (as root).</summary>
    public const string PermissionsNotEnforced = "Folder permissions are not enforced for this user (running as root).";

    /// <summary>The reason given when a test needs a folder that ignores letter case (Windows and macOS defaults).</summary>
    public const string CaseInsensitiveOnly = "This scenario needs a temporary folder that ignores letter case.";

    /// <summary>The reason given when a test needs a folder that compares letter case (the Linux default).</summary>
    public const string CaseSensitiveOnly = "This scenario needs a temporary folder that compares letter case.";

    /// <summary>
    ///     Makes a folder execute-only for its owner (mode 0100: it may be searched but not listed) on Linux and macOS.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <returns>
    ///     <see langword="true"/> when listing the folder is now refused; <see langword="false"/> on Windows or where
    ///     permissions are not enforced (a process running as root).
    /// </returns>
    public static bool TryMakeExecuteOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        File.SetUnixFileMode(path, UnixFileMode.UserExecute);
        try
        {
            _ = Directory.EnumerateFileSystemEntries(path).Any();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    ///     Gives the owner full access to a folder again (mode 0700) on Linux and macOS, so it can be deleted.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    public static void RestoreOwnerAccess(string path)
    {
        if (!OperatingSystem.IsWindows() && Directory.Exists(path))
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>
    ///     Removes every permission from a file (mode 0) on Linux and macOS, so that opening it for reading is refused.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>
    ///     <see langword="true"/> when opening the file is now refused; <see langword="false"/> on Windows or where
    ///     permissions are not enforced (a process running as root), in which case the permissions are restored.
    /// </returns>
    public static bool TryMakeUnreadable(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        File.SetUnixFileMode(path, UnixFileMode.None);
        try
        {
            using var stream = File.OpenRead(path);
            RestoreReadable(path);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    ///     Gives the owner read and write access to a file again (mode 0600) on Linux and macOS, so it can be deleted.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    public static void RestoreReadable(string path)
    {
        if (!OperatingSystem.IsWindows() && File.Exists(path))
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    ///     Removes a directory link (a symbolic link or a junction) without touching its target.
    /// </summary>
    /// <param name="link">The full path of the link.</param>
    public static void RemoveDirectoryLink(string link)
    {
        // On Windows a junction or directory link is removed like an empty directory; on Unix a symbolic link is a file
        if (OperatingSystem.IsWindows())
        {
            Directory.Delete(link);
        }
        else
        {
            File.Delete(link);
        }
    }

    /// <summary>
    ///     Creates a directory link, or skips the test when the host cannot create one (not expected on CI: Windows falls
    ///     back to a junction, which needs no privilege).
    /// </summary>
    /// <param name="link">The full path of the link to create.</param>
    /// <param name="target">The full path of the existing target directory.</param>
    public static void CreateDirectoryLinkOrSkip(string link, string target)
    {
        if (!SandboxLinkSupport.TryCreateDirectoryLink(link, target, out var reason))
        {
            Assert.Skip("Directory links cannot be created in this environment: " + reason);
        }
    }

    /// <summary>
    ///     Creates a named pipe (FIFO) with <c>mkfifo</c> (Linux and macOS).
    /// </summary>
    /// <param name="path">The full path of the pipe.</param>
    /// <returns>An empty string on success, otherwise the reason it failed.</returns>
    public static string CreateFifo(string path)
    {
        var info = new ProcessStartInfo("mkfifo")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add(path);
        using var process = Process.Start(info);
        if (process is null)
        {
            return "mkfifo could not be started";
        }

        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? string.Empty : "mkfifo failed: " + error;
    }

    /// <summary>
    ///     Gets the short (8.3) spelling of an existing Windows path through the command interpreter.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The short spelling, or <see langword="null"/> when it cannot be determined.</returns>
    public static string? TryGetShortPath(string path)
    {
        // The command line is passed as written: cmd.exe does not understand the escaped quotes of an argument list
        var info = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            Arguments = $"/c for %I in (\"{path}\") do @echo %~sI",
        };
        using var process = Process.Start(info);
        if (process is null)
        {
            return null;
        }

        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 && output.Length > 0 ? output : null;
    }

    /// <summary>
    ///     Gets the volume GUID path (<c>\\?\Volume{GUID}\</c>) of the drive of an existing Windows path through
    ///     <c>mountvol</c>.
    /// </summary>
    /// <param name="path">The full path on a drive.</param>
    /// <returns>The volume GUID path with its trailing backslash, or <see langword="null"/> when it cannot be determined.</returns>
    public static string? TryGetVolumeGuidPath(string path)
    {
        var info = new ProcessStartInfo("mountvol.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Arguments = $"{Path.GetPathRoot(path)} /L",
        };
        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 && RealPath.IsOrdinaryExtendedPath(output) && output.EndsWith('\\') ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Gets the real location of a directory in its on-disk letter case, as the policies compare it.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The real location.</returns>
    public static string Canonical(string path)
    {
        var canonical = RealPath.TryGetFolderLocation(Path.GetFullPath(path));
        Assert.NotNull(canonical);
        return canonical;
    }

    /// <summary>
    ///     Determines whether names in a folder are compared ignoring letter case (the default on Windows and macOS), by
    ///     creating a probe file and looking for it in upper case. Nothing about the file system is changed.
    /// </summary>
    /// <param name="folder">The full path of an existing, writable folder.</param>
    /// <returns><see langword="true"/> when the folder ignores letter case.</returns>
    public static bool IsCaseInsensitive(string folder)
    {
        var probe = Path.Join(folder, "case-probe");
        File.WriteAllText(probe, "probe");
        try
        {
            return File.Exists(Path.Join(folder, "CASE-PROBE"));
        }
        finally
        {
            File.Delete(probe);
        }
    }

    /// <summary>
    ///     Skips the test unless names in a folder are compared ignoring letter case.
    /// </summary>
    /// <param name="folder">The full path of an existing, writable folder.</param>
    public static void RequireCaseInsensitive(string folder)
    {
        if (!IsCaseInsensitive(folder))
        {
            Assert.Skip(CaseInsensitiveOnly);
        }
    }

    /// <summary>
    ///     Skips the test unless names in a folder are compared exactly (letter case included).
    /// </summary>
    /// <param name="folder">The full path of an existing, writable folder.</param>
    public static void RequireCaseSensitive(string folder)
    {
        if (IsCaseInsensitive(folder))
        {
            Assert.Skip(CaseSensitiveOnly);
        }
    }
}

/// <summary>
///     A policy that records every request and answers with a function, so a test can assert exactly what the
///     resolver asked.
/// </summary>
/// <param name="answer">The function that decides.</param>
internal sealed class RecordingPolicy(Func<FileAccessRequest, FileAccessDecision> answer) : FileAccessPolicy
{
    /// <summary>The requests, in order.</summary>
    private readonly List<FileAccessRequest> _requests = [];

    /// <summary>
    ///     Gets the requests the policy was asked about, in order.
    /// </summary>
    public IReadOnlyList<FileAccessRequest> Requests => _requests;

    /// <inheritdoc/>
    public override string Name => "recording";

    /// <summary>
    ///     Creates a policy that allows everything and records the requests.
    /// </summary>
    /// <returns>The policy.</returns>
    public static RecordingPolicy AllowingAll() => new(_ => FileAccessDecision.Allow);

    /// <inheritdoc/>
    public override FileAccessDecision Check(FileAccessRequest request)
    {
        _requests.Add(request);
        return answer(request);
    }
}
