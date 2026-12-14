using System.Runtime.InteropServices;

namespace Custodian.Core.Scanning;

internal static class FileSizeUtilities
{
    public static long GetAllocatedSize(string path, long fallbackLength)
    {
        var low = GetCompressedFileSize(ToProbePath(path), out var high);
        if (low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0)
        {
            return fallbackLength;
        }

        return ((long)high << 32) + low;
    }

    /// <summary>
    /// A plain Win32 path drops a trailing dot or space from each name and stops at MAX_PATH, so such
    /// paths are probed in the <c>\\?\</c> form, as their folders are listed.
    /// </summary>
    internal static string ToProbePath(string path)
        => DirectoryRecordListing.EnsureExtendedPrefixIfNeeded(RecursiveScanFileSystem.ToListingPath(path));

    [DllImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetCompressedFileSize(string fileName, out uint fileSizeHigh);
}
