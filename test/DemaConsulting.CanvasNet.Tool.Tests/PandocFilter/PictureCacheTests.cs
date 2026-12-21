using System.Text;
using DemaConsulting.CanvasNet.Tool.PandocFilter;

namespace DemaConsulting.CanvasNet.Tool.Tests.PandocFilter;

/// <summary>
///     Unit tests for the PictureCache unit: the key, the names, and the atomic writes.
/// </summary>
public class PictureCacheTests
{
    /// <summary>
    ///     The identity of a tool of version 1.0.0 run by the default command, without a fingerprint.
    /// </summary>
    private const string Identity = "1.0.0\ndefault\n";

    /// <summary>
    ///     Test the key against golden values: fixed fields and parts give fixed SHA-1 values.
    /// </summary>
    /// <remarks>
    ///     The expected values were computed by the Lua filter's own composition in Pandoc 3.12.1 (<c>dotnet pandoc lua</c>
    ///     with <c>pandoc.sha1(table.concat({"canvasnet.lua 17", kind, identity, access, table.concat(options, ";"),
    ///     [folder], table.concat(parts, "\n\0\n")}, "\n\0\n"))</c>), so they prove the C# key is the Lua key. With the
    ///     version 16 the same inputs give 0f6ea14899f9d6b1c6831f9e4b3e1a4525e64121 (mermaid),
    ///     2e7f031493c27dbb90e0f093365fa039960ed733 (svg), 19c80853fc4381427cd646e3e62db50d50332e2d (scad), and
    ///     40decae4abb2a749cbe8d1f84fd070ae4da4f1d7 (no parts). A run of the old filter (version 16) and of the
    ///     pandoc-filter command built with <see cref="PictureCache.KeyVersion"/> set to 16 over the same documents wrote
    ///     identical cache names.
    /// </remarks>
    [Fact]
    public void PictureCache_ComputeKey_FixedInputs_GiveTheGoldenKeys()
    {
        // Act
        var mermaid = PictureCache.ComputeKey("mermaid", Identity, "file-access\n", ["--theme=forest"], null, [Bytes("flow.mmd\nflowchart LR\n  A --> B\n")]);
        var svg = PictureCache.ComputeKey(
            "svg", Identity, "file-access\n--file-access\nroots", ["--scale=2"], "../../guide", [Bytes("drawing.svg\n<svg/>"), Bytes("missing gone.mmd")]);
        var scad = PictureCache.ComputeKey(
            "scad", Identity, "file-access\n", ["--background=white", "--max-triangles=2000000", "--size=1600x1200"], null,
            [Bytes("part.scad\ncube(1);\n"), Bytes("lib/base.scad\nmodule b() {}\n")]);
        var empty = PictureCache.ComputeKey("pdf", Identity, "file-access\n", ["--page=1"], null, []);

        // Assert
        Assert.Equal("17", PictureCache.KeyVersion);
        Assert.Equal("6298b86b9e5bd7dda51b245c692ba403feed8b57", mermaid);
        Assert.Equal("efe907aef0d66f34f30a518c88f4f512686bb968", svg);
        Assert.Equal("fbeacb242b09040c49aab0312b6f397ff12b0101", scad);
        Assert.Equal("af1dcf142cef5c1f00e833354d31a6b66f05c2da", empty);
    }

