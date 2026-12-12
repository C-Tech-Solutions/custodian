using Custodian.Core.Scanning;

namespace Custodian.Tests;

/// <summary>
/// What the Allocated option reports for a file: what <c>GetCompressedFileSizeW</c> reports, which is what
/// Explorer shows as "Size on disk" for compressed and sparse files. Fixture files are created, compressed
/// and made sparse only under this test's own temp folder.
/// </summary>
public sealed class AllocatedSizeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "CustodianTests", Guid.NewGuid().ToString("N"));

    public AllocatedSizeTests()
    {
        Directory.CreateDirectory(_root);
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
