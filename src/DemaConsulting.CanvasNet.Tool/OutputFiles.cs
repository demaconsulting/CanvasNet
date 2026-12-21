namespace DemaConsulting.CanvasNet.Tool;

/// <summary>
///     Checks the output files the tool writes outside the imaging operations (the document and the shim of the
///     <c>pandoc-filter</c> command), which have no publish step of the Viewer package to do it.
/// </summary>
/// <remarks>
///     An output is replaced by renaming a complete file over it, which neither the read-only attribute on Windows nor a
///     missing write permission on Linux and macOS prevents (a rename needs the permission of the folder, not of the
///     file). A read-only output is the owner's statement that the file must not change, so it is refused before
///     anything is written, as the image outputs of the Viewer package are.
/// </remarks>
internal static class OutputFiles
{
    /// <summary>
    ///     Refuses an existing output file that is read-only.
    /// </summary>
    /// <param name="path">The output path as it was given.</param>
    /// <param name="code">The error code to report.</param>
    /// <param name="messagePrefix">The start of the message, ending with a colon and a space; the reason follows it.</param>
    /// <exception cref="ToolException">Thrown with <paramref name="code"/> when the file exists and is read-only.</exception>
    internal static void RefuseReadOnly(string path, string code, string messagePrefix)
    {
        if (IsReadOnly(path))
        {
            throw new ToolException(
                code,
                messagePrefix + "the existing file is read-only. It was not changed.",
                "Clear the read-only attribute (or make the file writable), or choose a different output path.");
        }
    }

    /// <summary>
    ///     Tells whether an existing file is read-only for the current user.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    ///     <see langword="true"/> when the file exists and has the read-only attribute, or the operating system refuses to
    ///     open it for writing (no write permission for the user on Linux and macOS). A file that does not exist, or that
    ///     cannot be told because of another failure (such as a sharing violation), is not read-only.
    /// </returns>
    internal static bool IsReadOnly(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                return false;
            }

            if ((File.GetAttributes(full) & FileAttributes.ReadOnly) != 0)
            {
                return true;
            }

            // What the platform reports for this user: opening for write (without truncating or changing anything) is
            // refused when the file has no write permission for the user
            using var handle = File.OpenHandle(full, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException)
        {
            // Not a permission failure: the write reports whatever is really wrong
            return false;
        }
    }
}
