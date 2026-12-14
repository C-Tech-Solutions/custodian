using System.IO.Enumeration;
using System.Security.AccessControl;
using System.Security.Principal;
using Custodian.Core.Scanning;
using IOFileSystemEntry = System.IO.Enumeration.FileSystemEntry;

namespace Custodian.Tests;

/// <summary>
/// <see cref="DirectoryRecordListing"/> replaces <see cref="FileSystemEnumerable{TResult}"/> in the recursive
/// engine, so everything it returns or throws is compared with what .NET returns or throws for the same folder.
/// </summary>
public sealed class DirectoryRecordListingTests : IDisposable
{
    private static readonly EnumerationOptions DotNetOptions = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "CustodianTests", Guid.NewGuid().ToString("N"));

    public DirectoryRecordListingTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void ListsTheSameEntriesInTheSameOrderAsDotNet()
    {
        Directory.CreateDirectory(Path.Combine(_root, "folder"));
        Directory.CreateDirectory(Path.Combine(_root, ".hidden-folder"));
        File.WriteAllBytes(Path.Combine(_root, "empty.bin"), []);
        File.WriteAllBytes(Path.Combine(_root, "small.txt"), new byte[100]);
        File.WriteAllBytes(Path.Combine(_root, "larger.dat"), new byte[70_000]);
        File.WriteAllText(Path.Combine(_root, "\u00fcn\u00efc\u00f6d\u00e9 \u2603.txt"), "snow");
        var hidden = Path.Combine(_root, "hidden-system.sys");
        File.WriteAllBytes(hidden, new byte[3]);
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly);
        var old = Path.Combine(_root, "old.txt");
        File.WriteAllText(old, "old");
        File.SetLastWriteTimeUtc(old, new DateTime(1601, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var future = Path.Combine(_root, "future.txt");
        File.WriteAllText(future, "future");
        File.SetLastWriteTimeUtc(future, new DateTime(3000, 6, 7, 8, 9, 10, DateTimeKind.Utc));

        // Enough long names to need several 64 KB batches.
        for (var i = 0; i < 1_500; i++)
        {
            File.WriteAllBytes(Path.Combine(_root, $"batch-{i:D5}-{new string('x', 60)}.bin"), new byte[i % 7]);
        }

        var expected = ListWithDotNet(_root);
        var actual = ListWithRecords(_root);
        File.SetAttributes(hidden, FileAttributes.Normal);

        Assert.Equal(1_509, expected.Count);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ListsLongPathsAndNamesEndingInADotLikeTheRecursiveEngineDidBefore()
    {
        var deep = _root;
        while (deep.Length < 300)
        {
            deep = Path.Combine(deep, new string('d', 40));
        }

        Directory.CreateDirectory(deep);
        File.WriteAllText(Path.Combine(deep, "in-long-path.txt"), "long");
        var dotted = @"\\?\" + Path.Combine(_root, "ends with dot.");
        Directory.CreateDirectory(dotted);
        File.WriteAllText(Path.Combine(dotted, "in-dotted.txt"), "dot");

        foreach (var directory in new[] { deep, Path.Combine(_root, "ends with dot.") })
        {
            var listingPath = RecursiveScanFileSystem.ToListingPath(directory);
            var expected = ListWithDotNet(listingPath);
            var actual = RecursiveScanFileSystem.Instance.EnumerateEntries(directory).Select(WithoutAllocation).ToList();

            Assert.Single(expected);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void ReturnsTheRecordAllocation()
    {
        File.WriteAllBytes(Path.Combine(_root, "empty.bin"), []);
        File.WriteAllBytes(Path.Combine(_root, "one-megabyte.bin"), new byte[1 << 20]);

        var items = new DirectoryRecordListing(_root).ToDictionary(item => item.Name);

        Assert.Equal(0, items["empty.bin"].AllocationSize);
        Assert.Equal(1 << 20, items["one-megabyte.bin"].AllocationSize);
    }

    [Fact]
    public void CanBeListedAgain()
    {
        File.WriteAllText(Path.Combine(_root, "a.txt"), "a");
        var listing = new DirectoryRecordListing(_root);

        Assert.Single(listing);
        Assert.Single(listing);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData(@"missing\child")]
    [InlineData("a-file.txt")]
    [InlineData("name-too-long")]
    [InlineData("trailing-dot-missing.")]
    public void ThrowsWhatDotNetThrows(string relativePath)
    {
        File.WriteAllText(Path.Combine(_root, "a-file.txt"), "not a folder");
        var path = relativePath switch
        {
            "name-too-long" => Path.Combine(_root, new string('n', 300)),
            "trailing-dot-missing." => RecursiveScanFileSystem.ToListingPath(Path.Combine(_root, relativePath)),
            _ => Path.Combine(_root, relativePath)
        };

        AssertSameException(path);
    }

    [Fact]
    public void ThrowsWhatDotNetThrowsForAFolderItCannotList()
    {
        var denied = Path.Combine(_root, "denied");
        var info = Directory.CreateDirectory(denied);
        var user = WindowsIdentity.GetCurrent().User!;
        var rule = new FileSystemAccessRule(user, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        try
        {
            var exception = AssertSameException(denied);
            Assert.IsType<UnauthorizedAccessException>(exception);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            info.SetAccessControl(security);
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

    private static Exception AssertSameException(string path)
    {
        var expected = Assert.ThrowsAny<Exception>(() => ListWithDotNet(path));
        var actual = Assert.ThrowsAny<Exception>(() => ListWithRecords(path));

        Assert.Equal(expected.GetType(), actual.GetType());
        Assert.Equal(expected.Message, actual.Message);
        Assert.Equal(expected.HResult, actual.HResult);
        return actual;
    }

    private static List<ScanItem> ListWithDotNet(string path)
        => new FileSystemEnumerable<ScanItem>(
                path,
                static (ref IOFileSystemEntry entry) => new ScanItem(
                    entry.FileName.ToString(),
                    entry.Attributes,
                    entry.Length,
                    entry.LastWriteTimeUtc,
                    0),
                DotNetOptions)
            .ToList();

    private static List<ScanItem> ListWithRecords(string path)
        => new DirectoryRecordListing(path).Select(WithoutAllocation).ToList();

    private static ScanItem WithoutAllocation(ScanItem item) => item with { AllocationSize = 0 };
}
