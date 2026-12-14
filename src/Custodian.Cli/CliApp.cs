using System.Reflection;
using Custodian.Core.Export;
using Custodian.Core.Formatting;
using Custodian.Core.Model;
using Custodian.Core.Scanning;
using Custodian.Core.Storage;

namespace Custodian.Cli;

/// <summary>
/// The <c>custodian</c> command line. Exit codes: 0 done, 1 failed, 2 usage error. Usage errors, including a
/// value an option doesn't accept, are found before any scanning or loading starts.
/// </summary>
internal static class CliApp
{
    internal static readonly CliCommand Scan = new("scan",
    [
        new("--out", "file"),
        new("--export", "file"),
        new("--silent"),
        new("--allocated"),
        new("--mode", "auto|recursive|mft"),
        new("--threads", "n"),
        new("--mft-read", "direct|enum"),
    ]);

    internal static readonly CliCommand Export = new("export",
    [
        new("--format", "csv|json"),
        new("--out", "file"),
    ]);

    private static readonly string[] TopLevelNames = ["scan", "export", "help", "--help", "--version"];

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || CliArguments.IsHelp(args[0]) || string.Equals(args[0], "help", StringComparison.OrdinalIgnoreCase))
        {
            PrintHelp(output);
            return 0;
        }

        if (CliArguments.IsVersion(args[0]))
        {
            PrintVersion(output);
            return 0;
        }

        var command = new[] { Scan, Export }.FirstOrDefault(c => string.Equals(c.Name, args[0], StringComparison.OrdinalIgnoreCase));
        if (command is null)
        {
            return UsageError(output, error, $"Unknown command: {args[0]}.{CliArguments.Suggest(args[0], TopLevelNames)}");
        }

        var parsed = CliArguments.Parse(command, args[1..]);
        if (parsed.HelpRequested)
        {
            PrintHelp(output);
            return 0;
        }

        if (parsed.VersionRequested)
        {
            PrintVersion(output);
            return 0;
        }

        if (parsed.Error is not null)
        {
            return UsageError(output, error, parsed.Error);
        }

        try
        {
            return command == Scan
                ? await ScanAsync(parsed, output, error)
                : await ExportAsync(parsed, output, error);
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("Scan cancelled.");
            return 130;
        }
        catch (Exception ex)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>The scan the arguments ask for. Throws <see cref="ArgumentException"/> for a value it doesn't accept.</summary>
    internal static ScanOptions CreateScanOptions(CliArguments parsed)
        => new(
            parsed.Positional!,
            ParseMode(parsed.GetValue("--mode")),
            CollectAllocatedSize: parsed.HasFlag("--allocated"),
            MaxDegreeOfParallelism: ParseThreads(parsed.GetValue("--threads")),
            UseDirectMftRead: ParseMftRead(parsed.GetValue("--mft-read")));

    private static async Task<int> ScanAsync(CliArguments parsed, TextWriter output, TextWriter error)
    {
        if (parsed.Positional is null)
        {
            return UsageError(output, error, "scan requires a path.");
        }

        ScanOptions options;
        try
        {
            options = CreateScanOptions(parsed);
        }
        catch (ArgumentException ex)
        {
            return UsageError(output, error, ex.Message);
        }

        var outPath = parsed.GetValue("--out");
        var exportPath = parsed.GetValue("--export");
        var silent = parsed.HasFlag("--silent");
        var scanner = new DiskScanner();
        var progress = silent
            ? null
            : new Progress<ScanProgress>(p =>
            {
                output.Write($"\r{p.Message}: {p.FilesSeen:n0} files, {SizeFormatter.Format(p.BytesSeen)}       ");
            });

        var result = await scanner.ScanAsync(options, progress);
        if (!silent)
        {
            output.WriteLine();
            PrintSummary(output, result);
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            await new ScanStore().SaveAsync(result, outPath);
            if (!silent)
            {
                output.WriteLine($"Saved {outPath}");
            }
        }

        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            await ExportByExtensionAsync(result, exportPath);
            if (!silent)
            {
                output.WriteLine($"Exported {exportPath}");
            }
        }

        if (string.IsNullOrWhiteSpace(outPath) && string.IsNullOrWhiteSpace(exportPath) && silent)
        {
            output.WriteLine($"{result.Root.LogicalSizeBytes}");
        }

        return 0;
    }

    private static async Task<int> ExportAsync(CliArguments parsed, TextWriter output, TextWriter error)
    {
        if (parsed.Positional is null)
        {
            return UsageError(output, error, "export requires a .custodian-scan file.");
        }

        var scanPath = parsed.Positional;
        var format = parsed.GetValue("--format") ?? "csv";
        var json = string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
        if (!json && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            return UsageError(output, error, $"Unsupported export format: {format}. Use csv or json.");
        }

        var outPath = parsed.GetValue("--out");
        if (string.IsNullOrWhiteSpace(outPath))
        {
            return UsageError(output, error, "export requires --out <file>.");
        }

        var result = await new ScanStore().LoadAsync(scanPath);
        if (json)
        {
            await ScanExporter.ExportJsonAsync(result, outPath);
        }
        else
        {
            await ScanExporter.ExportCsvAsync(result, outPath);
        }

        output.WriteLine($"Exported {outPath}");
        return 0;
    }

    private static async Task ExportByExtensionAsync(ScanResult result, string path)
    {
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            await ScanExporter.ExportJsonAsync(result, path);
        }
        else
        {
            await ScanExporter.ExportCsvAsync(result, path);
        }
    }

    private static ScanMode ParseMode(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            null or "" or "auto" => ScanMode.Auto,
            "recursive" => ScanMode.Recursive,
            "mft" => ScanMode.Mft,
            _ => throw new ArgumentException($"Unsupported scan mode: {value}")
        };
    }

    private static int? ParseThreads(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!int.TryParse(value, out var threads) || threads < 1 || threads > ScanOptions.MaxDegreeOfParallelismLimit)
        {
            throw new ArgumentException($"--threads must be a whole number from 1 to {ScanOptions.MaxDegreeOfParallelismLimit}: {value}");
        }

        return threads;
    }

    // "direct" reads the $MFT from the volume device and falls back to the enumeration if that fails;
    // "enum" always uses FSCTL_ENUM_USN_DATA. Only MFT scans use either.
    private static bool ParseMftRead(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            null or "" or "direct" => true,
            "enum" => false,
            _ => throw new ArgumentException($"Unsupported MFT read: {value}")
        };
    }

    private static int UsageError(TextWriter output, TextWriter error, string message)
    {
        error.WriteLine(message);
        PrintHelp(output);
        return 2;
    }

    private static void PrintSummary(TextWriter output, ScanResult result)
    {
        output.WriteLine($"Root:       {result.RootPath}");
        output.WriteLine($"Engine:     {result.Engine}");
        output.WriteLine($"Size:       {SizeFormatter.Format(result.Root.LogicalSizeBytes)} logical, {SizeFormatter.Format(result.Root.AllocatedSizeBytes)} allocated");
        output.WriteLine($"Contents:   {result.Root.FileCount:n0} files, {result.Root.DirectoryCount:n0} folders");
        output.WriteLine($"Duration:   {result.Duration:g}");
        foreach (var timing in result.PhaseTimings)
        {
            output.WriteLine($"Phase:      {timing.Name}: {timing.Duration.TotalSeconds:0.###}s");
        }

        foreach (var diagnostic in result.Diagnostics)
        {
            output.WriteLine($"Diagnostic: {diagnostic}");
        }

        if (result.SkippedEntries.Count > 0)
        {
            output.WriteLine($"Skipped:    {result.SkippedEntries.Count:n0}");
        }
    }

    private static void PrintVersion(TextWriter output)
    {
        var assembly = typeof(CliApp).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";

        // The SDK appends "+<commit>" to the informational version.
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        output.WriteLine($"Custodian CLI {(plus < 0 ? version : version[..plus])}");
    }

    private static void PrintHelp(TextWriter output)
    {
        output.WriteLine("""
            Custodian CLI

            Usage:
              custodian scan <path> [--mode auto|recursive|mft] [--threads <n>] [--mft-read direct|enum] [--allocated] [--out file.custodian-scan] [--export file.csv|file.json] [--silent]
              custodian export <file.custodian-scan> [--format csv|json] --out <file>
              custodian --help | --version

            Options:
              --allocated    Also read each file's allocated size: compressed, sparse and CompactOS files report the space they use.
              --threads <n>  Directories the recursive engine lists at once (1-64; default: processor count, at most 8).
              --format       Export format (default: csv).
              An option's value can also follow an equals sign: --out=data.custodian-scan.
              An unknown option, an option without its value or with a value it doesn't accept, or an extra
              argument stops with exit code 2 before anything is scanned or loaded. A path that starts with a
              dash needs .\ in front (.\-data), or it is read as an option.

            Exit codes: 0 done, 1 failed, 2 usage error.

            --mft-read applies to MFT scans (elevated, NTFS volume):
              direct  read the $MFT from the volume device, falling back to enum if that fails (default)
              enum    enumerate with FSCTL_ENUM_USN_DATA and read each file's record

            Examples:
              custodian scan C:\Data --out data.custodian-scan
              custodian scan \\server\share --export share.csv --silent
              custodian export data.custodian-scan --format json --out data.json
            """);
    }
}
