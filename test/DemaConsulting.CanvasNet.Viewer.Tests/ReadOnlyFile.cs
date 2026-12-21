namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Makes a file read-only for a test and makes it writable again when disposed, so a temporary folder can be deleted.
/// </summary>
internal sealed class ReadOnlyFile : IDisposable
{
    /// <summary>The file.</summary>
    private readonly string _path;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ReadOnlyFile"/> class and makes the file read-only: the read-only
    ///     attribute on Windows, and no write permission for anyone on Linux and macOS (what the attribute means there).
    /// </summary>
    /// <param name="path">The full path of an existing file.</param>
    private ReadOnlyFile(string path)
    {
        _path = path;
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
    }

    /// <summary>
    ///     Makes a file read-only, or skips the test where the platform does not enforce it for this user.
    /// </summary>
    /// <param name="path">The full path of an existing file.</param>
    /// <returns>What makes the file writable again when disposed.</returns>
    public static ReadOnlyFile Create(string path)
    {
        var readOnly = new ReadOnlyFile(path);
        bool enforced;
        try
        {
            // Windows enforces the attribute. Elsewhere a process running as root may write a file without write
            // permission, and then the scenario cannot be tested
            enforced = OperatingSystem.IsWindows() || !CanWrite(path);
        }
        catch
        {
            readOnly.Dispose();
            throw;
        }

        if (!enforced)
        {
            readOnly.Dispose();
            Assert.Skip("The permissions of a file are not enforced for this user.");
        }

        return readOnly;
    }

    /// <summary>
    ///     Tells whether the operating system lets the current user open a file for writing (nothing is changed).
    /// </summary>
    /// <param name="path">The full path of an existing file.</param>
    /// <returns><see langword="true"/> when the file can be opened for writing.</returns>
    private static bool CanWrite(string path)
    {
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Lists the names in a folder, in a stable order.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The names of the entries.</returns>
    public static string[] Names(string folder) =>
        [.. Directory.GetFileSystemEntries(folder).Select(entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal)];

    /// <inheritdoc />
    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.SetAttributes(_path, File.GetAttributes(_path) & ~FileAttributes.ReadOnly);
        }
    }
}