    /// <summary>
    ///     Test the names: the stem made of bytes, the picture, the copy, the markers, and the file of a code block (whose
    ///     name the old filter wrote for the same block).
    /// </summary>
    [Fact]
    public void PictureCache_Names_FollowTheLuaFilter()
    {
        // Arrange: a cache folder
        var cache = FilterPaths.Collapse(Path.Join(Path.GetTempPath(), "cache"));

        // Act / Assert: the stems
        Assert.Equal("My-Chart", PictureCache.StemOf(FilterPaths.Join([cache, "My Chart.vl.json"])));
        Assert.Equal("a-b-c", PictureCache.StemOf("a.b.c.pdf"));
        Assert.Equal("caf--", PictureCache.StemOf("café.scad"));

        // Act / Assert: the files
        Assert.Equal(FilterPaths.Join([cache, "flow-k.png"]), PictureCache.PictureFile(cache, "flow", "k"));
        Assert.Equal(FilterPaths.Join([cache, "d-k.svg"]), PictureCache.FlattenedFile(cache, "d", "k"));
        Assert.Equal(FilterPaths.Join([cache, "k.unsupported"]), PictureCache.UnsupportedMarker(cache, "k"));
        Assert.Equal(FilterPaths.Join([cache, "k.plain"]), PictureCache.PlainMarker(cache, "k"));
        Assert.Equal(FilterPaths.Join([cache, "k.warnings"]), PictureCache.WarningsFile(cache, "k"));
        Assert.Matches(@"k\.\d{9}\.partial\.png$", PictureCache.PartialFile(cache, "k", "png"));
        Assert.Equal(
            FilterPaths.Join([cache, "cec4b774cf6e92d591d5001e3909f9dc6ca2cdcc.mmd"]),
            PictureCache.BlockSourceFile(cache, "journey\n  title A day\n  section Go\n    Walk: 5: Me\n"));
        Assert.Equal(
            PictureCache.BlockSourceFile(cache, "journey\n  title A day\n  section Go\n    Walk: 5: Me\n"),
            PictureCache.BlockSourceFile(cache, "journey\n  title A day\n  section Go\n    Walk: 5: Me\n", PictureAttributes.Mermaid));
        Assert.Equal(
            FilterPaths.Join([cache, "eccade7d2733145c0211b90c5308527baf6876f0.puml"]),
            PictureCache.BlockSourceFile(cache, "@startuml\nAlice -> Bob\n@enduml\n", PictureAttributes.PlantUml));
    }

    /// <summary>
    ///     Test that the text of a MathML block is written to a <c>.mml</c> file named by the SHA-1 of the text after a prefix
    ///     that names the kind, so the same text in a Mermaid block gets another file.
    /// </summary>
    [Fact]
    public void PictureCache_BlockSourceFile_MathMlBlock_HasMmlExtension()
    {
        // Arrange: the cache folder, an equation, and the name its text and prefix give
        const string cache = "/docs/generated/canvasnet";
        const string text = "<math><mi>x</mi></math>\n";
        var hash = FilterSettings.Sha1Hex(System.Text.Encoding.UTF8.GetBytes("canvasnet.lua mathml block\n" + text));

        // Act
        var file = PictureCache.BlockSourceFile(cache, text, PictureAttributes.MathMl);

        // Assert: the hash of the prefixed text with the .mml extension, and another file than a Mermaid block's
        Assert.Equal(FilterPaths.Join([cache, hash + ".mml"]), file);
        Assert.NotEqual(Path.GetFileNameWithoutExtension(PictureCache.BlockSourceFile(cache, text)), Path.GetFileNameWithoutExtension(file));
    }

    /// <summary>
    ///     Test that the text of a Vega-Lite block is written to a <c>.vl.json</c> file and the text of an OpenSCAD block to a
    ///     <c>.scad</c> file, each named by the SHA-1 of the text after a prefix that names the kind, so the tool reads each
    ///     as its kind.
    /// </summary>
    [Fact]
    public void PictureCache_BlockSourceFile_VegaLiteAndScadBlocks_HaveTheirExtensions()
    {
        // Arrange: the cache folder, a chart, a model, and the names their text and prefix give
        const string cache = "/docs/generated/canvasnet";
        const string chart = "{\"mark\": \"bar\"}\n";
        const string model = "cube(10);\n";
        var chartHash = FilterSettings.Sha1Hex(System.Text.Encoding.UTF8.GetBytes("canvasnet.lua vegalite block\n" + chart));
        var modelHash = FilterSettings.Sha1Hex(System.Text.Encoding.UTF8.GetBytes("canvasnet.lua scad block\n" + model));

        // Act
        var chartFile = PictureCache.BlockSourceFile(cache, chart, PictureAttributes.VegaLite);
        var modelFile = PictureCache.BlockSourceFile(cache, model, PictureAttributes.Scad);

        // Assert: the hash of the prefixed text with the kind's extension, which names the kind for the tool
        Assert.Equal(FilterPaths.Join([cache, chartHash + ".vl.json"]), chartFile);
        Assert.Equal(FilterPaths.Join([cache, modelHash + ".scad"]), modelFile);
        Assert.Equal(PictureAttributes.VegaLite, PictureAttributes.KindOf(chartFile));
        Assert.Equal(PictureAttributes.Scad, PictureAttributes.KindOf(modelFile));
    }

