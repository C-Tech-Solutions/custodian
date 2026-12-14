using Custodian.Cli;
using Custodian.Core.Formatting;
using Custodian.Core.Model;
using Custodian.Core.Storage;

namespace Custodian.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "custodian-cli-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _data;
    private readonly string _scanFile;

    public CliTests()
    {
        _data = Path.Combine(_root, "data");
        _scanFile = Path.Combine(_root, "data.custodian-scan");
        Directory.CreateDirectory(Path.Combine(_data, "sub"));
        File.WriteAllBytes(Path.Combine(_data, "a.bin"), new byte[1_234]);
        File.WriteAllBytes(Path.Combine(_data, "sub", "b.txt"), new byte[766]);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("--alocated", "Unknown option for scan: --alocated. Did you mean --allocated?")]
    [InlineData("--OUTT", "Unknown option for scan: --OUTT. Did you mean --out?")]
    [InlineData("--thread=4", "Unknown option for scan: --thread. Did you mean --threads?")]
    [InlineData("-silent", "Unknown option for scan: -silent. Did you mean --silent?")]
    [InlineData("-x=1", "Unknown option for scan: -x.")]
    [InlineData("--format", "Unknown option for scan: --format.")]
    [InlineData("--silent=yes", "--silent doesn't take a value.")]
    [InlineData("extra", "Unexpected argument: extra. Put a path that contains spaces in quotes.")]
    public async Task ScanRejectsUnknownOptions(string option, string message)
    {
        var run = await RunAsync("scan", _data, "--silent", option, "--out", _scanFile);

        AssertUsageError(run, message);
        Assert.False(File.Exists(_scanFile));
    }

    [Theory]
    [InlineData("--formt", "Unknown option for export: --formt. Did you mean --format?")]
    [InlineData("--mode", "Unknown option for export: --mode.")]
    [InlineData("--silent", "Unknown option for export: --silent.")]
    public async Task ExportRejectsUnknownOptions(string option, string message)
    {
        await SaveScanAsync();
        var csv = Path.Combine(_root, "data.csv");

        var run = await RunAsync("export", _scanFile, option, "--out", csv);

        AssertUsageError(run, message);
        Assert.False(File.Exists(csv));
    }

    [Theory]
    [InlineData("--out", "--out needs a value: --out <file>")]
    [InlineData("--export", "--export needs a value: --export <file>")]
    [InlineData("--mode", "--mode needs a value: --mode <auto|recursive|mft>")]
    [InlineData("--threads", "--threads needs a value: --threads <n>")]
    [InlineData("--mft-read", "--mft-read needs a value: --mft-read <direct|enum>")]
    public async Task ScanRejectsAnOptionWithoutItsValue(string option, string message)
    {
        // At the end, and followed by another option.
        AssertUsageError(await RunAsync("scan", _data, "--silent", option), message);
        AssertUsageError(await RunAsync("scan", _data, option, "--silent"), message);
    }

    [Theory]
    [InlineData("--out", "--out needs a value: --out <file>")]
    [InlineData("--format", "--format needs a value: --format <csv|json>")]
    public async Task ExportRejectsAnOptionWithoutItsValue(string option, string message)
    {
        await SaveScanAsync();

        AssertUsageError(await RunAsync("export", _scanFile, option), message);
        AssertUsageError(await RunAsync("export", _scanFile, option, "--out", Path.Combine(_root, "x.csv")), message);
    }

    [Theory]
    [InlineData("-silent", "Unknown option for scan: -silent. Did you mean --silent?")]
    [InlineData("-z", "Unknown option for scan: -z.")]
    [InlineData("-", "Unknown option for scan: -.")]
    public async Task ADashArgumentIsAnOptionEvenBeforeThePath(string option, string message)
    {
        // Before, the first argument was the path whatever it was, so "-silent" was scanned as a folder.
        AssertUsageError(await RunAsync("scan", option, _data), message);
        AssertUsageError(await RunAsync("scan", option), message);
        AssertUsageError(await RunAsync("export", option, _scanFile, "--out", "x.csv"), message.Replace("scan:", "export:", StringComparison.Ordinal).Replace(" Did you mean --silent?", "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("--out=")]
    [InlineData("--out", "")]
    [InlineData("--out", "  ")]
    public async Task AnEmptyValueIsAMissingValue(params string[] option)
    {
        AssertUsageError(await RunAsync(["scan", _data, "--silent", .. option]), "--out needs a value: --out <file>");
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("--threads=0", "--threads must be a whole number from 1 to 64: 0")]
    [InlineData("--threads=65", "--threads must be a whole number from 1 to 64: 65")]
    [InlineData("--threads=two", "--threads must be a whole number from 1 to 64: two")]
    [InlineData("--threads=-1", "--threads must be a whole number from 1 to 64: -1")]
    [InlineData("--mode=fast", "Unsupported scan mode: fast")]
    [InlineData("--mft-read=raw", "Unsupported MFT read: raw")]
    public async Task ScanRejectsAValueItDoesNotAcceptBeforeScanning(string option, string message)
    {
        // A path that doesn't exist would fail the scan with exit code 1, so 2 shows nothing was scanned.
        var missing = Path.Combine(_root, "missing");

        AssertUsageError(await RunAsync("scan", missing, option, "--out", _scanFile), message);
        Assert.False(File.Exists(_scanFile));
    }

    [Fact]
    public async Task ExportRejectsAFormatItDoesNotKnowBeforeLoading()
    {
        // The scan file doesn't exist, so loading it first would fail with exit code 1.
        var run = await RunAsync("export", Path.Combine(_root, "missing.custodian-scan"), "--format", "xml", "--out", Path.Combine(_root, "x.xml"));

        AssertUsageError(run, "Unsupported export format: xml. Use csv or json.");
    }

    [Fact]
    public async Task FailuresExitWithOne()
    {
        var missing = Path.Combine(_root, "missing");
        var scan = await RunAsync("scan", missing, "--silent");
        Assert.Equal(1, scan.ExitCode);
        Assert.Equal("", scan.Output);
        Assert.Contains("missing", scan.Error);

        var export = await RunAsync("export", Path.Combine(_root, "missing.custodian-scan"), "--format=JSON", "--out", Path.Combine(_root, "x.json"));
        Assert.Equal(1, export.ExitCode);
        Assert.Equal("", export.Output);
        Assert.NotEqual("", export.Error);
    }

    [Fact]
    public async Task UnknownCommandsSuggestTheClosestOne()
    {
        AssertUsageError(await RunAsync("sacn", _data), "Unknown command: sacn. Did you mean scan?");
        AssertUsageError(await RunAsync("--verison"), "Unknown command: --verison. Did you mean --version?");
        AssertUsageError(await RunAsync("copy", _data), "Unknown command: copy.");
    }

    [Fact]
    public async Task CommandsStillNeedTheirPositionalArgument()
    {
        AssertUsageError(await RunAsync("scan", "--silent"), "scan requires a path.");
        AssertUsageError(await RunAsync("export", "--format", "csv", "--out", "x.csv"), "export requires a .custodian-scan file.");
        AssertUsageError(await RunAsync("export", "data.custodian-scan", "--format", "csv"), "export requires --out <file>.");
    }

    [Fact]
    public void OptionsParseTheSameWithASpaceOrAnEqualsSign()
    {
        var expected = new ScanOptions(_data, ScanMode.Mft, CollectAllocatedSize: true, MaxDegreeOfParallelism: 3, UseDirectMftRead: false);

        Assert.Equal(expected, ParseScanOptions(_data, "--mode", "mft", "--threads", "3", "--mft-read", "enum", "--allocated"));
        Assert.Equal(expected, ParseScanOptions(_data, "--mode=mft", "--threads=3", "--mft-read=enum", "--allocated"));
        Assert.Equal(expected, ParseScanOptions(_data, "--MODE", "MFT", "--Threads=3", "--mft-read", "ENUM", "--ALLOCATED"));
        Assert.Equal(new ScanOptions(_data), ParseScanOptions(_data));

        var parsed = CliArguments.Parse(CliApp.Scan, [_data, "--out=C:\\scans\\a=b.custodian-scan", "--export", "-x.csv"]);
        Assert.Null(parsed.Error);
        Assert.Equal("C:\\scans\\a=b.custodian-scan", parsed.GetValue("--out"));
        Assert.Equal("-x.csv", parsed.GetValue("--export"));
        Assert.Equal("--silent", CliArguments.Parse(CliApp.Scan, [_data, "--out=--silent"]).GetValue("--out"));
    }

    [Fact]
    public void OptionsGivenTwiceKeepTheFirstValueAsBefore()
    {
        Assert.Equal(ScanMode.Recursive, ParseScanOptions(_data, "--mode", "recursive", "--mode=mft").Mode);
    }

    [Fact]
    public void ValuesAreCheckedAsBefore()
    {
        var error = Assert.Throws<ArgumentException>(() => ParseScanOptions(_data, "--threads", "0"));
        Assert.Equal("--threads must be a whole number from 1 to 64: 0", error.Message);
        Assert.Equal("Unsupported scan mode: fast", Assert.Throws<ArgumentException>(() => ParseScanOptions(_data, "--mode=fast")).Message);
    }

    [Fact]
    public async Task ValidCommandLinesRunAsBefore()
    {
        var silent = await RunAsync("scan", _data, "--silent");
        Assert.Equal((0, "2000" + Environment.NewLine, ""), (silent.ExitCode, silent.Output, silent.Error));

        var saved = await RunAsync("scan", _data, "--SILENT", "--mode=recursive", "--threads=2", "--allocated", $"--out={_scanFile}");
        Assert.Equal((0, "", ""), (saved.ExitCode, saved.Output, saved.Error));
        Assert.True(File.Exists(_scanFile));

        var json = Path.Combine(_root, "data.json");
        var exported = await RunAsync("export", _scanFile, "--format=json", "--out", json);
        Assert.Equal((0, $"Exported {json}{Environment.NewLine}", ""), (exported.ExitCode, exported.Output, exported.Error));
        Assert.True(File.Exists(json));

        var csv = Path.Combine(_root, "data.csv");
        var exportedCsv = await RunAsync("export", _scanFile, "--out", csv);
        Assert.Equal(0, exportedCsv.ExitCode);
        Assert.True(File.Exists(csv));

        var summary = await RunAsync("scan", _data, "--mode", "recursive");
        Assert.Equal(0, summary.ExitCode);
        Assert.Contains($"Root:       {_data}", summary.Output);
        Assert.Contains("Contents:   2 files, 1 folders", summary.Output);
    }

    [Fact]
    public async Task AllocatedReachesTheScanAndTheSavedFile()
    {
        // 16 MB sparse with 64 KB written.
        var created = AllocatedSizeTests.TryCreateFile(Path.Combine(_data, "sparse.bin"), AllocatedSizeTests.FsctlSetSparse, stream =>
        {
            stream.SetLength(16 << 20);
            stream.Position = 8 << 20;
            stream.Write(Enumerable.Repeat((byte)1, 65_536).ToArray());
        });
        if (!created)
        {
            return;
        }

        const long logical = 2_000 + (16 << 20);
        var without = await RunAsync("scan", _data, "--mode", "recursive", "--out", _scanFile, "--silent");
        Assert.Equal((0, "", ""), (without.ExitCode, without.Output, without.Error));
        var plain = await new ScanStore().LoadAsync(_scanFile);
        Assert.Equal((logical, logical), (plain.Root.LogicalSizeBytes, plain.Root.AllocatedSizeBytes));

        foreach (var allocated in new[] { "--allocated", "--ALLOCATED" })
        {
            var with = await RunAsync("scan", _data, "--mode", "recursive", allocated, "--out", _scanFile, "--silent");
            Assert.Equal((0, "", ""), (with.ExitCode, with.Output, with.Error));
            var loaded = await new ScanStore().LoadAsync(_scanFile);

            // Plain files report their length, as GetCompressedFileSizeW does; the sparse file the 64 KB it uses.
            Assert.Equal((logical, 2_000L + 65_536), (loaded.Root.LogicalSizeBytes, loaded.Root.AllocatedSizeBytes));
        }

        var summary = await RunAsync("scan", _data, "--mode=recursive", "--allocated");
        Assert.Equal(0, summary.ExitCode);
        Assert.Contains($"Size:       {SizeFormatter.Format(logical)} logical, {SizeFormatter.Format(2_000 + 65_536)} allocated", summary.Output);
    }

    [Theory]
    [InlineData]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    [InlineData("HELP")]
    [InlineData("scan", "--help")]
    [InlineData("scan", "C:\\Data", "--bogus", "-h")]
    [InlineData("scan", "--threads", "0", "--help")]
    [InlineData("scan", "C:\\Data", "--out", "-h")]
    [InlineData("scan", "C:\\Data", "--out", "-H")]
    [InlineData("export", "--help")]
    [InlineData("export", "x.custodian-scan", "--format", "xml", "-H")]
    public async Task HelpWorks(params string[] args)
    {
        var run = await RunAsync(args);

        Assert.Equal(0, run.ExitCode);
        Assert.StartsWith("Custodian CLI", run.Output);
        Assert.Contains("Usage:", run.Output);
        Assert.Equal("", run.Error);
    }

    [Theory]
    [InlineData("--version")]
    [InlineData("--VERSION")]
    [InlineData("scan", "--version")]
    [InlineData("export", "x.custodian-scan", "--version")]
    public async Task VersionWorks(params string[] args)
    {
        var run = await RunAsync(args);

        Assert.Equal(0, run.ExitCode);
        Assert.Matches(@"^Custodian CLI \d+\.\d+\.\d+[^\s+]*\r?\n$", run.Output);
        Assert.Equal("", run.Error);
    }

    private static void AssertUsageError(CliRun run, string message)
    {
        Assert.Equal(2, run.ExitCode);
        Assert.Equal(message + Environment.NewLine, run.Error);
        Assert.Contains("Usage:", run.Output);
    }

    private static ScanOptions ParseScanOptions(params string[] args)
    {
        var parsed = CliArguments.Parse(CliApp.Scan, args);
        Assert.Null(parsed.Error);
        return CliApp.CreateScanOptions(parsed);
    }

    private async Task SaveScanAsync()
    {
        var run = await RunAsync("scan", _data, "--silent", "--out", _scanFile);
        Assert.Equal(0, run.ExitCode);
    }

    private static async Task<CliRun> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = await CliApp.RunAsync(args, TextWriter.Synchronized(output), TextWriter.Synchronized(error));
        return new CliRun(exitCode, output.ToString(), error.ToString());
    }

    private sealed record CliRun(int ExitCode, string Output, string Error);
}
