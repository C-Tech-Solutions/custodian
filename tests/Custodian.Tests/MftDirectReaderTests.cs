using Custodian.Core.Scanning;

namespace Custodian.Tests;

public sealed class MftDirectReaderTests
{
    // 44 one-kilobyte records in 4 KB clusters: 11 clusters in three extents, later VCNs at lower LCNs.
    private static readonly (long Clusters, long Lcn)[] Layout = [(4, 40), (3, 20), (4, 5)];

    private const ulong StrifeReference = (1UL << 48) | 25;

    [Fact]
    public void ReadBuildsOneRecordPerFileFromAFragmentedMft()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.RetrievalPointers!.Reverse();

        var result = Read(volume, chunkBytes: 8192);
        var records = result.Records.ToDictionary(record => record.FileName);

        Assert.Equal(
            [".", "Users", "Strife", "big.bin", "small.txt", "first.txt", "cloud.bin", "Junction", "inside.txt", "split.bin", "partial.bin", "$UsnJrnl", "top.txt"],
            result.Records.Select(record => record.FileName));
        Assert.Empty(volume.MisalignedReads);

        Assert.Equal(SyntheticMft.RootReference, records["."].FileReferenceNumber);
        Assert.True(records["."].IsRootRecord);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), records["."].LastWriteTime);
        Assert.Equal(FileAttributes.ReadOnly | FileAttributes.Directory, records["Users"].FileAttributes);
        Assert.Equal(FileAttributes.Directory, records["Strife"].FileAttributes);
        Assert.Null(records["Strife"].Size);

        Assert.Equal(new NtfsRecordSize(5_000_000, 5_001_216), records["big.bin"].Size);
        Assert.Equal(StrifeReference, records["big.bin"].ParentFileReferenceNumber);
        Assert.Equal(new NtfsRecordSize(25, 25), records["small.txt"].Size);
        Assert.Equal(StrifeReference, records["first.txt"].ParentFileReferenceNumber);
        Assert.True(records["cloud.bin"].IsReparsePoint);
        Assert.True(records["Junction"].IsReparsePoint);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), records["top.txt"].LastWriteTime);
        Assert.Equal(SyntheticMft.RootReference, records["top.txt"].ParentFileReferenceNumber);

        // Name and data from extension record 32; the later data extent in record 42 does not replace the size.
        Assert.Equal((3UL << 48) | 33, records["split.bin"].FileReferenceNumber);
        Assert.Equal(StrifeReference, records["split.bin"].ParentFileReferenceNumber);
        Assert.Equal(new NtfsRecordSize(7_000_000, 7_000_064), records["split.bin"].Size);

        // The base record's name wins over the extension record's second name.
        Assert.Equal(StrifeReference, records["partial.bin"].ParentFileReferenceNumber);
        Assert.Equal(new NtfsRecordSize(1_234, 4_096), records["partial.bin"].Size);
    }

    [Fact]
    public void ReadCountsRecordsByKind()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);

        var statistics = Read(volume).Statistics;

        Assert.Equal("FSCTL_GET_RETRIEVAL_POINTERS", statistics.ExtentSource);
        Assert.Equal(3, statistics.ExtentCount);
        Assert.Equal(44, statistics.RecordSlots);
        Assert.Equal(44 * 1024, statistics.BytesRead);
        Assert.Equal(9, statistics.Files);
        Assert.Equal(4, statistics.Folders);
        Assert.Equal(4, statistics.ExtensionRecords);
        Assert.Equal(10, statistics.NotInUse);
        Assert.Equal(1, statistics.NotFileRecord);
        Assert.Equal(1, statistics.Torn);
        Assert.Equal(0, statistics.MalformedHeader);
        Assert.Equal(0, statistics.WrongRecordNumber);
        Assert.Equal(0, statistics.AttributesIncomplete);
        Assert.Equal(15, statistics.SystemRecordsLeftOut);
        Assert.Equal(44 * 1024 + 610, statistics.SystemBytesLeftOut);
        Assert.Equal(3, statistics.ExtensionsAttached);
        Assert.Equal(1, statistics.ExtensionsWithoutBase);
        Assert.Equal(0, statistics.ExtensionSequenceMismatch);
        Assert.Equal(1, statistics.NamesFromExtensions);
        Assert.Equal(2, statistics.DataFromExtensions);
        Assert.Equal(2, statistics.RecordsWithSeveralNames);
        Assert.Equal(2, statistics.SeveralNamesWithWin32Name);
        Assert.Equal(0, statistics.FirstNamePassedOver);
        Assert.Equal(0, statistics.RecordsWithoutName);
        Assert.Equal(0, statistics.FilesWithoutData);
        Assert.Contains(statistics.GetDiagnostics(), line => line.StartsWith("$MFT records: files 9; folders 4;", StringComparison.Ordinal));
        Assert.Contains(
            "$MFT names: files and folders with several names 2; of those, with a Win32 name 2; named by a later Win32 name instead of " +
            "the first name 0; with no Win32 name, named in attribute-list order 0, of those not the first name in record order 0; " +
            "attribute lists read from outside the $MFT 0 in 0.00 s; lists that could not be read or used, so record order was kept 0",
            statistics.GetDiagnostics());
    }

    [Fact]
    public void ReadPrefersAWin32NameFromAnExtensionRecordOverAPosixNameInTheBaseRecord()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        var usersReference = mft.Records[24].Reference;
        var partial = mft.Add(34).StandardInformation(FileAttributes.Archive)
            .AttributeList((NtfsFileRecordParser.AttributeTypeData, 35, 0))
            .FileName(StrifeReference, "partial.bin", nameSpace: 0);
        mft.Add(35).ExtensionOf(partial.Reference)
            .FileName(usersReference, "partial-link.bin", nameSpace: 1)
            .NonResidentData(1_234, 4_096, runs: MftRuns.Encode((1, 950)));
        mft.Add(28).StandardInformation(FileAttributes.Archive)
            .FileName(StrifeReference, "first.txt", nameSpace: 0)
            .FileName(usersReference, "second.txt", nameSpace: 0)
            .ResidentData(10);

        var result = Read(mft.CreateVolume(4096, Layout, 64));

        var renamed = result.Records.Single(record => record.FileName == "partial-link.bin");
        Assert.Equal(usersReference, renamed.ParentFileReferenceNumber);
        Assert.Equal(new NtfsRecordSize(1_234, 4_096), renamed.Size);
        Assert.DoesNotContain(result.Records, record => record.FileName == "partial.bin");
        Assert.Equal(StrifeReference, result.Records.Single(record => record.FileName == "first.txt").ParentFileReferenceNumber);

        Assert.Equal(2, result.Statistics.RecordsWithSeveralNames);
        Assert.Equal(1, result.Statistics.SeveralNamesWithWin32Name);
        Assert.Equal(1, result.Statistics.FirstNamePassedOver);
        Assert.Equal(2, result.Statistics.NamesFromExtensions);
    }

    [Fact]
    public void ReadNamesAFileWithoutAWin32NameByItsAttributeListOrder()
    {
        const uint standardInformation = NtfsFileRecordParser.AttributeTypeStandardInformation;
        const uint fileName = NtfsFileRecordParser.AttributeTypeFileName;
        const uint data = NtfsFileRecordParser.AttributeTypeData;
        var mft = SyntheticMft.CreateStandard(Layout);
        var usersReference = mft.Records[24].Reference;

        // No attribute list: the first name in the base record.
        mft.Add(28).StandardInformation(FileAttributes.Archive)
            .FileName(StrifeReference, "first.txt", nameSpace: 0)
            .FileName(usersReference, "second.txt", nameSpace: 0)
            .ResidentData(10);

        // A resident list in the reverse of the base record's order.
        mft.Add(16).StandardInformation(FileAttributes.Archive)
            .AttributeList((standardInformation, 16, 0, 0), (fileName, 16, 0, 8), (fileName, 16, 0, 10), (data, 16, 0, 11))
            .AttributeId(10).FileName(StrifeReference, "reversed-record-first.txt", nameSpace: 0)
            .AttributeId(8).FileName(usersReference, "reversed-list-first.txt", nameSpace: 0)
            .AttributeId(11).ResidentData(16);

        // Names only in extension records, the higher-numbered one listed first. Both names have instance 0.
        var spread = mft.Add(17).StandardInformation(FileAttributes.Archive)
            .AttributeList((standardInformation, 17, 0, 0), (fileName, 19, 0, 0), (fileName, 18, 0, 0), (data, 17, 0, 2))
            .ResidentData(17);
        mft.Add(18).ExtensionOf(spread.Reference).FileName(StrifeReference, "spread-record-first.txt", nameSpace: 0);
        mft.Add(19).ExtensionOf(spread.Reference).FileName(usersReference, "spread-list-first.txt", nameSpace: 0);

        // A Win32 name in an extension record, listed after a POSIX name in the base record, still wins.
        var win32 = mft.Add(20).StandardInformation(FileAttributes.Archive)
            .AttributeList((standardInformation, 20, 0, 0), (fileName, 20, 0, 2), (fileName, 21, 0, 0), (data, 20, 0, 3))
            .FileName(StrifeReference, "posix-listed-first.txt", nameSpace: 0)
            .ResidentData(20);
        mft.Add(21).ExtensionOf(win32.Reference).FileName(usersReference, "win32-listed-second.txt", nameSpace: 1);

        // The list's first $FILE_NAME entry is a DOS alias, which is never the name.
        mft.Add(22).StandardInformation(FileAttributes.Archive)
            .AttributeList((standardInformation, 22, 0, 0), (fileName, 22, 0, 2), (fileName, 22, 0, 4), (fileName, 22, 0, 3))
            .FileName(StrifeReference, "DOSALI~1.TXT", nameSpace: 2)
            .FileName(StrifeReference, "dos-record-first.txt", nameSpace: 0)
            .FileName(usersReference, "dos-list-first.txt", nameSpace: 0)
            .ResidentData(22);

        // A list stored outside the record, in cluster 50, in the reverse of the record's order.
        mft.Add(23).StandardInformation(FileAttributes.Archive)
            .NonResidentAttributeList(4 * 0x20, MftRuns.Encode((1, 50)))
            .FileName(StrifeReference, "volume-record-first.txt", nameSpace: 0)
            .FileName(usersReference, "volume-list-first.txt", nameSpace: 0)
            .ResidentData(23);
        var volume = mft.CreateVolume(4096, Layout, 64);
        MftRecordBuilder.EncodeAttributeList((standardInformation, 23, 0, 0), (fileName, 23, 0, 3), (fileName, 23, 0, 2), (data, 23, 0, 4))
            .CopyTo(volume.Image, 50 * 4096);

        var result = Read(volume);

        var parents = result.Records.ToDictionary(record => record.FileName, record => record.ParentFileReferenceNumber);
        Assert.Equal(StrifeReference, parents["first.txt"]);
        Assert.Equal(usersReference, parents["reversed-list-first.txt"]);
        Assert.Equal(usersReference, parents["spread-list-first.txt"]);
        Assert.Equal(usersReference, parents["win32-listed-second.txt"]);
        Assert.Equal(usersReference, parents["dos-list-first.txt"]);
        Assert.Equal(usersReference, parents["volume-list-first.txt"]);
        Assert.DoesNotContain(
            result.Records,
            record => record.FileName is "second.txt" or "reversed-record-first.txt" or "spread-record-first.txt" or
                "posix-listed-first.txt" or "DOSALI~1.TXT" or "dos-record-first.txt" or "volume-record-first.txt");
        Assert.Equal(new NtfsRecordSize(17, 17), result.Records.Single(record => record.FileName == "spread-list-first.txt").Size);
        Assert.Empty(volume.MisalignedReads);

        var statistics = result.Statistics;
        Assert.Equal(7, statistics.RecordsWithSeveralNames);
        Assert.Equal(2, statistics.SeveralNamesWithWin32Name);
        Assert.Equal(1, statistics.FirstNamePassedOver);
        Assert.Equal(4, statistics.NamesFromAttributeList);
        Assert.Equal(4, statistics.AttributeListChangedName);
        Assert.Equal(1, statistics.AttributeListsReadFromVolume);
        Assert.Equal(0, statistics.AttributeListsNotUsed);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(50)]
    public void ReadKeepsRecordOrderWhenAnAttributeListOutsideTheMftCannotBeRead(long lcn)
    {
        // Cluster 100 is past the end of the 64-cluster volume. Cluster 50 is read but holds zeros, which are not a list.
        var mft = SyntheticMft.CreateStandard(Layout);
        var usersReference = mft.Records[24].Reference;
        mft.Add(23).StandardInformation(FileAttributes.Archive)
            .NonResidentAttributeList(4 * 0x20, MftRuns.Encode((1, lcn)))
            .FileName(StrifeReference, "volume-record-first.txt", nameSpace: 0)
            .FileName(usersReference, "volume-list-first.txt", nameSpace: 0)
            .ResidentData(23);

        var result = Read(mft.CreateVolume(4096, Layout, 64));

        Assert.Equal(StrifeReference, result.Records.Single(record => record.FileName == "volume-record-first.txt").ParentFileReferenceNumber);
        Assert.Equal(0, result.Statistics.NamesFromAttributeList);
        Assert.Equal(1, result.Statistics.AttributeListsReadFromVolume);
        Assert.Equal(1, result.Statistics.AttributeListsNotUsed);
        Assert.Contains(
            result.Statistics.GetDiagnostics(),
            line => line.EndsWith("lists that could not be read or used, so record order was kept 1", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadDropsAttributeFlagsTheEnumerationDoesNotReport()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(27)
            .StandardInformation(FileAttributes.Archive | (FileAttributes)0x00040000 | (FileAttributes)0x10000000)
            .FileName(StrifeReference, "small.txt", nameSpace: 3)
            .ResidentData(25);
        mft.Add(31).StandardInformation((FileAttributes)0x00040000).FileName(mft.Records[30].Reference, "inside.txt").ResidentData(5);

        var records = Read(mft.CreateVolume(4096, Layout, 64)).Records.ToDictionary(record => record.FileName);

        Assert.Equal(FileAttributes.Archive, records["small.txt"].FileAttributes);
        Assert.Equal(FileAttributes.Normal, records["inside.txt"].FileAttributes);
    }

    [Fact]
    public void ReadJoinsRecordsThatCrossClusterExtentAndChunkBoundaries()
    {
        // 512-byte clusters: 1 KB records cross every odd extent boundary, and 1.5 KB chunks split records.
        (long Clusters, long Lcn)[] layout = [(7, 300), (30, 100), (51, 200)];
        var volume = SyntheticMft.CreateStandard(layout).CreateVolume(512, layout, 400);

        var result = Read(volume, chunkBytes: 1536);

        Assert.Equal(13, result.Records.Count);
        Assert.Equal(9, result.Statistics.Files);
        Assert.Equal(1, result.Statistics.Torn);
        Assert.Equal(1, result.Statistics.NotFileRecord);
        Assert.Equal(new NtfsRecordSize(7_000_000, 7_000_064), result.Records.Single(record => record.FileName == "split.bin").Size);
        Assert.Empty(volume.MisalignedReads);
    }

    [Fact]
    public void ReadTakesExtentsFromRecordZeroWhenRetrievalPointersFail()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.RetrievalPointers = null;
        volume.RetrievalFailure = @"opening C:\$MFT failed with Win32 error 5";

        var result = Read(volume);

        Assert.Equal(13, result.Records.Count);
        Assert.Equal(3, result.Statistics.ExtentCount);
        Assert.Contains("$MFT record 0", result.Statistics.ExtentSource);
        Assert.Contains("Win32 error 5", result.Statistics.ExtentSource);
    }

    [Fact]
    public void ReadFollowsRecordZeroAttributeListToItsExtensionRecord()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(0)
            .StandardInformation(FileAttributes.Hidden | FileAttributes.System)
            .AttributeList(
                (NtfsFileRecordParser.AttributeTypeStandardInformation, 0, 0),
                (NtfsFileRecordParser.AttributeTypeFileName, 0, 0),
                (NtfsFileRecordParser.AttributeTypeData, 0, 0),
                (NtfsFileRecordParser.AttributeTypeData, 16, 4))
            .FileName(SyntheticMft.RootReference, "$MFT")
            .NonResidentData(44 * 1024, 44 * 1024, runs: MftRuns.Encode((4, 40)));
        mft.Add(16).ExtensionOf(1UL << 48)
            .NonResidentData(44 * 1024, 44 * 1024, lowestVcn: 4, runs: MftRuns.Encode((3, 20), (4, 5)));
        var volume = mft.CreateVolume(4096, Layout, 64);
        volume.RetrievalPointers = [];

        var result = Read(volume);

        Assert.Equal(13, result.Records.Count);
        Assert.Equal(3, result.Statistics.ExtentCount);
        Assert.Equal(5, result.Statistics.ExtensionRecords);
    }

    [Fact]
    public void ReadRejectsExtentsThatDoNotStartAtTheMftRecord()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(0).StandardInformation(FileAttributes.System).FileName(SyntheticMft.RootReference, "$Bogus");
        var volume = mft.CreateVolume(4096, Layout, 64);

        var error = Assert.Throws<MftDirectReadException>(() => Read(volume));

        Assert.Contains("not the $MFT's own record", error.Message);
        Assert.Equal(4 * 4096, error.Statistics!.BytesRead);
    }

    [Fact]
    public void ReadRejectsAnMftWithFarTooFewFileRecords()
    {
        var mft = new SyntheticMft(44);
        mft.Add(0).StandardInformation(FileAttributes.System).FileName(SyntheticMft.RootReference, "$MFT");
        mft.Add(5).Sequence(5).Directory().StandardInformation(FileAttributes.System).FileName(SyntheticMft.RootReference, ".");
        var volume = mft.CreateVolume(4096, Layout, 64);

        var error = Assert.Throws<MftDirectReadException>(() => Read(volume));

        Assert.Contains("42 of 44 record slots", error.Message);
        Assert.Equal(42, error.Statistics!.NotFileRecord);
    }

    [Fact]
    public void ReadRejectsImplausibleVolumeData()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.VolumeData = volume.VolumeData with { BytesPerFileRecord = 1000 };

        var error = Assert.Throws<MftDirectReadException>(() => Read(volume));

        Assert.Contains($"implausible: {1000:n0} bytes per file record", error.Message);
        Assert.Equal(0, volume.ReadCalls);
    }

    [Fact]
    public void ReadRejectsShortReads()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.ShortRead = 512;

        var error = Assert.Throws<MftDirectReadException>(() => Read(volume));

        Assert.Contains("returned 512", error.Message);
    }

    [Fact]
    public void ReadWrapsDeviceErrorsWithTheCountsSoFar()
    {
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.ReadFailure = new IOException("device gone");

        var error = Assert.Throws<MftDirectReadException>(() => Read(volume));

        Assert.Equal("device gone", error.Message);
        Assert.IsType<IOException>(error.InnerException);
        Assert.Equal(1024, error.Statistics!.Geometry!.BytesPerFileRecord);
    }

    [Fact]
    public void ReadStopsBetweenChunksWhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var volume = SyntheticMft.CreateStandard(Layout).CreateVolume(4096, Layout, 64);
        volume.OnRead = cancellation.Cancel;

        Assert.Throws<OperationCanceledException>(() =>
            MftDirectReader.Read(volume, new ProgressThrottle(null), cancellation.Token, chunkBytes: 4096));
        Assert.Equal(1, volume.ReadCalls);
    }

    [Fact]
    public void ReadStopsBeforeAnAttributeListOutsideTheMftWhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(23).StandardInformation(FileAttributes.Archive)
            .NonResidentAttributeList(4 * 0x20, MftRuns.Encode((1, 50)))
            .FileName(StrifeReference, "volume-record-first.txt", nameSpace: 0)
            .FileName(mft.Records[24].Reference, "volume-list-first.txt", nameSpace: 0)
            .ResidentData(23);
        var volume = mft.CreateVolume(4096, Layout, 64);

        // One read per extent covers the $MFT; cancel during the last one, after the pass's final check.
        volume.OnRead = () =>
        {
            if (volume.ReadCalls == Layout.Length)
            {
                cancellation.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => MftDirectReader.Read(volume, new ProgressThrottle(null), cancellation.Token));
        Assert.Equal(Layout.Length, volume.ReadCalls);
    }

    [Fact]
    public void ReadSkipsRecordsStoredInTheWrongSlot()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Records[27].StoredNumber(99);
        var volume = mft.CreateVolume(4096, Layout, 64);

        var result = Read(volume);

        Assert.Equal(1, result.Statistics.WrongRecordNumber);
        Assert.DoesNotContain(result.Records, record => record.FileName == "small.txt");
    }

    [Fact]
    public void ReadRejectsAnExtentMapThatPutsSeveralRecordsInTheWrongSlot()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        foreach (var segment in new[] { 24, 25, 26, 27 })
        {
            mft.Records[segment].StoredNumber((uint)segment + 100);
        }

        var error = Assert.Throws<MftDirectReadException>(() => Read(mft.CreateVolume(4096, Layout, 64)));

        Assert.Contains("records sat in the wrong slot", error.Message);
        Assert.Equal(4, error.Statistics!.WrongRecordNumber);
    }

    [Fact]
    public void ReadIgnoresExtensionRecordsFromAnEarlierUseOfTheBaseRecord()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(35).ExtensionOf((7UL << 48) | 34)
            .NonResidentData(99_999, 102_400, runs: MftRuns.Encode((25, 950)));
        var volume = mft.CreateVolume(4096, Layout, 64);

        var result = Read(volume);

        Assert.Equal(1, result.Statistics.ExtensionSequenceMismatch);
        Assert.Equal(1, result.Statistics.FilesWithoutData);
        Assert.Null(result.Records.Single(record => record.FileName == "partial.bin").Size);
    }

    /// <summary>
    /// NTFS can keep a WOF file's <c>$REPARSE_POINT</c> and its unnamed <c>$DATA</c> in different records of the file.
    /// The size is marked WOF-compressed either way, so the scan probes it instead of showing the empty stream.
    /// </summary>
    [Fact]
    public void ReadMarksAWofFileWhoseReparsePointAndDataAreInDifferentRecords()
    {
        const uint wof = 0x80000017;
        const uint symbolicLink = 0xA000000C;
        const uint data = NtfsFileRecordParser.AttributeTypeData;
        const uint reparsePoint = NtfsFileRecordParser.AttributeTypeReparsePoint;
        const FileAttributes attributes = FileAttributes.Archive | FileAttributes.SparseFile | FileAttributes.ReparsePoint;
        var mft = SyntheticMft.CreateStandard(Layout);

        var dataInBase = mft.Add(16).StandardInformation(attributes).AttributeList((reparsePoint, 17, 0))
            .FileName(StrifeReference, "data-in-base.exe").NonResidentData(1_048_576, 1_048_576, onDiskSize: 0);
        mft.Add(17).ExtensionOf(dataInBase.Reference).ReparsePoint(wof);

        var reparseInBase = mft.Add(18).StandardInformation(attributes).AttributeList((data, 19, 0))
            .FileName(StrifeReference, "reparse-in-base.exe").ReparsePoint(wof);
        mft.Add(19).ExtensionOf(reparseInBase.Reference).NonResidentData(2_097_152, 2_097_152, onDiskSize: 0);

        mft.Add(20).StandardInformation(attributes)
            .FileName(StrifeReference, "one-record.exe").NonResidentData(4_096, 4_096, onDiskSize: 0).ReparsePoint(wof);

        var link = mft.Add(21).StandardInformation(attributes).AttributeList((reparsePoint, 22, 0))
            .FileName(StrifeReference, "link.bin").NonResidentData(8_192, 8_192, onDiskSize: 0);
        mft.Add(22).ExtensionOf(link.Reference).ReparsePoint(symbolicLink);

        // An extension record left from an earlier file in the same slot does not mark the size.
        mft.Add(23).Sequence(2).StandardInformation(attributes).AttributeList((reparsePoint, 43, 0))
            .FileName(StrifeReference, "reused-slot.exe").NonResidentData(16_384, 16_384, onDiskSize: 0);
        mft.Add(43).ExtensionOf((1UL << 48) | 23).ReparsePoint(wof);

        var result = Read(mft.CreateVolume(4096, Layout, 64));
        var records = result.Records.ToDictionary(record => record.FileName);

        Assert.Equal(new NtfsRecordSize(1_048_576, 0, IsWofCompressed: true), records["data-in-base.exe"].Size);
        Assert.Equal(new NtfsRecordSize(2_097_152, 0, IsWofCompressed: true), records["reparse-in-base.exe"].Size);
        Assert.Equal(new NtfsRecordSize(4_096, 0, IsWofCompressed: true), records["one-record.exe"].Size);
        Assert.Equal(new NtfsRecordSize(8_192, 0), records["link.bin"].Size);
        Assert.Equal(new NtfsRecordSize(16_384, 0), records["reused-slot.exe"].Size);
        Assert.Equal(1, result.Statistics.ExtensionSequenceMismatch);
    }

    [Fact]
    public void ReadCountsInUseRecordsWithoutAName()
    {
        var mft = SyntheticMft.CreateStandard(Layout);
        mft.Add(43).StandardInformation(FileAttributes.Archive).ResidentData(5);
        var volume = mft.CreateVolume(4096, Layout, 64);

        var result = Read(volume);

        Assert.Equal(1, result.Statistics.RecordsWithoutName);
        Assert.Equal(13, result.Records.Count);
    }

    private static MftDirectReadResult Read(FakeNtfsVolume volume, int chunkBytes = MftDirectReader.DefaultChunkBytes)
    {
        return MftDirectReader.Read(volume, new ProgressThrottle(null), CancellationToken.None, chunkBytes);
    }
}
