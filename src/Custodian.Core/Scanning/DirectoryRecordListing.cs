using System.Buffers;
using System.Collections;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Custodian.Core.Scanning;

/// <summary>
/// Lists one directory with <c>NtQueryDirectoryFile</c> and <c>FileFullDirectoryInformation</c>, the call
/// <see cref="System.IO.Enumeration.FileSystemEnumerable{TResult}"/> makes on Windows, with the same path
/// handling and the same exceptions. Names, attributes, lengths, times and order therefore come out as
/// they did, and each entry also carries its directory record's <c>AllocationSize</c>, which
/// <see cref="System.IO.Enumeration.FileSystemEntry"/> does not expose.
/// </summary>
internal sealed class DirectoryRecordListing : IEnumerable<ScanItem>, IEnumerator<ScanItem>
{
    // FILE_FULL_DIR_INFORMATION
    private const int LastWriteTimeOffset = 24;
    private const int EndOfFileOffset = 40;
    private const int AllocationSizeOffset = 48;
    private const int FileAttributesOffset = 56;
    private const int FileNameLengthOffset = 60;
    private const int FileNameOffset = 68;

    private const int FileFullDirectoryInformation = 2;
    private const uint StatusSuccess = 0;
    private const uint StatusNoMoreFiles = 0x80000006;

    // Returned for a volume root with no entries or a directory deleted while it is listed.
    private const uint StatusNoSuchFile = 0xC000000F;

    private const uint FileListDirectory = 0x0001;
    private const uint FileShareReadWriteDelete = 0x0001 | 0x0002 | 0x0004;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32;
    private const int ErrorFilenameExcedRange = 206;
    private const int ErrorOperationAborted = 995;
    private const int MaxShortPath = 260;

    // FileSystemEnumerable asks for 4 KB at a time. 64 KB returns a few hundred entries per call,
    // which also means fewer round trips on a network share.
    private const int BufferSize = 64 * 1024;

    private readonly string _path;
    private SafeFileHandle? _handle;
    private byte[]? _buffer;
    private int _nextEntry = -1;
    private bool _enumeratorTaken;
    private ScanItem _current;

    /// <summary>Opens the directory, throwing as <see cref="System.IO.Enumeration.FileSystemEnumerable{TResult}"/> would.</summary>
    public DirectoryRecordListing(string directoryPath)
    {
        _path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directoryPath));
        var handle = CreateFile(
            EnsureExtendedPrefixIfNeeded(_path),
            FileListDirectory,
            FileShareReadWriteDelete,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();

            // .NET reports a missing directory as DirectoryNotFoundException whichever error Windows gives.
            throw CreateException(error == ErrorFileNotFound ? ErrorPathNotFound : error, _path);
        }

        _handle = handle;
        _buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
    }

    public ScanItem Current => _current;

    object IEnumerator.Current => _current;

    public IEnumerator<ScanItem> GetEnumerator()
    {
        if (_enumeratorTaken)
        {
            return new DirectoryRecordListing(_path);
        }

        _enumeratorTaken = true;
        return this;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool MoveNext()
    {
        while (true)
        {
            if (_nextEntry < 0)
            {
                if (!ReadNextBatch())
                {
                    return false;
                }

                _nextEntry = 0;
            }

            var entry = _buffer.AsSpan(_nextEntry);
            var nextEntryOffset = MemoryMarshal.Read<uint>(entry);
            _nextEntry = nextEntryOffset == 0 ? -1 : _nextEntry + (int)nextEntryOffset;

            var attributes = (FileAttributes)MemoryMarshal.Read<uint>(entry[FileAttributesOffset..]);
            var nameLength = (int)MemoryMarshal.Read<uint>(entry[FileNameLengthOffset..]);
            var name = MemoryMarshal.Cast<byte, char>(entry.Slice(FileNameOffset, nameLength));
            if ((attributes & FileAttributes.Directory) != 0 && name is "." or "..")
            {
                continue;
            }

            _current = new ScanItem(
                name.ToString(),
                attributes,
                MemoryMarshal.Read<long>(entry[EndOfFileOffset..]),
                new DateTimeOffset(DateTime.FromFileTimeUtc(MemoryMarshal.Read<long>(entry[LastWriteTimeOffset..]))),
                MemoryMarshal.Read<long>(entry[AllocationSizeOffset..]));
            return true;
        }
    }

    public void Reset() => throw new NotSupportedException();

    public void Dispose() => Close();

    /// <summary>
    /// The exception .NET's file APIs throw for a Win32 error (<c>Win32Marshal.GetExceptionForWin32Error</c>),
    /// so a folder that cannot be listed is reported with the same reason as before.
    /// </summary>
    internal static Exception CreateException(int error, string path) => error switch
    {
        ErrorFileNotFound => new FileNotFoundException($"Could not find file '{path}'.", path),
        ErrorPathNotFound => new DirectoryNotFoundException($"Could not find a part of the path '{path}'."),
        ErrorAccessDenied => new UnauthorizedAccessException($"Access to the path '{path}' is denied."),
        ErrorFilenameExcedRange => new PathTooLongException($"The path '{path}' is too long, or a component of the specified path is too long."),
        ErrorSharingViolation => new IOException(
            $"The process cannot access the file '{path}' because it is being used by another process.",
            HResultFromWin32(error)),
        ErrorOperationAborted => new OperationCanceledException(),
        _ => new IOException($"{Marshal.GetPInvokeErrorMessage(error)} : '{path}'.", HResultFromWin32(error))
    };

    /// <summary>
    /// What .NET does to a path before it opens it: a path of <c>MAX_PATH</c> characters or more, or one
    /// ending in a dot or space, is opened in the <c>\\?\</c> form, which Windows takes as it is.
    /// </summary>
    internal static string EnsureExtendedPrefixIfNeeded(string path)
    {
        var needsPrefix = path.Length >= MaxShortPath || path.EndsWith('.') || path.EndsWith(' ');
        if (!needsPrefix ||
            !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            path.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            return path;
        }

        return path.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;
    }

    private static int HResultFromWin32(int error) => unchecked((int)0x80070000 | error);

    private bool ReadNextBatch()
    {
        if (_handle is null)
        {
            return false;
        }

        var status = (uint)NtQueryDirectoryFile(
            _handle,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            out _,
            _buffer!,
            (uint)_buffer!.Length,
            FileFullDirectoryInformation,
            returnSingleEntry: false,
            IntPtr.Zero,
            restartScan: false);

        switch (status)
        {
            case StatusSuccess:
                return true;
            case StatusNoMoreFiles:
            case StatusNoSuchFile:
                Close();
                return false;
            default:
                Close();
                throw CreateException((int)RtlNtStatusToDosError((int)status), _path);
        }
    }

    private void Close()
    {
        _handle?.Dispose();
        _handle = null;
        if (_buffer is not null)
        {
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtQueryDirectoryFile(
        SafeFileHandle fileHandle,
        IntPtr eventHandle,
        IntPtr apcRoutine,
        IntPtr apcContext,
        out IoStatusBlock ioStatusBlock,
        byte[] fileInformation,
        uint length,
        int fileInformationClass,
        [MarshalAs(UnmanagedType.U1)] bool returnSingleEntry,
        IntPtr fileName,
        [MarshalAs(UnmanagedType.U1)] bool restartScan);

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern uint RtlNtStatusToDosError(int status);
}