    /// <summary>
    ///     Test the atomic text write: a new file is written without a partial file left, and an existing one is kept.
    /// </summary>
    [Fact]
    public void PictureCache_WriteTextAtomically_NewAndExisting_WritesOnce()
    {
        // Arrange: a folder with one file already there
        using var directory = new TempDirectory();
        var existing = directory.Combine("old.plain");
        File.WriteAllText(existing, "kept");

        // Act
        PictureCache.WriteTextAtomically(directory.Combine("new.plain"), "é\n");
        PictureCache.WriteTextAtomically(existing, "replaced");

        // Assert
        Assert.Equal(new byte[] { 0xC3, 0xA9, 0x0A }, File.ReadAllBytes(directory.Combine("new.plain")));
        Assert.Equal("kept", File.ReadAllText(existing));
        Assert.Equal(2, Directory.GetFiles(directory.Path).Length);
    }

    /// <summary>
    ///     Test that a write that fails (a file stands where a folder of the path must be) is a located error, names the
    ///     file, and leaves no temporary file and no new file behind: FileScope's atomic write keeps the folder as it was.
    /// </summary>
    [Fact]
    public void PictureCache_WriteTextAtomically_WriteFails_RaisesAnErrorAndLeavesNothingBehind()
    {
        // Arrange: a file where the folder of the target must be
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Combine("blocker"), "in the way");
        var target = directory.Combine("blocker/flow.plain");

        // Act
        var error = Assert.Throws<ToolException>(() => PictureCache.WriteTextAtomically(target, "flowchart LR\n"));

