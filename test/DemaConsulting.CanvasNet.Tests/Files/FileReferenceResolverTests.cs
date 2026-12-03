using System.Text;
using DemaConsulting.CanvasNet.Files;
using Microsoft.Win32.SafeHandles;

namespace DemaConsulting.CanvasNet.Tests.Files;

/// <summary>
///     Unit tests for <see cref="FileReferenceResolver"/>: the search order, the text rules that hold under every
///     policy, missing and non-regular files, the open and bounded-read rules, the file limit, the cache, the
///     resolver-callback mode, cancellation, and how the policy is asked and how its answer is reported. Links have
///     their own class (<see cref="FileReferenceResolverLinkTests"/>), and so does the race-free check
///     (<see cref="FileReferenceResolverRaceTests"/>). Open failures are provoked through the internal open seams, so no
///     test needs a file permission or a lock.
/// </summary>
/// <remarks>Some tests resolve paths against the current directory, so the class is in the Sequential collection.</remarks>
[Collection("Sequential")]
public class FileReferenceResolverTests
{
    /// <summary>Gets the cancellation token of the running test.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Creates a resolver.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="hooks">The open seams, or <see langword="null"/>.</param>
    /// <returns>The resolver.</returns>
    private static FileReferenceResolver Create(FileReferenceOptions options, FileOpenHooks? hooks = null) =>
        new(options, Ct, hooks);

    /// <summary>
    ///     Creates seams that record every full path that is about to be opened.
    /// </summary>
    /// <param name="opened">The list that receives the paths.</param>
    /// <returns>The seams.</returns>
    private static FileOpenHooks Recording(List<string> opened) => new() { BeforeOpen = opened.Add };

    /// <summary>
    ///     Opens a file the way the default opener does, for seams that delegate to the file system.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <returns>The handle.</returns>
    private static SafeFileHandle OpenShared(string path) =>
        File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>
    ///     Decodes the content of a resolved file as UTF-8.
    /// </summary>
    /// <param name="file">The file; must not be null.</param>
    /// <returns>The text.</returns>
    private static string Text(FileReference? file)
    {
        Assert.NotNull(file);
        return Encoding.UTF8.GetString(file.Content.Span);
    }

    /// <summary>
    ///     Validates that a relative reference is found next to the referring file first, otherwise in the base
    ///     directory, and then in each search path in order, and that the result carries its key and directory.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RelativePathUsesReferrerThenBaseThenSearchPaths()
    {
        // Arrange: the same name in the base directory and the first search path, others only further along
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "from base");
        directory.Write("base/sub/main.txt", "main");
        directory.Write("base/sub/near.txt", "near");
        directory.Write("one/a.txt", "from one");
        directory.Write("one/b.txt", "b from one");
        directory.Write("two/sub/c.txt", "c from two");
        var resolver = Create(new FileReferenceOptions
        {
            BaseDirectory = directory.Combine("base"),
            SearchPaths = [directory.Combine("one"), directory.Combine("two")],
        });

        // Act
        var a = resolver.Resolve("a.txt");
        var b = resolver.Resolve("b.txt");
        var c = resolver.Resolve("sub\\c.txt");
        var main = resolver.Resolve("sub/main.txt");
        var near = resolver.Resolve("near.txt", main);
        var far = resolver.Resolve("b.txt", main);

