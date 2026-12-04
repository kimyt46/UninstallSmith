using System.Drawing;
using Microsoft.Win32;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public sealed class ProgramScanner
{
    private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public List<InstalledProgram> ScanAll(bool includeSystemComponents = false)
    {
        var map = new Dictionary<string, InstalledProgram>(StringComparer.OrdinalIgnoreCase);

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                if (!Environment.Is64BitOperatingSystem && view == RegistryView.Registry64)
                {
                    continue;
                }

                ScanView(hive, view, includeSystemComponents, map);
            }
        }

        return map.Values.ToList();
    }

    private static void ScanView(RegistryHive hive, RegistryView view, bool includeSystemComponents,
        IDictionary<string, InstalledProgram> map)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var root = baseKey.OpenSubKey(UninstallKeyPath);
            if (root is null) return;

            foreach (var subName in root.GetSubKeyNames())
            {
                using var sub = root.OpenSubKey(subName);
                if (sub is null) continue;

                var displayName = (sub.GetValue("DisplayName") as string)?.Trim();
                if (string.IsNullOrWhiteSpace(displayName)) continue;

                var systemComponent = ReadInt(sub.GetValue("SystemComponent")) == 1;
                if (!includeSystemComponents && systemComponent) continue;

                var parentKey = sub.GetValue("ParentKeyName") as string;
                var releaseType = sub.GetValue("ReleaseType") as string;
                var isUpdate = !string.IsNullOrEmpty(parentKey) ||
                               (!string.IsNullOrEmpty(releaseType) &&
                                !releaseType.Equals("Security Update", StringComparison.OrdinalIgnoreCase));

                // 同一卸载项在 32/64 位视图中可能各出现一次，用 hive+子键名去重，64 位优先。
                var keyId = $"{hive}\\{subName}";
                if (map.TryGetValue(keyId, out var existing) && existing.View == RegistryView.Registry64)
                {
                    continue;
                }

                var uninstall = sub.GetValue("UninstallString") as string;
                var iconSource = sub.GetValue("DisplayIcon") as string;
                var installLocation = NormalizeDirectory(sub.GetValue("InstallLocation") as string);
                var isMsi = uninstall?.Contains("msiexec", StringComparison.OrdinalIgnoreCase) == true;

                map[keyId] = new InstalledProgram
                {
                    Kind = isMsi ? ProgramKind.Msi : ProgramKind.Win32,
                    DisplayName = displayName,
                    Version = (sub.GetValue("DisplayVersion") as string)?.Trim(),
                    Publisher = (sub.GetValue("Publisher") as string)?.Trim(),
                    InstallDate = (sub.GetValue("InstallDate") as string)?.Trim(),
                    EstimatedSizeBytes = ReadSize(sub.GetValue("EstimatedSize")),
                    InstallLocation = installLocation,
                    UninstallString = uninstall,
                    QuietUninstallString = sub.GetValue("QuietUninstallString") as string,
                    DisplayIcon = iconSource,
                    RegistryPath = $"{HiveName(hive)}\\{UninstallKeyPath}\\{subName}",
                    SubKeyPath = $@"{UninstallKeyPath}\{subName}",
                    Hive = hive,
                    View = view,
                    IsMsi = isMsi,
                    IsSystemComponent = systemComponent,
                    IsUpdate = isUpdate,
                    IconBitmap = TryExtractIcon(iconSource, uninstall)
                };
            }
        }
        catch
        {
            // 某个视图无法读取时跳过，不影响其它视图。
        }
    }

    private static Bitmap? TryExtractIcon(string? displayIcon, string? uninstallString)
    {
        var candidates = new List<(string Path, int Index)>();

        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            candidates.Add(ParseDisplayIcon(displayIcon!));
        }

        var exe = UninstallService.ExtractExecutablePath(uninstallString);
        if (!string.IsNullOrWhiteSpace(exe))
        {
            candidates.Add((exe!, 0));
        }

        foreach (var (rawPath, index) in candidates)
        {
            try
            {
                var path = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
                if (!File.Exists(path)) continue;

                if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                    index > 0)
                {
                    var bitmap = IconExtractor.Extract(path, index);
                    if (bitmap is not null) return bitmap;
                }

                using var icon = Icon.ExtractAssociatedIcon(path);
                if (icon is not null) return icon.ToBitmap();
            }
            catch
            {
                // 单个图标失败不影响其它候选。
            }
        }

        return null;
    }

    private static (string Path, int Index) ParseDisplayIcon(string raw)
    {
        raw = raw.Trim();

        var comma = raw.LastIndexOf(',');
        if (comma > 1)
        {
            var suffix = raw[(comma + 1)..].Trim();
            if (int.TryParse(suffix, out var index))
            {
                return (raw[..comma].Trim().Trim('"'), index);
            }
        }

        return (raw.Trim('"'), 0);
    }

    private static long? ReadSize(object? value)
    {
        return value switch
        {
            int i when i > 0 => i * 1024L,
            long l when l > 0 => l * 1024L,
            string s when long.TryParse(s, out var n) && n > 0 => n * 1024L,
            _ => null
        };
    }

    private static int ReadInt(object? value)
    {
        return value switch
        {
            int i => i,
            long l => (int)l,
            string s when int.TryParse(s, out var n) => n,
            _ => 0
        };
    }

    private static string? NormalizeDirectory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            return Environment.ExpandEnvironmentVariables(value.Trim().Trim('"').TrimEnd('\\'));
        }
        catch
        {
            return value;
        }
    }

    private static string HiveName(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKEY_LOCAL_MACHINE",
        RegistryHive.CurrentUser => "HKEY_CURRENT_USER",
        RegistryHive.ClassesRoot => "HKEY_CLASSES_ROOT",
        RegistryHive.Users => "HKEY_USERS",
        RegistryHive.CurrentConfig => "HKEY_CURRENT_CONFIG",
        _ => hive.ToString()
    };
}
