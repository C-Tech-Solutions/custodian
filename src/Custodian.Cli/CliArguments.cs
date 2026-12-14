namespace Custodian.Cli;

/// <summary>An option a command accepts: a flag when <see cref="ValueName"/> is null, otherwise a name and a value.</summary>
internal sealed record CliOption(string Name, string? ValueName = null)
{
    public bool TakesValue => ValueName is not null;
}

/// <summary>A command, the one argument it takes before or among its options, and its options.</summary>
internal sealed record CliCommand(string Name, IReadOnlyList<CliOption> Options);

/// <summary>
/// A command's arguments, checked against its option table. Option names ignore case. A value follows its
/// option as the next argument or after <c>=</c> (<c>--out=file</c>). An argument that starts with <c>--</c>
/// is never taken as a value, and neither is <c>-h</c>, so <c>--out --silent</c> is <c>--out</c> without a value;
/// <c>--out=--silent</c> still works. An empty value counts as missing. Any other argument that starts with a
/// dash, <c>-</c> included, is an option, never the path, so <c>-silent</c> is reported as unknown wherever it is. When an option is given twice,
/// the first value counts.
/// </summary>
internal sealed class CliArguments
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _flags = new(StringComparer.OrdinalIgnoreCase);

    private CliArguments()
    {
    }

    /// <summary>The command's one positional argument: the path to scan or the scan file to export.</summary>
    public string? Positional { get; private set; }

    public bool HelpRequested { get; private set; }

    public bool VersionRequested { get; private set; }

    /// <summary>The first thing wrong with the arguments, worded for the user, or null.</summary>
    public string? Error { get; private set; }

    public string? GetValue(string name) => _values.GetValueOrDefault(name);

    public bool HasFlag(string name) => _flags.Contains(name);

    public static CliArguments Parse(CliCommand command, IReadOnlyList<string> args)
    {
        var parsed = new CliArguments();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (IsHelp(arg))
            {
                parsed.HelpRequested = true;
                continue;
            }

            if (IsVersion(arg))
            {
                parsed.VersionRequested = true;
                continue;
            }

            if (!arg.StartsWith('-'))
            {
                if (parsed.Positional is null)
                {
                    parsed.Positional = arg;
                }
                else
                {
                    parsed.Error ??= $"Unexpected argument: {arg}. Put a path that contains spaces in quotes.";
                }

                continue;
            }

            var equals = arg.IndexOf('=', StringComparison.Ordinal);
            var name = equals < 0 ? arg : arg[..equals];
            var option = arg.StartsWith("--", StringComparison.Ordinal)
                ? command.Options.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))
                : null;
            if (option is null)
            {
                parsed.Error ??= UnknownOption(command, name);
                continue;
            }

            if (!option.TakesValue)
            {
                if (equals >= 0)
                {
                    parsed.Error ??= $"{option.Name} doesn't take a value.";
                }
                else
                {
                    parsed._flags.Add(option.Name);
                }

                continue;
            }

            string? value = null;
            if (equals >= 0)
            {
                value = arg[(equals + 1)..];
            }
            else if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) && !IsHelp(args[i + 1]))
            {
                value = args[++i];
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                parsed.Error ??= $"{option.Name} needs a value: {option.Name} <{option.ValueName}>";
                continue;
            }

            parsed._values.TryAdd(option.Name, value);
        }

        return parsed;
    }

    public static bool IsHelp(string arg)
        => string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase);

    public static bool IsVersion(string arg) => string.Equals(arg, "--version", StringComparison.OrdinalIgnoreCase);

    /// <summary>" Did you mean x?" for the candidate closest to <paramref name="input"/>, or "" if none is close.</summary>
    public static string Suggest(string input, IEnumerable<string> candidates)
    {
        var typed = input.TrimStart('-').ToLowerInvariant();
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var candidate in candidates)
        {
            var distance = EditDistance(typed, candidate.TrimStart('-').ToLowerInvariant());
            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best is not null && bestDistance <= 2 ? $" Did you mean {best}?" : "";
    }

    private static string UnknownOption(CliCommand command, string name)
        => $"Unknown option for {command.Name}: {name}.{Suggest(name, command.Options.Select(o => o.Name))}";

    private static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