        // Assert: the first place that has the file wins, and a referring file's directory comes first
        Assert.Equal("from base", Text(a));
        Assert.Equal("b from one", Text(b));
        Assert.Equal("c from two", Text(c));
        Assert.Equal(Path.GetFullPath(directory.Combine("two/sub/c.txt")), c!.Key);
        Assert.Equal(Path.GetFullPath(directory.Combine("two/sub")), c.Directory);
        Assert.Equal("near", Text(near));
        Assert.Equal("b from one", Text(far));
        Assert.True(resolver.HasSource);
    }

    /// <summary>
    ///     Validates that a <c>..</c> that leaves the base directory is read under the default policy, like Pandoc.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_DotDotLeavingTheBase_IsReadUnderAllowAll()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base"));
        directory.Write("outside/secret.txt", "outside");
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base") });

        // Act
        var file = resolver.Resolve("../outside/secret.txt");

        // Assert
        Assert.Equal("outside", Text(file));
        Assert.Equal(Path.GetFullPath(directory.Combine("outside/secret.txt")), file!.Key);
    }

    /// <summary>
    ///     Validates that an absolute reference names exactly one candidate: it is read where it points, and a missing
    ///     absolute file is not looked up on the search paths.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_AbsolutePath_IsASingleCandidateAndIsRead()
    {
        // Arrange: the search path has a file of the same name as the missing absolute one
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base"));
        directory.Write("elsewhere/abs.txt", "abs");
        directory.Write("lib/missing.txt", "must not be found");
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Combine("base"), SearchPaths = [directory.Combine("lib")] },
            Recording(opened));
        var absolute = Path.GetFullPath(directory.Combine("elsewhere/abs.txt")).Replace('\\', '/');
        var missing = Path.GetFullPath(directory.Combine("elsewhere/missing.txt"));

        // Act
        var file = resolver.Resolve(absolute);
        var none = resolver.Resolve(missing);

        // Assert: the absolute file is read; the missing one is missing after one attempt only
        Assert.Equal("abs", Text(file));
        Assert.Null(none);
        Assert.Equal([Path.GetFullPath(absolute), missing], opened);
    }

    /// <summary>
    ///     Validates that backslashes and <c>.</c> and <c>..</c> segments are normalized, so every spelling names one file
    ///     (the very same instance).
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_BackslashesAndDotSegments_NameOneFile()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/sub/a.txt", "a");
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base") });

        // Act
        var plain = resolver.Resolve("sub/a.txt");
        var dotted = resolver.Resolve("sub/../sub/./a.txt");
        var backslashes = resolver.Resolve("sub\\a.txt");

        // Assert
        Assert.Same(plain, dotted);
        Assert.Same(plain, backslashes);
    }

    /// <summary>
    ///     Validates that a reference text that is never allowed is refused with the matching kind before any open or
    ///     callback request, in file-system and callback mode alike.
    /// </summary>
    /// <param name="reference">The reference.</param>
    /// <param name="kind">The expected failure kind.</param>
    [Theory]
    [InlineData("", FileReferenceFailureKind.EmptyPath)]
    [InlineData("   ", FileReferenceFailureKind.EmptyPath)]
    [InlineData("a\0b.txt", FileReferenceFailureKind.ControlCharacter)]
    [InlineData("a\nb.txt", FileReferenceFailureKind.ControlCharacter)]
    [InlineData("a\u007Fb.txt", FileReferenceFailureKind.ControlCharacter)]
    [InlineData("a\u0085b.txt", FileReferenceFailureKind.ControlCharacter)]
    [InlineData("a.txt:stream", FileReferenceFailureKind.InvalidPath)]
    [InlineData("C:a.txt", FileReferenceFailureKind.InvalidPath)]
    [InlineData("\\\\server\\share\\a.txt", FileReferenceFailureKind.NetworkPath)]
    [InlineData("//server/share/a.txt", FileReferenceFailureKind.NetworkPath)]
    [InlineData("\\\\?\\C:\\a.txt", FileReferenceFailureKind.InvalidPath)]
    [InlineData("\\\\.\\pipe\\x", FileReferenceFailureKind.InvalidPath)]
    public void FileReferenceResolver_Resolve_HostilePathText_IsRejectedWithoutAnyAccess(string reference, FileReferenceFailureKind kind)
    {
        // Arrange: a file-system resolver that records opens, and a callback resolver that records requests
        using var directory = new SandboxTempDirectory();
        var opened = new List<string>();
        var onDisk = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, Recording(opened));
        var files = new SandboxVirtualFiles();
        var viaCallback = Create(new FileReferenceOptions { FileResolver = files.Resolve });

        // Act
        var diskError = Assert.Throws<FileReferenceException>(() => onDisk.Resolve(reference));
        var callbackError = Assert.Throws<FileReferenceException>(() => viaCallback.Resolve(reference));

        // Assert: the rule is named, the reference is printable, and nothing was touched
        Assert.Equal(kind, diskError.Kind);
        Assert.Equal(kind, callbackError.Kind);
        Assert.NotNull(diskError.Reason);
        Assert.DoesNotContain(diskError.Reference, char.IsControl);
        Assert.Contains("is not allowed", diskError.Message, StringComparison.Ordinal);
        Assert.Empty(opened);
        Assert.Empty(files.Requests);
    }

    /// <summary>
    ///     Validates that a drive path is an absolute path on Windows and an invalid path on Linux and macOS, which have
    ///     no drives.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_DrivePath_IsAbsoluteOnWindowsAndInvalidElsewhere()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var full = directory.Write("drive/a.txt", "drive");
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path });

        // Act / Assert
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("drive", Text(resolver.Resolve(full.Replace('\\', '/'))));
        }
        else
        {
            var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("C:/a.txt"));
            Assert.Equal(FileReferenceFailureKind.InvalidPath, ex.Kind);
        }
    }

    /// <summary>
    ///     Validates that a null reference is an argument error.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NullPath_ThrowsArgumentNullException()
    {
        // Arrange
        var resolver = Create(new FileReferenceOptions { BaseDirectory = "." });

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => resolver.Resolve(null!));
    }

    /// <summary>
    ///     Validates that a missing file and a dangling link are both a miss: the next candidate is tried, and with none
    ///     the result is <see langword="null"/>.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_MissingFileAndDanglingLink_ReturnNull()
    {
        // Arrange: a link whose target is removed afterwards, and a search path that has the file the link would hide
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base"));
        Directory.CreateDirectory(directory.Combine("outside/gone"));
        directory.Write("lib/dangling/x.txt", "from lib");
        FileTestSupport.CreateDirectoryLinkOrSkip(directory.Combine("base/dangling"), directory.Combine("outside/gone"));
        Directory.Delete(directory.Combine("outside/gone"));
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base"), SearchPaths = [directory.Combine("lib")] });
        var alone = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base") });

        // Act
        var missing = alone.Resolve("none.txt");
        var danglingAlone = alone.Resolve("dangling/x.txt");
        var fallThrough = resolver.Resolve("dangling/x.txt");

        // Assert
        Assert.Null(missing);
        Assert.Null(danglingAlone);
        Assert.Equal("from lib", Text(fallThrough));
    }

    /// <summary>
    ///     Validates that a resolver without a base directory, search path or callback finds nothing.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NoSource_ReturnsNullAndHasSourceIsFalse()
    {
        // Arrange
        var resolver = Create(new FileReferenceOptions());

        // Act
        var relative = resolver.Resolve("a.txt");
        var absolute = resolver.Resolve(Path.GetFullPath("a.txt"));

        // Assert
        Assert.False(resolver.HasSource);
        Assert.Null(relative);
        Assert.Null(absolute);
    }

    /// <summary>
    ///     Validates that a directory where a file is expected is not a regular file, whose message names no host
    ///     directory.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_DirectoryAtFilePath_IsNotARegularFile()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("folder.txt"));
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("folder.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, ex.Kind);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates on Windows that a device handle (the null device, injected through the open seam) is not a regular
    ///     file and is never read.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_InjectedNulHandle_IsNotARegularFile()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        directory.Write("device.txt", "x");
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path },
            new FileOpenHooks { Open = _ => FileTestSupport.OpenNullDevice() });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("device.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, ex.Kind);
    }

    /// <summary>
    ///     Validates on Linux and macOS that a device reached through an absolute reference is not a regular file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_DevNull_IsNotARegularFile()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.UnixOnly);
        }

        using var directory = new SandboxTempDirectory();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("/dev/null"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, ex.Kind);
    }

    /// <summary>
    ///     Validates on Linux and macOS that a named pipe without a writer is refused as not a regular file instead of
    ///     hanging the open. The resolve runs on the test thread with no time limit: an open that blocked would never
    ///     return, which the time limit of the CI job reports.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_Fifo_IsNotARegularFileWithoutBlocking()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.UnixOnly);
        }

        using var directory = new SandboxTempDirectory();
        var failure = FileTestSupport.CreateFifo(directory.Combine("pipe"));
        Assert.True(failure.Length == 0, failure);
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("pipe"));

        // Assert: the resolve returned (it did not block on the pipe) and refused it
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, ex.Kind);
    }

    /// <summary>
    ///     Validates that an existing file whose open fails is a <c>CannotRead</c> failure that ends the search.
    /// </summary>
    /// <param name="denied">Whether the open fails with an access failure (otherwise an I/O failure).</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FileReferenceResolver_Resolve_OpenFailure_IsCannotReadAndStopsTheSearch(bool denied)
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "from base");
        directory.Write("two/a.txt", "from two");
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Combine("base"), SearchPaths = [directory.Combine("two")] },
            new FileOpenHooks
            {
                Open = path =>
                {
                    opened.Add(path);
                    throw denied ? new UnauthorizedAccessException("denied") : new IOException("locked");
                },
            });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.CannotRead, ex.Kind);
        Assert.NotNull(ex.InnerException);
        Assert.Equal([Path.GetFullPath(directory.Combine("base/a.txt"))], opened);
    }

    /// <summary>
    ///     Validates that "not found" from the open itself is a miss, so the next candidate is tried.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_FileNotFoundFromOpen_TriesTheNextCandidate()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "from base");
        directory.Write("two/a.txt", "from two");
        var first = Path.GetFullPath(directory.Combine("base/a.txt"));
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Combine("base"), SearchPaths = [directory.Combine("two")] },
            new FileOpenHooks { Open = path => path == first ? throw new FileNotFoundException("gone") : OpenShared(path) });

        // Act
        var file = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal("from two", Text(file));
    }

    /// <summary>
    ///     Validates that a file held open by a writer with permissive sharing is still read.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_FileHeldOpenByWriter_IsStillRead()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var path = directory.Write("a.txt", "held");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path });

        // Act
        var file = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal("held", Text(file));
    }

    /// <summary>
    ///     Validates the byte limit at its boundary, for real files and callback files alike.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_MaxFileBytesAtLimitAndOneOver()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("ten.txt", "0123456789");
        directory.Write("eleven.txt", "0123456789A");
        var files = new SandboxVirtualFiles().With("ten.txt", "0123456789").With("eleven.txt", "0123456789A");
        var onDisk = Create(new FileReferenceOptions { BaseDirectory = directory.Path, MaxFileBytes = 10 });
        var viaCallback = Create(new FileReferenceOptions { FileResolver = files.Resolve, MaxFileBytes = 10 });

        // Act / Assert
        Assert.Equal("0123456789", Text(onDisk.Resolve("ten.txt")));
        Assert.Equal(FileReferenceFailureKind.TooLarge, Assert.Throws<FileReferenceException>(() => onDisk.Resolve("eleven.txt")).Kind);
        Assert.Equal("0123456789", Text(viaCallback.Resolve("ten.txt")));
        Assert.Equal(FileReferenceFailureKind.TooLarge, Assert.Throws<FileReferenceException>(() => viaCallback.Resolve("eleven.txt")).Kind);
    }

    /// <summary>
    ///     Validates that a stream that never ends stops one chunk past the byte limit.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_EndlessCallbackStream_StopsAtTheBound()
    {
        // Arrange
        var endless = new SandboxEndlessStream();
        var resolver = Create(new FileReferenceOptions { FileResolver = _ => endless, MaxFileBytes = 20_000 });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("endless.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.TooLarge, ex.Kind);
        Assert.InRange(endless.BytesRead, 20_000, 20_000 + 8192);
    }

    /// <summary>
    ///     Validates the file limit: every file that was opened counts whatever the outcome (denied, too large, not a
    ///     regular file), a miss does not, a new file beyond the limit is refused before it is opened, and a file that
    ///     was opened before is not refused by the limit when it is asked for again.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_MaxFiles_CountsOpenedFilesAndRefusesBeforeOpen()
    {
        // Arrange: a limit of three, and three different failures before the fourth file
        using var directory = new SandboxTempDirectory();
        directory.Write("denied.txt", "d");
        directory.Write("big.txt", "0123456789");
        Directory.CreateDirectory(directory.Combine("folder"));
        directory.Write("a.txt", "a");
        var opened = new List<string>();
        var policy = FileAccessPolicy.FromDelegate(
            "deny-by-name",
            request => request.RequestedPath.EndsWith("denied.txt", StringComparison.Ordinal)
                ? FileAccessDecision.Deny("the name is denied")
                : FileAccessDecision.Allow);
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path, MaxFiles = 3, MaxFileBytes = 5, FileAccess = policy },
            Recording(opened));

        // Act
        var missing = resolver.Resolve("missing.txt");
        var denied = Assert.Throws<FileReferenceException>(() => resolver.Resolve("denied.txt"));
        var big = Assert.Throws<FileReferenceException>(() => resolver.Resolve("big.txt"));
        var folder = Assert.Throws<FileReferenceException>(() => resolver.Resolve("folder"));
        var beyond = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));
        var deniedAgain = Assert.Throws<FileReferenceException>(() => resolver.Resolve("denied.txt"));

        // Assert: three files counted, the miss did not, and the fourth file was never opened
        Assert.Null(missing);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, denied.Kind);
        Assert.Equal(FileReferenceFailureKind.TooLarge, big.Kind);
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, folder.Kind);
        Assert.Equal(FileReferenceFailureKind.TooManyFiles, beyond.Kind);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, deniedAgain.Kind);
        Assert.DoesNotContain(Path.GetFullPath(directory.Combine("a.txt")), opened);
    }

    /// <summary>
    ///     Validates that one resolver opens a file and a missing file once, returns the same instance for the same file,
    ///     and does not read a file again after it changed.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_SameFileTwice_IsOpenedOnceAndReturnsTheSameInstance()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        var path = directory.Write("a.txt", "first");
        var opened = new List<string>();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, Recording(opened));

        // Act
        var first = resolver.Resolve("a.txt");
        File.WriteAllText(path, "second");
        var again = resolver.Resolve("./a.txt");
        resolver.Resolve("none.txt");
        resolver.Resolve("none.txt");

        // Assert
        Assert.Same(first, again);
        Assert.Equal("first", Text(again));
        Assert.Equal([Path.GetFullPath(path), Path.GetFullPath(directory.Combine("none.txt"))], opened);
    }

    /// <summary>
    ///     Validates that the key comparer is <see cref="StringComparer.Ordinal"/> in both modes: two full paths that
    ///     differ only in letter case are two keys on every platform, because a folder may be case-sensitive anywhere.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_KeyComparer_IsOrdinalInBothModes()
    {
        // Arrange
        var logical = Create(new FileReferenceOptions { FileResolver = _ => null });
        var onDisk = Create(new FileReferenceOptions { BaseDirectory = "." });

        // Act / Assert
        Assert.Same(StringComparer.Ordinal, logical.KeyComparer);
        Assert.Same(StringComparer.Ordinal, onDisk.KeyComparer);
        Assert.False(onDisk.KeyComparer.Equals("A.txt", "a.txt"));
    }

    /// <summary>
    ///     Validates on every platform that a spelling that differs from a resolved one only in letter case is not
    ///     answered from the cache: it is opened on its own (here the open seam stands in for a case-sensitive folder,
    ///     where <c>A.txt</c> is another file than <c>a.txt</c>), so it never gets the bytes of the other file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CaseVariantSpelling_IsNotAnsweredFromTheCache()
    {
        // Arrange: a.txt holds "lower"; the open seam serves upper.txt ("upper") for the key that ends in A.txt
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "lower");
        var upper = Path.GetFullPath(directory.Write("upper.txt", "upper"));
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path },
            new FileOpenHooks
            {
                BeforeOpen = opened.Add,
                Open = path => OpenShared(path.EndsWith("A.txt", StringComparison.Ordinal) ? upper : path),
            });

        // Act
        var lower = resolver.Resolve("a.txt");
        var variant = resolver.Resolve("A.txt");

        // Assert
        Assert.Equal("lower", Text(lower));
        Assert.Equal("upper", Text(variant));
        Assert.Equal(
            [Path.GetFullPath(directory.Combine("a.txt")), Path.GetFullPath(directory.Combine("A.txt"))],
            opened);
    }

    /// <summary>
    ///     Validates that callback mode hands the callback only normalized logical paths (the referrer's directory or the
    ///     root, then each valid search path as a prefix), never reads the file system, and never asks the policy.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CallbackMode_UsesLogicalPathsAndNeverConsultsThePolicy()
    {
        // Arrange: a policy that would deny everything, and a base directory whose same-named file must not be read
        using var directory = new SandboxTempDirectory();
        directory.Write("sub/a.txt", "from disk");
        var files = new SandboxVirtualFiles().With("sub/a.txt", "a").With("sub/b.txt", "b").With("lib/x.txt", "x");
        var policy = new RecordingPolicy(_ => FileAccessDecision.Deny("never"));
        var resolver = Create(new FileReferenceOptions
        {
            BaseDirectory = directory.Path,
            FileResolver = files.Resolve,
            SearchPaths = ["lib", "C:bad"],
            FileAccess = policy,
        });

        // Act
        var a = resolver.Resolve("sub\\a.txt");
        var b = resolver.Resolve("./b.txt", a);
        var x = resolver.Resolve("x.txt");

        // Assert
        Assert.Equal("a", Text(a));
        Assert.Equal("b", Text(b));
        Assert.Equal("x", Text(x));
        Assert.Null(a!.RealPath);
        Assert.Equal("sub", a.Directory);
        Assert.Equal(["sub/a.txt", "sub/b.txt", "x.txt", "lib/x.txt"], files.Requests);
        Assert.Empty(policy.Requests);
    }

    /// <summary>
    ///     Validates that in callback mode a <c>..</c> above the logical root and an absolute reference are refused
    ///     without a request, while a <c>..</c> that stays inside is normalized.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CallbackMode_DotDotAboveRootAndAbsolutePath_AreInvalidPath()
    {
        // Arrange
        var files = new SandboxVirtualFiles().With("x.txt", "x");
        var resolver = Create(new FileReferenceOptions { FileResolver = files.Resolve });

        // Act
        var above = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../x.txt"));
        var rooted = Assert.Throws<FileReferenceException>(() => resolver.Resolve("/x.txt"));
        var drive = Assert.Throws<FileReferenceException>(() => resolver.Resolve("C:/x.txt"));
        var inside = resolver.Resolve("sub/../x.txt");

        // Assert
        Assert.Equal(FileReferenceFailureKind.InvalidPath, above.Kind);
        Assert.Equal(FileReferenceFailureKind.InvalidPath, rooted.Kind);
        Assert.Equal(FileReferenceFailureKind.InvalidPath, drive.Kind);
        Assert.Equal("x", Text(inside));
        Assert.Equal(["x.txt"], files.Requests);
    }

    /// <summary>
    ///     Validates that every failure of the callback - even a forged <see cref="FileReferenceException"/> - is
    ///     <c>CannotRead</c> with the cause kept, while a cancellation passes through.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CallbackFailure_IsCannotReadAndCancellationPassesThrough()
    {
        // Arrange
        var failing = Create(new FileReferenceOptions { FileResolver = _ => throw new IOException("broken") });
        var forging = Create(new FileReferenceOptions
        {
            FileResolver = _ => throw new FileReferenceException(FileReferenceFailureKind.AccessDenied, "x"),
        });
        var canceling = Create(new FileReferenceOptions { FileResolver = _ => throw new OperationCanceledException() });

        // Act
        var broken = Assert.Throws<FileReferenceException>(() => failing.Resolve("a.txt"));
        var forged = Assert.Throws<FileReferenceException>(() => forging.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.CannotRead, broken.Kind);
        Assert.IsType<IOException>(broken.InnerException);
        Assert.DoesNotContain("broken", broken.Message, StringComparison.Ordinal);
        Assert.Equal(FileReferenceFailureKind.CannotRead, forged.Kind);
        Assert.Throws<OperationCanceledException>(() => canceling.Resolve("a.txt"));
    }

    /// <summary>
    ///     Validates that a canceled token stops a resolve before any request or open.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CanceledToken_StopsBeforeAnyAccess()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.Cancel();
        var files = new SandboxVirtualFiles().With("a.txt", "a");
        var opened = new List<string>();
        var viaCallback = new FileReferenceResolver(new FileReferenceOptions { FileResolver = files.Resolve }, source.Token);
        var onDisk = new FileReferenceResolver(new FileReferenceOptions { BaseDirectory = directory.Path }, source.Token, Recording(opened));

        // Act / Assert
        Assert.Throws<OperationCanceledException>(() => viaCallback.Resolve("a.txt"));
        Assert.Throws<OperationCanceledException>(() => onDisk.Resolve("a.txt"));
        Assert.Empty(files.Requests);
        Assert.Empty(opened);
    }

    /// <summary>
    ///     Validates what the policy is asked (reference, referrer, base directory - the host-chosen directory the chain
    ///     started from, also for a nested reference - requested and real path) and that a denial is reported with the
    ///     reason, the hint, the policy name and the paths, without a host directory in its message.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_PolicyDenial_IsAccessDeniedWithFactsAndNothingRead()
    {
        // Arrange: the policy allows the main file and denies the one it references
        using var directory = new SandboxTempDirectory();
        directory.Write("base/sub/main.txt", "main");
        directory.Write("base/x.txt", "x");
        var document = directory.Combine("document.svg");
        var policy = new RecordingPolicy(request => request.RequestedPath.EndsWith("main.txt", StringComparison.Ordinal)
            ? FileAccessDecision.Allow
            : FileAccessDecision.Deny("not this one", "try another"));
        var resolver = Create(new FileReferenceOptions
        {
            BaseDirectory = directory.Combine("base"),
            ReferrerPath = document,
            FileAccess = policy,
        });

        // Act
        var main = resolver.Resolve("sub/main.txt");
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../x.txt", main));

        // Assert: the first request came from the top-level document, the second from the main file
        Assert.Equal(document, policy.Requests[0].Referrer);
        Assert.Equal(Path.GetFullPath(directory.Combine("base")), policy.Requests[0].BaseDirectory);
        var request = policy.Requests[1];
        Assert.Equal("../x.txt", request.Reference);
        Assert.Equal(main!.Key, request.Referrer);
        Assert.Equal(Path.GetFullPath(directory.Combine("base")), request.BaseDirectory);
        Assert.Equal(Path.GetFullPath(directory.Combine("base/x.txt")), request.RequestedPath);
        Assert.True(RealPath.PathsEqual(Path.Join(FileTestSupport.Canonical(directory.Combine("base")), "x.txt"), request.RealPath));

        // Assert: the denial carries the facts, and its message names the policy but no host directory
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("../x.txt", ex.Reference);
        Assert.Equal("not this one", ex.Reason);
        Assert.Equal("try another", ex.Hint);
        Assert.Equal("recording", ex.PolicyName);
        Assert.Equal(request.RequestedPath, ex.RequestedPath);
        Assert.Equal(request.RealPath, ex.RealPath);
        Assert.Contains("'recording'", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not this one", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a denial ends the search: a later search path that has the file is not tried.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_PolicyDenial_StopsTheSearch()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "from base");
        directory.Write("two/a.txt", "from two");
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions
            {
                BaseDirectory = directory.Combine("base"),
                SearchPaths = [directory.Combine("two")],
                FileAccess = FileAccessPolicy.FromDelegate("deny", _ => FileAccessDecision.Deny("denied")),
            },
            Recording(opened));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal([Path.GetFullPath(directory.Combine("base/a.txt"))], opened);
    }

    /// <summary>
    ///     Validates that a policy that throws or answers nothing denies the file (fail closed), while a cancellation it
    ///     raises passes through.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_ThrowingOrNullPolicy_IsAccessDeniedAndCancellationPassesThrough()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        FileReferenceResolver With(FileAccessPolicy policy) =>
            Create(new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = policy });
        var throwing = With(FileAccessPolicy.FromDelegate("boom", _ => throw new InvalidOperationException("boom")));
        var silent = With(FileAccessPolicy.FromDelegate("silent", _ => null!));
        var canceling = With(FileAccessPolicy.FromDelegate("cancel", _ => throw new OperationCanceledException()));

        // Act
        var thrown = Assert.Throws<FileReferenceException>(() => throwing.Resolve("a.txt"));
        var none = Assert.Throws<FileReferenceException>(() => silent.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, thrown.Kind);
        Assert.Equal("the file-access policy failed", thrown.Reason);
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, none.Kind);
        Assert.Throws<OperationCanceledException>(() => canceling.Resolve("a.txt"));
    }

    /// <summary>
    ///     Validates that a cached file is read once but the policy is asked on every resolve, so a later denial is
    ///     honored.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_CachedFile_IsReCheckedOnEveryResolveButReadOnce()
    {
        // Arrange: a policy that allows the first two requests and denies the third
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var opened = new List<string>();
        var asked = 0;
        var policy = new RecordingPolicy(_ => ++asked <= 2 ? FileAccessDecision.Allow : FileAccessDecision.Deny("changed its mind"));
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = policy }, Recording(opened));

        // Act
        var first = resolver.Resolve("a.txt");
        var second = resolver.Resolve("a.txt");
        var third = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Same(first, second);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, third.Kind);
        Assert.Equal(3, policy.Requests.Count);
        Assert.Single(opened);
    }

    /// <summary>
    ///     Validates that a roots policy refuses a path as written outside its roots before the file is opened, and that
    ///     such a refusal does not count against the file limit.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_UnderRootsPreCheck_DeniesBeforeTheOpen()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "a");
        directory.Write("outside/x.txt", "x");
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions
            {
                BaseDirectory = directory.Combine("base"),
                FileAccess = FileAccessPolicy.UnderRoots(directory.Combine("base")),
                MaxFiles = 1,
            },
            Recording(opened));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../outside/x.txt"));
        var inside = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Equal("roots", ex.PolicyName);
        Assert.Null(ex.RealPath);
        Assert.Equal("a", Text(inside));
        Assert.Equal([Path.GetFullPath(directory.Combine("base/a.txt"))], opened);
    }

    /// <summary>
    ///     Validates in a folder that ignores letter case that a root and a base directory written in another letter
    ///     case still let a file inside be read, and that the real path of the file is in the letter case stored on
    ///     disk. Skips where the temporary folder compares letter case.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RootWrittenInAnotherLetterCase_ReadsTheFile()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        FileTestSupport.RequireCaseInsensitive(directory.Path);
        directory.Write("root/a.txt", "a");
        var upper = Path.GetFullPath(directory.Combine("root")).ToUpperInvariant();
        var resolver = new FileReferenceResolver(
            new FileReferenceOptions { BaseDirectory = upper, FileAccess = FileAccessPolicy.UnderRoots(upper) }, Ct);

        // Act
        var file = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal("a", Text(file));
        Assert.Equal(Path.Join(FileTestSupport.Canonical(directory.Combine("root")), "a.txt"), file!.RealPath);
    }

    /// <summary>
    ///     Validates that a restrictive policy fails closed when the real path is unavailable, while the default policy
    ///     still reads the file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RestrictivePolicyWithoutRealPath_IsRealPathUnavailable()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var unavailable = new FileOpenHooks { RealPathOf = _ => null };
        var restrictive = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = FileAccessPolicy.NoSymlinks },
            unavailable);
        var permissive = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, unavailable);

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => restrictive.Resolve("a.txt"));
        var file = permissive.Resolve("a.txt");

        // Assert
        Assert.Equal(FileReferenceFailureKind.RealPathUnavailable, ex.Kind);
        Assert.Equal("no-symlinks", ex.PolicyName);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.Ordinal);
        Assert.Equal("a", Text(file));
        Assert.Null(file!.RealPath);
    }

    /// <summary>
    ///     Validates that a handle whose type the platform cannot tell is refused as not a regular file under every
    ///     policy, the default included (fail closed), and that nothing is read.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_UnknownFileType_IsNotARegularFileUnderEveryPolicy()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var unknown = new FileOpenHooks { IsRegularFileOf = _ => null };
        var permissive = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, unknown);
        var restrictive = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = FileAccessPolicy.UnderRoots(directory.Path) },
            unknown);

        // Act
        var permissiveError = Assert.Throws<FileReferenceException>(() => permissive.Resolve("a.txt"));
        var restrictiveError = Assert.Throws<FileReferenceException>(() => restrictive.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, permissiveError.Kind);
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, restrictiveError.Kind);
        Assert.DoesNotContain(directory.Path, permissiveError.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that a file of the other mode cannot be the starting point of a reference.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RelativeToFromTheOtherMode_ThrowsArgumentException()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var onDisk = Create(new FileReferenceOptions { BaseDirectory = directory.Path });
        var viaCallback = Create(new FileReferenceOptions { FileResolver = new SandboxVirtualFiles().With("a.txt", "a").Resolve });
        var diskFile = onDisk.Resolve("a.txt");
        var logicalFile = viaCallback.Resolve("a.txt");

        // Act / Assert
        Assert.Throws<ArgumentException>(() => onDisk.Resolve("a.txt", logicalFile));
        Assert.Throws<ArgumentException>(() => viaCallback.Resolve("a.txt", diskFile));
    }

    /// <summary>
    ///     Validates that a file returned by another resolver - even one over the same tree that has read the same file -
    ///     cannot be the starting point of a reference, because its origin is another resolver's trust.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RelativeToFromAnotherResolver_ThrowsArgumentException()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        directory.Write("b.txt", "b");
        var first = Create(new FileReferenceOptions { BaseDirectory = directory.Path });
        var second = Create(new FileReferenceOptions { BaseDirectory = directory.Path });
        var fromFirst = first.Resolve("a.txt");
        var fromSecond = second.Resolve("a.txt");

        // Act
        var ex = Assert.Throws<ArgumentException>(() => second.Resolve("b.txt", fromFirst));

        // Assert: refused for the foreign file, while the resolver's own file is accepted
        Assert.Equal("relativeTo", ex.ParamName);
        Assert.Equal("b", Text(second.Resolve("b.txt", fromSecond)));
    }

    /// <summary>
    ///     Validates that the base directory of every request is the host-chosen directory the chain started from: the
    ///     search path the first file was found under, also for a reference relative to that file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_NestedReference_RequestBaseDirectoryIsTheChainOrigin()
    {
        // Arrange: the main file is only on the search path; the part lies next to it
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base"));
        directory.Write("lib/x/main.txt", "main");
        directory.Write("lib/x/part.txt", "part");
        var policy = RecordingPolicy.AllowingAll();
        var resolver = Create(new FileReferenceOptions
        {
            BaseDirectory = directory.Combine("base"),
            SearchPaths = [directory.Combine("lib")],
            FileAccess = policy,
        });

        // Act
        var main = resolver.Resolve("x/main.txt");
        var part = resolver.Resolve("part.txt", main);

        // Assert
        var origin = Path.GetFullPath(directory.Combine("lib"));
        Assert.Equal("part", Text(part));
        Assert.Equal(2, policy.Requests.Count);
        Assert.Equal(origin, policy.Requests[0].BaseDirectory);
        Assert.Equal(origin, policy.Requests[1].BaseDirectory);
        Assert.Equal(main!.Key, policy.Requests[1].Referrer);
    }

    /// <summary>
    ///     Validates on Windows that a local path whose opened file lies on a network share (a link to a UNC target,
    ///     injected through the real-path seam) is refused as a network path under every policy, without a host
    ///     directory in its message, and that the refusal is remembered without opening the file again.
    /// </summary>
    /// <param name="policyName">The policy: <c>any</c>, <c>no-symlinks</c> or <c>roots</c>.</param>
    [Theory]
    [InlineData("any")]
    [InlineData("no-symlinks")]
    [InlineData("roots")]
    public void FileReferenceResolver_Resolve_LocalPathWhoseRealPathIsANetworkShare_IsNetworkPathUnderEveryPolicy(string policyName)
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        const string share = @"\\server\share\a.txt";
        var policy = policyName switch
        {
            "no-symlinks" => FileAccessPolicy.NoSymlinks,
            "roots" => FileAccessPolicy.UnderRoots(directory.Path),
            _ => FileAccessPolicy.AllowAll,
        };
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Path, FileAccess = policy },
            new FileOpenHooks { BeforeOpen = opened.Add, RealPathOf = _ => share });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));
        var again = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NetworkPath, ex.Kind);
        Assert.Equal(share, ex.RealPath);
        Assert.Equal("it leads to a network location", ex.Reason);
        Assert.DoesNotContain(directory.Path, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FileReferenceFailureKind.NetworkPath, again.Kind);
        Assert.Single(opened);
    }

    /// <summary>
    ///     Validates on Windows that a reference with a reserved device name in any component (in any letter case, with
    ///     an extension, trailing spaces or dots, the superscript-digit forms, and the console names) is refused as an
    ///     invalid path before anything is opened, whether or not this Windows version rewrites the path to a device.
    /// </summary>
    /// <param name="reference">The reference.</param>
    [Theory]
    [InlineData("x/NUL")]
    [InlineData("NUL")]
    [InlineData("x/NUL ")]
    [InlineData("x/nul.txt")]
    [InlineData("x/Nul .txt")]
    [InlineData("x/AUX.tar.gz")]
    [InlineData("x/PRN.")]
    [InlineData("x/CON")]
    [InlineData("x/COM1")]
    [InlineData("x/lpt9")]
    [InlineData("x/COM\u00B9")]
    [InlineData("x/LPT\u00B3.txt")]
    [InlineData("x/CONIN$")]
    [InlineData("x/conout$")]
    [InlineData("NUL/a.txt")]
    public void FileReferenceResolver_Resolve_LegacyDeviceName_IsInvalidPathAndNoDeviceIsOpened(string reference)
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        var opened = new List<string>();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, Recording(opened));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));

        // Assert: refused before the open, so no path at all reached the opener
        Assert.Equal(FileReferenceFailureKind.InvalidPath, ex.Kind);
        Assert.Equal("the path names a device", ex.Reason);
        Assert.Empty(opened);
    }

    /// <summary>
    ///     Validates on Windows that with an extended-length base directory (<c>\\?\</c>) an absolute reference that the
    ///     system maps to a device (<c>C:/x/NUL</c> gives <c>\\.\NUL</c>) is still refused as an invalid path with
    ///     nothing opened, while a file under the extended-length base directory is still found.
    /// </summary>
    /// <param name="reference">The absolute reference.</param>
    [Theory]
    [InlineData("C:/x/NUL")]
    [InlineData("C:/x/nul ")]
    public void FileReferenceResolver_Resolve_LegacyDeviceNameWithExtendedLengthBaseDirectory_IsInvalidPathAndNoDeviceIsOpened(string reference)
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var extended = @"\\?\" + directory.Path;
        var opened = new List<string>();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = extended }, Recording(opened));

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));
        var inside = resolver.Resolve("a.txt");
        var reservedUnderExtended = Record.Exception(() => resolver.Resolve("NUL.txt"));

        // Assert: the device is refused before the open; the extended-length base directory keeps working, and a
        // reserved name under it is an ordinary (here missing) file, because \\?\ paths map no device names
        Assert.Equal(FileReferenceFailureKind.InvalidPath, ex.Kind);
        Assert.Equal("the path names a device", ex.Reason);
        Assert.NotNull(inside);
        Assert.Equal("a"u8.ToArray(), inside.Content.ToArray());
        Assert.Null(reservedUnderExtended);
        Assert.Equal(2, opened.Count);
        Assert.All(opened, path => Assert.StartsWith(@"\\?\", path, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates on Windows that a base directory in a device namespace other than an ordinary extended-length drive
    ///     or volume root (<c>\\?\GLOBALROOT\</c>, <c>\\?\UNC\</c>, <c>\\?\pipe\</c>, <c>\\.\</c>) gives no exemption: a
    ///     relative reference under it is refused as a device path before anything is opened.
    /// </summary>
    /// <param name="baseDirectory">The base directory.</param>
    [Theory]
    [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume1\docs")]
    [InlineData(@"\\?\UNC\server\share\docs")]
    [InlineData(@"\\?\pipe\docs")]
    [InlineData(@"\\.\C:\docs")]
    public void FileReferenceResolver_Resolve_DeviceNamespaceBaseDirectory_IsInvalidPathAndNothingIsOpened(string baseDirectory)
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        var opened = new List<string>();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = baseDirectory }, Recording(opened));

        // Act
        var plain = Assert.Throws<FileReferenceException>(() => resolver.Resolve("a.txt"));
        var climbing = Assert.Throws<FileReferenceException>(() => resolver.Resolve("../../HarddiskVolume2/a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.InvalidPath, plain.Kind);
        Assert.Equal("the path names a device", plain.Reason);
        Assert.Equal(FileReferenceFailureKind.InvalidPath, climbing.Kind);
        Assert.Empty(opened);
    }

    /// <summary>
    ///     Validates on Windows that a base directory given as an ordinary extended-length volume path
    ///     (<c>\\?\Volume{GUID}\...</c>) keeps working: a file under it is read. Skips when the volume GUID path of the
    ///     temporary folder's drive cannot be determined.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_VolumeGuidBaseDirectory_ReadsTheFile()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        directory.Write("a.txt", "a");
        var full = Path.GetFullPath(directory.Path);
        var volume = FileTestSupport.TryGetVolumeGuidPath(full);
        if (volume is null)
        {
            Assert.Skip("The volume GUID path of the temporary folder's drive cannot be determined.");
        }

        var resolver = Create(new FileReferenceOptions { BaseDirectory = volume + full[Path.GetPathRoot(full)!.Length..] });

        // Act
        var file = resolver.Resolve("a.txt");

        // Assert
        Assert.Equal("a", Text(file));
    }

    /// <summary>
    ///     Validates on Windows that a file on a volume without a drive letter, whose real path and whose starting folder
    ///     Windows reports in the volume GUID form (<c>\\?\Volume{GUID}\...</c>, injected through the seams), is judged
    ///     by the no-symlinks policy instead of failing closed as unknown: the real path below the folder as written is
    ///     allowed, and one in another folder of the volume is denied.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_RealPathOnAVolumeWithoutADriveLetter_IsJudgedByNoSymlinks()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        const string Volume = @"\\?\Volume{67589fd6-ee90-4e7d-9ad7-a17168a66d75}\";
        using var directory = new SandboxTempDirectory();
        directory.Write("base/a.txt", "a");
        var options = new FileReferenceOptions { BaseDirectory = directory.Combine("base"), FileAccess = FileAccessPolicy.NoSymlinks };
        var inside = Create(options, new FileOpenHooks { DirectoryLocationOf = _ => Volume + "base", RealPathOf = _ => Volume + @"base\a.txt" });
        var elsewhere = Create(options, new FileOpenHooks { DirectoryLocationOf = _ => Volume + "base", RealPathOf = _ => Volume + @"other\a.txt" });

        // Act
        var allowed = inside.Resolve("a.txt");
        var denied = Assert.Throws<FileReferenceException>(() => elsewhere.Resolve("a.txt"));

        // Assert
        Assert.Equal("a", Text(allowed));
        Assert.Equal(Volume + @"base\a.txt", allowed!.RealPath);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, denied.Kind);
        Assert.Equal("no-symlinks", denied.PolicyName);
        Assert.Equal(Volume + @"other\a.txt", denied.RealPath);
    }

    /// <summary>
    ///     Validates that the message of a denied absolute reference echoes the reference exactly as written, which the
    ///     author supplied, but never adds the real path of the opened file or the base directory; those stay in the
    ///     properties for trusted callers.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_AbsoluteReferenceDenied_MessageEchoesItButNotTheRealPathOrBase()
    {
        // Arrange: the file is reached by an absolute reference, and its real path is reported somewhere else entirely
        using var directory = new SandboxTempDirectory();
        var file = directory.Write("files/a.txt", "a");
        var baseDirectory = Path.GetFullPath(directory.Combine("base-folder"));
        Directory.CreateDirectory(baseDirectory);
        var reference = Path.GetFullPath(file).Replace('\\', '/');
        var real = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "real-secret-location", "x.txt"));
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = baseDirectory, FileAccess = FileAccessPolicy.UnderRoots(directory.Path) },
            new FileOpenHooks { RealPathOf = _ => real });

        // Act
        var ex = Assert.Throws<FileReferenceException>(() => resolver.Resolve(reference));

        // Assert
        Assert.Equal(FileReferenceFailureKind.AccessDenied, ex.Kind);
        Assert.Contains(reference, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("real-secret-location", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(baseDirectory, ex.Message, StringComparison.Ordinal);
        Assert.Equal(real, ex.RealPath);
    }

    /// <summary>
    ///     Validates that a configured directory that is not a valid path is reported on first use.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Resolve_InvalidBaseDirectory_IsInvalidBaseDirectory()
    {
        // Arrange
        var invalidBase = Create(new FileReferenceOptions { BaseDirectory = "bad\0dir" });
        var invalidSearch = Create(new FileReferenceOptions { SearchPaths = ["bad\0dir"] });

        // Act
        var baseError = Assert.Throws<FileReferenceException>(() => invalidBase.Resolve("a.txt"));
        var searchError = Assert.Throws<FileReferenceException>(() => invalidSearch.Resolve("a.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.InvalidBaseDirectory, baseError.Kind);
        Assert.Equal("bad?dir", baseError.Reference);
        Assert.Equal(FileReferenceFailureKind.InvalidBaseDirectory, searchError.Kind);
    }

    /// <summary>
    ///     Validates that invalid options are rejected when the resolver is created.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_Constructor_InvalidArguments_Throw()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => new FileReferenceResolver(null!));
        Assert.Throws<ArgumentNullException>(() => new FileReferenceResolver(new FileReferenceOptions { SearchPaths = null! }));
        Assert.Throws<ArgumentNullException>(() => new FileReferenceResolver(new FileReferenceOptions { FileAccess = null! }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileReferenceResolver(new FileReferenceOptions { MaxFileBytes = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileReferenceResolver(new FileReferenceOptions { MaxFileBytes = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileReferenceResolver(new FileReferenceOptions { MaxFiles = -1 }));
    }

    /// <summary>
    ///     Validates that the top-level file a host names is read whatever the policy (even outside the base directory and
    ///     under a policy that denies everything), that a reference inside it is still judged by the policy with the
    ///     top-level folder as its origin, and that a reference back to the top-level file gets the policy too.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_ResolveTopLevel_DenyingPolicy_ReadsTheFileAndChecksItsReferences()
    {
        // Arrange: the top-level file lies outside the base directory; the policy denies everything it is asked
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base"));
        directory.Write("top/doc.txt", "top");
        directory.Write("top/image.txt", "image");
        var policy = new RecordingPolicy(_ => FileAccessDecision.Deny("nothing may be read"));
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base"), FileAccess = policy });

        // Act
        var top = resolver.ResolveTopLevel("../top/doc.txt");
        var reference = Assert.Throws<FileReferenceException>(() => resolver.Resolve("image.txt", top));
        var back = Assert.Throws<FileReferenceException>(() => resolver.Resolve("doc.txt", top));
        var again = resolver.ResolveTopLevel(directory.Combine("top/doc.txt"));
        var missing = resolver.ResolveTopLevel("missing.txt");

        // Assert: the policy was asked only for the references, with the top-level folder as the origin
        Assert.Equal("top", Text(top));
        Assert.Same(top, again);
        Assert.Null(missing);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, reference.Kind);
        Assert.Equal(FileReferenceFailureKind.AccessDenied, back.Kind);
        Assert.Equal(2, policy.Requests.Count);
        Assert.All(policy.Requests, request =>
            Assert.Equal(Path.GetFullPath(directory.Combine("top")), request.BaseDirectory));
    }

    /// <summary>
    ///     Validates that a top-level path that names a directory is not a regular file, as for a reference.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_ResolveTopLevel_Directory_IsNotARegularFile()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        Directory.CreateDirectory(directory.Combine("base/dir.txt"));
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Combine("base") });

        // Act
        var error = Assert.Throws<FileReferenceException>(() => resolver.ResolveTopLevel("dir.txt"));

        // Assert
        Assert.Equal(FileReferenceFailureKind.NotARegularFile, error.Kind);
    }

    /// <summary>
    ///     Validates on Windows that the top-level file the caller names is opened as given even in a spelling that a
    ///     reference may not use (an extended-length <c>\\?\</c> path), while the same spelling written as a reference is
    ///     refused as a device path before anything is opened: the refusals that keep a document from reaching devices
    ///     and the network apply to referenced files only.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_ResolveTopLevel_PathRefusedAsAReference_IsOpenedAsGiven()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(FileTestSupport.WindowsOnly);
        }

        using var directory = new SandboxTempDirectory();
        var extended = @"\\?\" + Path.GetFullPath(directory.Write("a.txt", "a"));
        var opened = new List<string>();
        var resolver = Create(new FileReferenceOptions { BaseDirectory = directory.Path }, Recording(opened));

        // Act
        var reference = Assert.Throws<FileReferenceException>(() => resolver.Resolve(extended));
        var openedByReference = opened.Count;
        var topLevel = resolver.ResolveTopLevel(extended);

        // Assert
        Assert.Equal(FileReferenceFailureKind.InvalidPath, reference.Kind);
        Assert.Equal(0, openedByReference);
        Assert.Equal("a", Text(topLevel));
        Assert.Equal([extended], opened);
    }

    /// <summary>
    ///     Validates that the top-level file takes a slot of the file limit, so one more distinct file is refused before
    ///     it is opened, and that the callback mode has no top-level file.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_ResolveTopLevel_TakesAFileSlot()
    {
        // Arrange
        using var directory = new SandboxTempDirectory();
        directory.Write("base/doc.txt", "top");
        directory.Write("base/a.txt", "a");
        directory.Write("base/b.txt", "b");
        var opened = new List<string>();
        var resolver = Create(
            new FileReferenceOptions { BaseDirectory = directory.Combine("base"), MaxFiles = 2 },
            Recording(opened));
        var callback = Create(new FileReferenceOptions { FileResolver = _ => null });

        // Act
        var top = resolver.ResolveTopLevel("doc.txt");
        var a = resolver.Resolve("a.txt", top);
        var error = Assert.Throws<FileReferenceException>(() => resolver.Resolve("b.txt", top));

        // Assert
        Assert.Equal("a", Text(a));
        Assert.Equal(FileReferenceFailureKind.TooManyFiles, error.Kind);
        Assert.Equal(2, opened.Count);
        Assert.Throws<InvalidOperationException>(() => callback.ResolveTopLevel("doc.txt"));
    }

    /// <summary>
    ///     Validates that a text is classified as a <c>file:</c> URI: not one, local (the long and the short form, in
    ///     any case of the scheme), with a host (<c>localhost</c>, a server, a UNC form), or malformed.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The name of the expected kind.</param>
    [Theory]
    [InlineData("a.png", "NotFileUri")]
    [InlineData("http://h/a.png", "NotFileUri")]
    [InlineData("file:///tmp/a.png", "Local")]
    [InlineData("file:/tmp/a.png", "Local")]
    [InlineData("FILE:/tmp/a.png", "Local")]
    [InlineData("file:/C:/a.png", "Local")]
    [InlineData("file://localhost/a.png", "HasHost")]
    [InlineData("file://server/share/a.png", "HasHost")]
    [InlineData("file:////server/share/a.png", "HasHost")]
    [InlineData("file://[/a.png", "Malformed")]
    [InlineData("file:", "Malformed")]
    public void FileReferenceResolver_ParseFileUri_ClassifiesFileUris(string text, string expected)
    {
        // Act
        var kind = FileReferenceResolver.ParseFileUri(text, out var path);

        // Assert
        Assert.Equal(expected, kind.ToString());
        Assert.Equal(kind == FileReferenceResolver.FileUriKind.Local, !string.IsNullOrEmpty(path));
    }

    /// <summary>
    ///     Validates that the short form <c>file:/x</c> names the same local path as the long form <c>file:///x</c>.
    /// </summary>
    [Fact]
    public void FileReferenceResolver_ParseFileUri_ShortAndLongFormGiveTheSamePath()
    {
        // Act
        var shortKind = FileReferenceResolver.ParseFileUri("file:/tmp/a%20b.png", out var shortPath);
        var longKind = FileReferenceResolver.ParseFileUri("file:///tmp/a%20b.png", out var longPath);

        // Assert
        Assert.Equal(FileReferenceResolver.FileUriKind.Local, shortKind);
        Assert.Equal(FileReferenceResolver.FileUriKind.Local, longKind);
        Assert.Equal(longPath, shortPath);
        Assert.EndsWith("a b.png", shortPath, StringComparison.Ordinal);
    }
}
