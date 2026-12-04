using System.Text;
using System.Text.Json;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public sealed class SnapshotEntry
{
    public string Identity { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Version { get; set; }
    public string? Publisher { get; set; }
    public string Kind { get; set; } = string.Empty;
}

public sealed class SnapshotFile
{
    public DateTime CreatedUtc { get; set; }
    public List<SnapshotEntry> Entries { get; set; } = [];
}

public sealed class SnapshotComparison
{
    public List<SnapshotEntry> Added { get; } = [];
    public List<SnapshotEntry> Removed { get; } = [];
    public List<(SnapshotEntry Before, SnapshotEntry After)> Changed { get; } = [];

    public int TotalChanges => Added.Count + Removed.Count + Changed.Count;
}

public static class SnapshotService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static void Save(IEnumerable<InstalledProgram> programs, string path)
    {
        var snapshot = new SnapshotFile
        {
            CreatedUtc = DateTime.UtcNow,
            Entries = programs
                .Select(ToEntry)
                .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
        };

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static SnapshotFile Load(string path)
    {
        var snapshot = JsonSerializer.Deserialize<SnapshotFile>(File.ReadAllText(path), JsonOptions);
        return snapshot ?? throw new InvalidDataException("快照文件内容无效。");
    }

    public static SnapshotComparison Compare(SnapshotFile before, IEnumerable<InstalledProgram> current)
    {
        var oldMap = new Dictionary<string, SnapshotEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in before.Entries)
        {
            oldMap.TryAdd(entry.Identity, entry);
        }

        var newMap = new Dictionary<string, SnapshotEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var program in current)
        {
            var entry = ToEntry(program);
            newMap.TryAdd(entry.Identity, entry);
        }

        var comparison = new SnapshotComparison();

        foreach (var (identity, entry) in newMap)
        {
            if (!oldMap.TryGetValue(identity, out var oldEntry))
            {
                comparison.Added.Add(entry);
                continue;
            }

            if (!string.Equals(oldEntry.Version, entry.Version, StringComparison.OrdinalIgnoreCase))
            {
                comparison.Changed.Add((oldEntry, entry));
            }
        }

        foreach (var (identity, entry) in oldMap)
        {
            if (!newMap.ContainsKey(identity))
            {
                comparison.Removed.Add(entry);
            }
        }

        comparison.Added.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        comparison.Removed.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        comparison.Changed.Sort((a, b) => string.Compare(a.After.Name, b.After.Name, StringComparison.CurrentCultureIgnoreCase));

        return comparison;
    }

    private static SnapshotEntry ToEntry(InstalledProgram program)
    {
        var identity = program.Kind == ProgramKind.Uwp
            ? "UWP|" + (program.FamilyName ?? program.DisplayName)
            : "REG|" + program.RegistryPath;

        return new SnapshotEntry
        {
            Identity = identity,
            Name = program.DisplayName,
            Version = program.Version,
            Publisher = program.Publisher,
            Kind = program.KindText
        };
    }
}