        // Assert
        Assert.Equal(ErrorCodes.PandocFilterError, error.Code);
        Assert.Equal($"could not write {target}", error.Message);
        Assert.NotNull(error.InnerException);
        Assert.Equal(["in the way"], Directory.GetFiles(directory.Path).Select(File.ReadAllText).ToArray());
    }

    /// <summary>
    ///     Test that a text write replaces nothing that is already there and never leaves a temporary file in the folder
    ///     of the file it writes.
    /// </summary>
    [Fact]
    public void PictureCache_WriteTextAtomically_NewFile_LeavesOnlyTheFile()
    {
        // Arrange
        using var directory = new TempDirectory();
        var target = directory.Combine("deep/er/flow.plain");

        // Act
        PictureCache.WriteTextAtomically(target, "flowchart LR\n");

        // Assert: the folders were created and the file is the only entry of its folder
        Assert.Equal("flowchart LR\n", File.ReadAllText(target));
        Assert.Equal(["flow.plain"], Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!).Select(Path.GetFileName).ToArray());
    }

    /// <summary>
    ///     Test the commit: a rename that loses to another build keeps the other copy and removes the partial file, and a
    ///     rename that fails with nothing there is an error.
    /// </summary>
    [Fact]
    public void PictureCache_Commit_LostRaceKeepsTheOtherCopy_NothingThereThrows()
    {
        // Arrange: a picture another build wrote, and a partial file of this build
        using var directory = new TempDirectory();
        var target = directory.Combine("flow-k.png");
        var partial = directory.Combine("k.123456789.partial.png");
        File.WriteAllText(target, "first");
        File.WriteAllText(partial, "second");

        // Act
        PictureCache.Commit(partial, target, "unused");
        var error = Assert.Throws<ToolException>(() => PictureCache.Commit(directory.Combine("gone.partial.png"), directory.Combine("x.png"), "could not write x"));

        // Assert
        Assert.Equal("first", File.ReadAllText(target));
        Assert.False(File.Exists(partial));
        Assert.Equal(ErrorCodes.PandocFilterError, error.Code);
        Assert.Equal("could not write x", error.Message);
    }

    /// <summary>
    ///     Test that a cache file that is read-only is never replaced: a text file that is there is kept (it is not
    ///     written again), and a picture that is committed over it loses to it, so the read-only file keeps its content
    ///     and no partial or temporary file is left in the folder.
    /// </summary>
    [Fact]
    public void PictureCache_ReadOnlyCacheFile_IsNeverReplacedAndLeavesNothingBehind()
    {
        // Arrange: a read-only text file and a read-only picture in the cache, and a partial file for each
        using var directory = new TempDirectory();
        var text = directory.Combine("flow.mmd");
        var picture = directory.Combine("flow-k.png");
        var partial = directory.Combine("k.123456789.partial.png");
        File.WriteAllText(text, "kept text");
        File.WriteAllText(picture, "kept picture");
        File.WriteAllText(partial, "new picture");
        File.SetAttributes(text, FileAttributes.ReadOnly);
        File.SetAttributes(picture, FileAttributes.ReadOnly);
        try
        {
            // Act
            PictureCache.WriteTextAtomically(text, "new text");
            PictureCache.Commit(partial, picture, "unused");

            // Assert: both files are as they were, still read-only, and the partial file is gone
            Assert.Equal("kept text", File.ReadAllText(text));
            Assert.Equal("kept picture", File.ReadAllText(picture));
            Assert.True((File.GetAttributes(picture) & FileAttributes.ReadOnly) != 0);
            Assert.Equal(["flow-k.png", "flow.mmd"], Directory.GetFiles(directory.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        }
        finally
        {
            File.SetAttributes(text, FileAttributes.Normal);
            File.SetAttributes(picture, FileAttributes.Normal);
        }
    }

    /// <summary>
    ///     Test that a partial file which cannot be removed after a lost race is an error that names it, not a success that
    ///     leaves it behind, and that the other copy is kept. Skips where permissions are not enforced.
    /// </summary>
    [Fact]
    public void PictureCache_Commit_LostRaceAndPartialCannotBeRemoved_ThrowsAndNamesThePartial()
    {
        // Arrange: a picture another build wrote, and a partial file that cannot be removed
        using var directory = new TempDirectory();
        var target = directory.Combine("flow-k.png");
        var partial = directory.Combine("k.123456789.partial.png");
        File.WriteAllText(target, "first");
        File.WriteAllText(partial, "second");
        using var protection = PreventRemoval(directory.Path, partial);

        // Act
        var error = Assert.Throws<ToolException>(() => PictureCache.Commit(partial, target, "unused"));

        // Assert
        Assert.Equal(ErrorCodes.PandocFilterError, error.Code);
        Assert.Equal($"could not remove the temporary file {partial}", error.Message);
        Assert.True(File.Exists(partial));
        Assert.Equal("first", File.ReadAllText(target));
    }

    /// <summary>
    ///     Test that deleting a temporary file that cannot be removed throws, that the non-throwing form gives the sentence
    ///     for a caller that already has a failure, and that an absent file is fine. Skips where permissions are not
    ///     enforced.
    /// </summary>
    [Fact]
    public void PictureCache_Delete_FileCannotBeRemoved_ThrowsAndRemovePartialSaysSo()
    {
        // Arrange
        using var directory = new TempDirectory();
        var partial = directory.Combine("k.123456789.partial.svg");
        File.WriteAllText(partial, "x");
        using var protection = PreventRemoval(directory.Path, partial);

        // Act
        var note = PictureCache.RemovePartial(partial);
        var error = Assert.Throws<ToolException>(() => PictureCache.Delete(partial));
        var absent = PictureCache.RemovePartial(directory.Combine("absent.partial.svg"));

        // Assert
        Assert.Equal($"could not remove the temporary file {partial}", note);
        Assert.Equal(note, error.Message);
        Assert.Equal(ErrorCodes.PandocFilterError, error.Code);
        Assert.Null(absent);
    }

    /// <summary>
    ///     Makes the removal of a file fail without a clock or a second process: an exclusive open handle on Windows, a
    ///     read-only folder elsewhere.
    /// </summary>
    /// <param name="folder">The folder of the file.</param>
    /// <param name="file">The file.</param>
    /// <returns>What to dispose to undo it.</returns>
    private static IDisposable PreventRemoval(string folder, string file)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        }

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var restore = new Unprotect(folder);
        var enforced = false;
        try
        {
            var probe = Path.Join(folder, "probe");
            try
            {
                File.WriteAllText(probe, "x");
                File.Delete(probe);
            }
            catch (UnauthorizedAccessException)
            {
                enforced = true;
            }
        }
        finally
        {
            // Whatever happened, the folder is writable again unless the caller takes the protection over
            if (!enforced)
            {
                restore.Dispose();
            }
        }

        if (!enforced)
        {
            Assert.Skip("The permissions of a folder are not enforced for this user.");
        }

        return restore;
    }

    /// <summary>Restores the permissions of a folder when disposed.</summary>
    /// <param name="folder">The folder.</param>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private sealed class Unprotect(string folder) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() =>
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    ///     Encodes a text as UTF-8.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }
}
