using System.Runtime.InteropServices;
using System.Text;
using Custodian.Core.Model;
using Custodian.Core.Scanning;
using Microsoft.Win32.SafeHandles;

namespace Custodian.Tests;

/// <summary>
/// What the Allocated option reports for a file: what <c>GetCompressedFileSizeW</c> reports, which is what
/// Explorer shows as "Size on disk" for compressed and sparse files. Fixture files are created, compressed
/// and made sparse only under this test's own temp folder.
/// </summary>
public sealed class AllocatedSizeTests : IDisposable
{
    internal const uint FsctlSetCompression = 0x0009C040;
    internal const uint FsctlSetSparse = 0x000900C4;
    private const uint FsctlSetExternalBacking = 0x0009030C;
    private static readonly byte[] TextLine = Encoding.ASCII.GetBytes("the quick brown fox jumps over the lazy dog\r\n");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "CustodianTests", Guid.NewGuid().ToString("N"));

    public AllocatedSizeTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task PlainFilesReportTheirLengthWithoutBeingOpened()
    {
        int[] lengths = [0, 1, 100, 700, 5_000, 70_000, 1 << 20];
        foreach (var length in lengths)
        {
            await File.WriteAllBytesAsync(Path.Combine(_root, $"plain-{length}.bin"), new byte[length]);
        }

        var (result, probed) = await ScanAsync();

        Assert.Equal(lengths.Length, result.Root.Children.Count);
        foreach (var entry in result.Root.Children)
        {
            Assert.Equal(entry.LogicalSizeBytes, entry.AllocatedSizeBytes);
            Assert.Equal(FileSizeUtilities.GetAllocatedSize(entry.FullPath, -1), entry.AllocatedSizeBytes);
        }

        Assert.Equal(lengths.Sum(), result.Root.AllocatedSizeBytes);
        Assert.Empty(probed);
    }

    [Fact]
    public async Task CompressedFilesReportTheirCompressedSizeWithoutBeingOpened()
    {
        var text = Path.Combine(_root, "compressed-text.txt");
        var small = Path.Combine(_root, "compressed-small.txt");
        var random = Path.Combine(_root, "compressed-random.bin");
        if (!TryCreateFile(text, FsctlSetCompression, stream => WriteText(stream, 1 << 20)) ||
            !TryCreateFile(small, FsctlSetCompression, stream => WriteText(stream, 100)) ||
            !TryCreateFile(random, FsctlSetCompression, stream => stream.Write(RandomBytes(200_000))))
        {
            return;
        }

        var (result, probed) = await ScanAsync();

        var compressed = AssertMatchesProbe(result, text);
        Assert.True(compressed.AllocatedSizeBytes < compressed.LogicalSizeBytes / 2, $"Allocated {compressed.AllocatedSizeBytes:n0}.");
        Assert.Equal(100, AssertMatchesProbe(result, small).AllocatedSizeBytes);
        Assert.Equal(200_000, AssertMatchesProbe(result, random).AllocatedSizeBytes);
        Assert.Empty(probed);
    }

    [Fact]
    public async Task SparseFilesReportTheirAllocatedSizeWithoutBeingOpened()
    {
        var partlyWritten = Path.Combine(_root, "sparse-64k-of-16mb.bin");
        var empty = Path.Combine(_root, "sparse-empty-16mb.bin");
        var created = TryCreateFile(partlyWritten, FsctlSetSparse, stream =>
        {
            stream.SetLength(16 << 20);
            stream.Position = 8 << 20;
            stream.Write(Enumerable.Repeat((byte)1, 65_536).ToArray());
        });
        if (!created || !TryCreateFile(empty, FsctlSetSparse, stream => stream.SetLength(16 << 20)))
        {
            return;
        }

        var (result, probed) = await ScanAsync();

        Assert.Equal(65_536, AssertMatchesProbe(result, partlyWritten).AllocatedSizeBytes);
        Assert.Equal(0, AssertMatchesProbe(result, empty).AllocatedSizeBytes);
        Assert.Empty(probed);
    }

    [Fact]
    public async Task WofCompressedFilesAreProbed()
    {
        var wof = Path.Combine(_root, "wof-xpress4k.txt");
        var plain = Path.Combine(_root, "plain.txt");
        await File.WriteAllBytesAsync(plain, new byte[5_000]);
        if (!TryCreateWofFile(wof))
        {
            return;
        }

        var (result, probed) = await ScanAsync();

        var entry = AssertMatchesProbe(result, wof);
        Assert.True(entry.AllocatedSizeBytes < entry.LogicalSizeBytes / 2, $"Allocated {entry.AllocatedSizeBytes:n0}.");
        Assert.Equal(5_000, AssertMatchesProbe(result, plain).AllocatedSizeBytes);
        Assert.Equal([wof], probed);
    }

    [Theory]
    [InlineData(123, 123, 123)] // resident
    [InlineData(5_000, 8_192, 5_000)] // plain: whole clusters, reported as the length
    [InlineData(60_000, 16_384, 16_384)] // compressed or sparse: the clusters in use
    [InlineData(200_000, 200_704, 200_000)] // compressed data that did not shrink: capped at the length
    [InlineData(16 << 20, 0, 0)] // sparse with no data written
    public void MftRecordSizesReportWhatTheProbeReports(long logical, long allocated, long expected)
    {
        var options = new ScanOptions(@"C:\", ScanMode.Mft, CollectAllocatedSize: true);
        var size = new NtfsRecordSize(logical, allocated);

        Assert.Equal((logical, expected), size.Report(@"C:\does-not-exist\file.bin", options));
        Assert.Equal((logical, logical), size.Report(@"C:\does-not-exist\file.bin", options with { CollectAllocatedSize = false }));
    }

    [Fact]
    public void MftProbesWofCompressedFiles()
    {
        var wof = Path.Combine(_root, "wof-xpress4k.txt");
        if (!TryCreateWofFile(wof))
        {
            return;
        }

        var options = new ScanOptions(@"C:\", ScanMode.Mft, CollectAllocatedSize: true);
        var (logical, allocated) = new NtfsRecordSize(1 << 20, 0, IsWofCompressed: true).Report(wof, options);

        Assert.Equal(1 << 20, logical);
        Assert.Equal(FileSizeUtilities.GetAllocatedSize(wof, -1), allocated);
        Assert.InRange(allocated, 1, (1 << 20) / 2);
    }

    [Fact]
    public async Task WithoutTheOptionCompressedFilesReportTheirLength()
    {
        var text = Path.Combine(_root, "compressed-text.txt");
        if (!TryCreateFile(text, FsctlSetCompression, stream => WriteText(stream, 1 << 20)))
        {
            return;
        }

        var (result, probed) = await ScanAsync(collectAllocatedSize: false);

        var entry = Assert.Single(result.Root.Children);
        Assert.Equal(1 << 20, entry.LogicalSizeBytes);
        Assert.Equal(1 << 20, entry.AllocatedSizeBytes);
        Assert.Empty(probed);
    }

    [Fact]
    public void ProbeReadsNamesEndingInADotOrSpaceAndPathsPastMaxPath()
    {
        Directory.CreateDirectory(@"\\?\" + Path.Combine(_root, "dotted."));
        var dottedFile = Path.Combine(_root, "dotted.", "file ");
        File.WriteAllBytes(@"\\?\" + dottedFile, new byte[100]);
        var deep = _root;
        while (deep.Length < 280)
        {
            deep = Path.Combine(deep, new string('d', 40));
        }

        Directory.CreateDirectory(deep);
        var deepFile = Path.Combine(deep, "file.bin");
        File.WriteAllBytes(deepFile, new byte[100]);

        Assert.Equal(100, FileSizeUtilities.GetAllocatedSize(dottedFile, -1));
        Assert.Equal(100, FileSizeUtilities.GetAllocatedSize(deepFile, -1));
    }

    /// <summary>
    /// Compressed, sparse and WOF files in a folder whose name ends in a dot, with a name that ends in a space,
    /// and past 260 characters: the plain path form can't open them, so a lookup by plain path would show their
    /// length. Both the recursive scan and the MFT scan's lookup by path report what the probe reports.
    /// </summary>
    [Fact]
    public async Task FilesUnderPathsThePlainFormCannotOpenReportTheirAllocatedSize()
    {
        var dotted = Path.Combine(_root, "dotted.");
        var deep = _root;
        while (deep.Length < 280)
        {
            deep = Path.Combine(deep, new string('d', 40));
        }

        Directory.CreateDirectory(@"\\?\" + dotted);
        Directory.CreateDirectory(@"\\?\" + deep);
        (string Path, uint Fsctl)[] files =
        [
            (Path.Combine(dotted, "compressed.txt"), FsctlSetCompression),
            (Path.Combine(_root, "compressed "), FsctlSetCompression),
            (Path.Combine(deep, "compressed.txt"), FsctlSetCompression),
            (Path.Combine(dotted, "sparse "), FsctlSetSparse),
            (Path.Combine(deep, "sparse.bin"), FsctlSetSparse),
        ];
        foreach (var (path, fsctl) in files)
        {
            var created = TryCreateFile(@"\\?\" + path, fsctl, stream =>
            {
                if (fsctl == FsctlSetCompression)
                {
                    WriteText(stream, 1 << 20);
                }
                else
                {
                    stream.SetLength(16 << 20);
                    stream.Position = 8 << 20;
                    stream.Write(Enumerable.Repeat((byte)1, 65_536).ToArray());
                }
            });
            if (!created)
            {
                return;
            }
        }

        // Only the WOF files the volume let this test create are expected to be probed.
        string[] wofFiles = [.. new[] { Path.Combine(dotted, "wof "), Path.Combine(deep, "wof.txt") }
            .Where(path => TryCreateWofFile(@"\\?\" + path))];

        var (result, probed) = await ScanAsync();

        var options = new ScanOptions(@"C:\", ScanMode.Mft, CollectAllocatedSize: true);
        foreach (var path in files.Select(file => file.Path).Concat(wofFiles))
        {
            var entry = FindEntry(result.Root, path);
            Assert.Equal(FileSizeUtilities.GetAllocatedSize(path, -1), entry.AllocatedSizeBytes);
            Assert.True(entry.AllocatedSizeBytes < entry.LogicalSizeBytes / 2, $"{path}: allocated {entry.AllocatedSizeBytes:n0}.");
            Assert.Equal((entry.LogicalSizeBytes, entry.AllocatedSizeBytes), NtfsRecordSizeResolver.ResolveFromPath(path, options));
        }

        // Only WOF files are opened: the folder listing holds the size of the others.
        Assert.Equal(wofFiles.Order(StringComparer.Ordinal), probed.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(@"C:\Data\file.txt", @"C:\Data\file.txt")]
    [InlineData(@"C:\Data.\file.txt", @"\\?\C:\Data.\file.txt")]
    [InlineData(@"C:\Data\file ", @"\\?\C:\Data\file ")]
    [InlineData(@"\\server\share\dir.\file.txt", @"\\?\UNC\server\share\dir.\file.txt")]
    [InlineData(@"\\?\C:\Data\file.", @"\\?\C:\Data\file.")]
    public void ProbePathUsesTheExtendedFormOnlyWhereNeeded(string path, string expected)
    {
        Assert.Equal(expected, FileSizeUtilities.ToProbePath(path));
    }

    [Fact]
    public void ProbePathUsesTheExtendedFormPastMaxPath()
    {
        var path = @"C:\" + string.Join('\\', Enumerable.Repeat(new string('d', 40), 7)) + @"\file.txt";

        Assert.Equal(@"\\?\" + path, FileSizeUtilities.ToProbePath(path));
        Assert.Equal(@"\\?\UNC\server\share\" + path[3..], FileSizeUtilities.ToProbePath(@"\\server\share\" + path[3..]));
    }

    private async Task<(ScanResult Result, List<string> Probed)> ScanAsync(bool collectAllocatedSize = true)
    {
        var fileSystem = new ProbeRecordingFileSystem();
        var result = await new RecursiveScanProvider(fileSystem).ScanAsync(
            new ScanOptions(_root, ScanMode.Recursive, CollectAllocatedSize: collectAllocatedSize),
            null,
            CancellationToken.None);
        Assert.Empty(result.SkippedEntries);
        return (result, [.. fileSystem.Probed]);
    }

    private static FileSystemEntry FindEntry(FileSystemEntry root, string path)
    {
        var stack = new Stack<FileSystemEntry>([root]);
        while (stack.TryPop(out var entry))
        {
            if (entry.FullPath == path)
            {
                return entry;
            }

            foreach (var child in entry.Children)
            {
                stack.Push(child);
            }
        }

        throw new Xunit.Sdk.XunitException($"The scan has no entry for {path}.");
    }

    /// <summary>The scan reports what <c>GetCompressedFileSizeW</c> reports for the file.</summary>
    private static FileSystemEntry AssertMatchesProbe(ScanResult result, string path)
    {
        var entry = Assert.Single(result.Root.Children, child => child.FullPath == path);
        Assert.Equal(FileSizeUtilities.GetAllocatedSize(path, -1), entry.AllocatedSizeBytes);
        return entry;
    }

    /// <summary>
    /// Creates a file, applies <paramref name="fsctl"/> while it is empty, then writes it. Data is flushed before
    /// the file is closed, so its directory record shows the final allocation. False if the volume refuses.
    /// </summary>
    internal static bool TryCreateFile(string path, uint fsctl, Action<FileStream> write)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite);
        byte[]? input = fsctl == FsctlSetCompression ? [1, 0] : null;
        if (!DeviceIoControl(stream.SafeFileHandle, fsctl, input, input?.Length ?? 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            return false;
        }

        write(stream);
        stream.Flush(flushToDisk: true);
        return true;
    }

    /// <summary>Writes 1 MB of text, then compresses it with WOF (XPRESS4K). False if the volume refuses.</summary>
    internal static bool TryCreateWofFile(string path)
    {
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
        {
            WriteText(stream, 1 << 20);
        }

        // WOF_EXTERNAL_INFO (version 1, file provider) and FILE_PROVIDER_EXTERNAL_INFO_V1 (version 1, XPRESS4K).
        var backing = new byte[20];
        foreach (var (offset, value) in new[] { (0, 1), (4, 2), (8, 1), (12, 0), (16, 0) })
        {
            BitConverter.TryWriteBytes(backing.AsSpan(offset), value);
        }

        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        return DeviceIoControl(file.SafeFileHandle, FsctlSetExternalBacking, backing, backing.Length, IntPtr.Zero, 0, out _, IntPtr.Zero);
    }

    internal static void WriteText(FileStream stream, int length)
    {
        for (var written = 0; written < length; written += TextLine.Length)
        {
            stream.Write(TextLine, 0, Math.Min(TextLine.Length, length - written));
        }
    }

    private static byte[] RandomBytes(int length)
    {
        var bytes = new byte[length];
        new Random(7).NextBytes(bytes);
        return bytes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device,
        uint controlCode,
        byte[]? input,
        int inputSize,
        IntPtr output,
        int outputSize,
        out int bytesReturned,
        IntPtr overlapped);

    /// <summary>The real file system, recording each file whose allocated size is probed.</summary>
    private sealed class ProbeRecordingFileSystem : IRecursiveScanFileSystem
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Probed { get; } = new();

        public bool DirectoryExists(string path)
            => RecursiveScanFileSystem.Instance.DirectoryExists(path);

        public IEnumerable<ScanItem> EnumerateEntries(string directoryPath)
            => RecursiveScanFileSystem.Instance.EnumerateEntries(directoryPath);

        public bool IsCloudFilesReparsePoint(string directoryPath)
            => RecursiveScanFileSystem.Instance.IsCloudFilesReparsePoint(directoryPath);

        public long GetAllocatedSize(string path, long fallbackLength)
        {
            Probed.Enqueue(path);
            return RecursiveScanFileSystem.Instance.GetAllocatedSize(path, fallbackLength);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(@"\\?\" + _root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
