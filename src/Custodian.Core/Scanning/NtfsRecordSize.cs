using Custodian.Core.Model;

namespace Custodian.Core.Scanning;

/// <summary>
/// A file's unnamed <c>$DATA</c> stream as its file record shows it. <see cref="AllocatedSize"/> is the space the
/// stream takes: whole clusters for a plain stream, the clusters in use for a compressed or sparse one.
/// <see cref="IsWofCompressed"/> marks a file with a WOF reparse point (<c>compact /exe</c>, CompactOS), whose data
/// is in a named stream while the unnamed one is empty.
/// </summary>
internal readonly record struct NtfsRecordSize(long LogicalSize, long AllocatedSize, bool IsWofCompressed = false)
{
    /// <summary>
    /// The sizes a scan reports. With the Allocated option this is what <c>GetCompressedFileSizeW</c> reports, as
    /// in the recursive engine: the length of a plain file, and the clusters in use, up to the length, of a
    /// compressed or sparse one. A WOF-compressed file's record does not show its size, so that file is probed.
    /// </summary>
    public (long LogicalSize, long AllocatedSize) Report(string fullPath, ScanOptions options)
    {
        if (!options.CollectAllocatedSize)
        {
            return (LogicalSize, LogicalSize);
        }

        return (LogicalSize, IsWofCompressed
            ? FileSizeUtilities.GetAllocatedSize(fullPath, LogicalSize)
            : Math.Min(AllocatedSize, LogicalSize));
    }
}
