using System.Globalization;
using System.Text.RegularExpressions;
using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Loading.Yaml;
using Diag.Knowledge.Model;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Diag.Knowledge.Loading;

/// <summary>
/// Loads and validates a knowledge pack directory: <c>pack.yaml</c>, <c>modules.yaml</c> and optional
/// <c>faults/*.yaml</c> (read in ordinal file-name order). Every problem found is collected, and they are thrown
/// together as one <see cref="KnowledgePackException"/>; each names the file and, where there is one, the entry.
/// </summary>
public static partial class KnowledgePackLoader
{
    private const string PackFileName = "pack.yaml";
    private const string ModulesFileName = "modules.yaml";
    private const string FaultsDirectoryName = "faults";
    private const int SupportedSchema = 1;

    // Duplicate-key checking: otherwise a repeated key silently wins ("severity: stop" then "severity: info" loads as Info).
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .WithDuplicateKeyChecking()
        .Build();

    private static readonly Dictionary<string, Severity> Severities = new(StringComparer.Ordinal)
    {
        ["stop"] = Severity.Stop,
        ["soon"] = Severity.Soon,
        ["info"] = Severity.Info,
        ["unknown"] = Severity.Unknown,
    };

    public static KnowledgePack Load(string directory)
    {
        var problems = new List<string>();

        var pack = Read<PackFile>(directory, PackFileName, problems);
        if (pack is not null)
        {
            CheckPack(pack, problems);
        }

        var modules = ReadModules(directory, problems);
        var faults = ReadFaults(directory, modules, problems);

        if (problems.Count > 0)
        {
            throw new KnowledgePackException(problems);
        }

        return new KnowledgePack(pack!.Id!, pack.Version!, Text(pack.Title), pack.Demo, modules.Values, faults);
    }

    private static void CheckPack(PackFile pack, List<string> problems)
    {
        if (pack.Schema != SupportedSchema)
        {
            problems.Add($"{PackFileName}: schema must be {SupportedSchema}, found {pack.Schema}");
        }

        if (pack.Id is null || !IdPattern().IsMatch(pack.Id))
        {
            problems.Add($"{PackFileName}: id \"{pack.Id}\" must use only a-z, 0-9 and '-'");
        }

        if (pack.Version is null || !VersionPattern().IsMatch(pack.Version))
        {
            problems.Add($"{PackFileName}: version \"{pack.Version}\" must look like 1.2.3");
        }

        CheckText(pack.Title, "title", PackFileName, problems);
    }

    private static Dictionary<byte, KnownModule> ReadModules(string directory, List<string> problems)
    {
        var modules = new Dictionary<byte, KnownModule>();
        var file = Read<ModulesFile>(directory, ModulesFileName, problems);
        foreach (var (entry, number) in (file?.Modules ?? []).Select((e, i) => (e, i + 1)))
        {
            if (entry is null)
            {
                problems.Add($"{ModulesFileName}: entry {number} is empty");
                continue;
            }

            if (!TryParseHex(entry.Address, 2, out var parsed))
            {
                problems.Add($"{ModulesFileName}: bad address \"{entry.Address}\" (expected 0x followed by 2 hex digits)");
                continue;
            }

            var address = (byte)parsed;
            var where = $"{ModulesFileName}, module 0x{address:X2}";
            CheckText(entry.Name, "name", where, problems);
            CheckSources(entry.Sources, where, problems);

            if (!modules.TryAdd(address, new KnownModule(address, Text(entry.Name), entry.Optional, entry.Sources ?? [])))
            {
                problems.Add($"{where}: duplicate address");
            }
        }

        return modules;
    }

    private static List<FaultInfo> ReadFaults(string directory, Dictionary<byte, KnownModule> modules, List<string> problems)
    {
        var faults = new List<FaultInfo>();
        var foundIn = new Dictionary<(byte Module, uint Code), string>();
        var faultsDirectory = Path.Combine(directory, FaultsDirectoryName);
        if (!Directory.Exists(faultsDirectory))
        {
            return faults;
        }

        var paths = Directory.GetFiles(faultsDirectory, "*.yaml").Order(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var fileName = $"{FaultsDirectoryName}/{Path.GetFileName(path)}";
            var file = Read<FaultsFile>(directory, fileName, problems);
            if (file is null)
            {
                continue;
            }

            if (!TryParseHex(file.Module, 2, out var parsedModule))
            {
                problems.Add($"{fileName}: bad module address \"{file.Module}\" (expected 0x followed by 2 hex digits)");
                continue;
            }

            var module = (byte)parsedModule;
            if (!modules.ContainsKey(module))
            {
                problems.Add($"{fileName}: module 0x{module:X2} is not listed in {ModulesFileName}");
            }

            foreach (var (entry, number) in (file.Faults ?? []).Select((e, i) => (e, i + 1)))
            {
                if (entry is null)
                {
                    problems.Add($"{fileName}: entry {number} is empty");
                    continue;
                }

                if (ReadFault(entry, module, fileName, foundIn, problems) is { } fault)
                {
                    faults.Add(fault);
                }
            }
        }

        return faults;
    }

    private static FaultInfo? ReadFault(
        FaultEntry entry, byte module, string fileName, Dictionary<(byte, uint), string> foundIn, List<string> problems)
    {
        if (!TryParseHex(entry.Code, 6, out var code))
        {
            problems.Add($"{fileName}: bad code \"{entry.Code}\" (expected 0x followed by 6 hex digits)");
            return null;
        }

        var where = $"{fileName}, code 0x{code:X6}";
        var problemsBefore = problems.Count;

        if (!foundIn.TryAdd((module, code), fileName))
        {
            problems.Add($"{where}: duplicate code (already in {foundIn[(module, code)]})");
        }

        var severity = Severity.Unknown;
        if (entry.Severity is null || !Severities.TryGetValue(entry.Severity, out severity))
        {
            problems.Add($"{where}: severity \"{entry.Severity}\" must be stop, soon, info or unknown");
        }
        else if (severity is Severity.Stop or Severity.Soon && entry.Seriousness is null)
        {
            problems.Add($"{where}: severity \"{entry.Severity}\" needs \"seriousness\" text");
        }

        CheckText(entry.Title, "title", where, problems);
        CheckOptionalText(entry.Meaning, "meaning", where, problems);
        CheckOptionalText(entry.Seriousness, "seriousness", where, problems);
        CheckOptionalText(entry.Advice, "advice", where, problems);
        foreach (var cause in entry.Causes ?? [])
        {
            CheckText(cause, "causes", where, problems);
        }

        CheckSources(entry.Sources, where, problems);

        if (problems.Count > problemsBefore)
        {
            return null;
        }

        return new FaultInfo(
            module,
            code,
            severity,
            Text(entry.Title),
            OptionalText(entry.Meaning),
            OptionalText(entry.Seriousness),
            [.. (entry.Causes ?? []).Select(Text)],
            OptionalText(entry.Advice),
            entry.Sources!);
    }

    /// <summary>Reads one file; a missing file or a YAML problem is recorded and gives null.</summary>
    private static T? Read<T>(string directory, string relativePath, List<string> problems)
        where T : class, new()
    {
        var path = Path.Combine(directory, relativePath);
        if (!File.Exists(path))
        {
            problems.Add($"{relativePath}: file is missing");
            return null;
        }

        try
        {
            return Deserializer.Deserialize<T?>(File.ReadAllText(path)) ?? new T();
        }
        catch (YamlException ex)
        {
            problems.Add($"{relativePath}: line {ex.Start.Line}: {Reason(ex)}");
            return null;
        }
    }

    /// <summary>A readable reason without YamlDotNet's position prefix or .NET type names.</summary>
    private static string Reason(YamlException ex)
    {
        var message = (ex.InnerException as YamlException ?? ex).Message;
        var unknownKey = UnknownKeyPattern().Match(message);
        if (unknownKey.Success)
        {
            return $"unknown key \"{unknownKey.Groups[1].Value}\"";
        }

        var duplicateKey = DuplicateKeyPattern().Match(message);
        if (duplicateKey.Success)
        {
            return $"duplicate key \"{duplicateKey.Groups[1].Value}\"";
        }

        return PositionPrefixPattern().Replace(message, string.Empty);
    }

    private static void CheckText(Dictionary<string, string>? text, string key, string where, List<string> problems)
    {
        if (text is null || !text.TryGetValue(LocalizedText.English, out var english) || string.IsNullOrWhiteSpace(english))
        {
            problems.Add($"{where}: \"{key}\" needs English (en) text");
        }
    }

    private static void CheckOptionalText(Dictionary<string, string>? text, string key, string where, List<string> problems)
    {
        if (text is not null)
        {
            CheckText(text, key, where, problems);
        }
    }

    private static void CheckSources(List<string>? sources, string where, List<string> problems)
    {
        if (sources is null || !sources.Any(s => !string.IsNullOrWhiteSpace(s)))
        {
            problems.Add($"{where}: needs at least one source");
        }
    }

    private static LocalizedText Text(Dictionary<string, string>? values) => new(values ?? []);

    private static LocalizedText? OptionalText(Dictionary<string, string>? values) => values is null ? null : new(values);

    /// <summary>Parses <c>0x</c> followed by exactly <paramref name="digits"/> hex digits (case-insensitive digits).</summary>
    private static bool TryParseHex(string? text, int digits, out uint value)
    {
        value = 0;
        return text is not null
            && text.Length == digits + 2
            && text.StartsWith("0x", StringComparison.Ordinal)
            && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("Property '([^']+)' not found on type")]
    private static partial Regex UnknownKeyPattern();

    [GeneratedRegex(@"Encountered duplicate key (\S+)")]
    private static partial Regex DuplicateKeyPattern();

    [GeneratedRegex(@"^\(Line: \d+, Col: \d+, Idx: \d+\) - \(Line: \d+, Col: \d+, Idx: \d+\): ")]
    private static partial Regex PositionPrefixPattern();
}
