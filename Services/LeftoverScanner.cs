using System.Text.RegularExpressions;
using Microsoft.Win32;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public enum LeftoverType
{
    Directory,
    File,
    RegistryKey
}

public sealed class LeftoverItem
{
    private LeftoverItem(string path, string displayKind, LeftoverType type,
        bool defaultChecked, RegistryHive hive, RegistryView view, string? subKeyPath)
    {
        Path = path;
        DisplayKind = displayKind;
        Type = type;
        DefaultChecked = defaultChecked;
        Hive = hive;
        View = view;
        SubKeyPath = subKeyPath;
    }

    public string Path { get; }
    public string DisplayKind { get; }
    public LeftoverType Type { get; }
    public bool DefaultChecked { get; }
    public RegistryHive Hive { get; }
    public RegistryView View { get; }
    public string? SubKeyPath { get; }

    public static LeftoverItem Directory(string path, string displayKind, bool defaultChecked = true) =>
        new(path, displayKind, LeftoverType.Directory, defaultChecked, default, default, null);

    public static LeftoverItem File(string path, string displayKind, bool defaultChecked = false) =>
        new(path, displayKind, LeftoverType.File, defaultChecked, default, default, null);

    public static LeftoverItem Registry(RegistryHive hive, RegistryView view, string subKey,
        string displayKind, bool defaultChecked = false) =>
        new($"{HiveName(hive)}\\{subKey}", displayKind, LeftoverType.RegistryKey, defaultChecked,
            hive, view, subKey);

    public override string ToString() => $"{Path}    [{DisplayKind}]";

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

public static class LeftoverScanner
{
    private static readonly string[] ProtectedRegistryRoots =
    [
        "Microsoft", "Windows", "Classes", "Policies", "Wow6432Node",
        "RegisteredApplications", "Clients", "Intel", "Adobe", "Google", "Tencent"
    ];

    public static List<LeftoverItem> Find(InstalledProgram program)
    {
        var found = new Dictionary<string, LeftoverItem>(StringComparer.OrdinalIgnoreCase);

        void AddItem(LeftoverItem item)
        {
            found.TryAdd(item.Path, item);
        }

        void AddDirectory(string? path, string kind, bool defaultChecked = true)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            try
            {
                var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                if (!System.IO.Directory.Exists(full)) return;
                if (!IsSafeToDelete(full)) return;
                AddItem(LeftoverItem.Directory(full, kind, defaultChecked));
            }
            catch
            {
                // 忽略非法路径。
            }
        }

        if (program.Kind == ProgramKind.Uwp && !string.IsNullOrWhiteSpace(program.FamilyName))
        {
            AddDirectory(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Packages", program.FamilyName!),
                "UWP 数据目录");
        }

        AddDirectory(program.InstallLocation, "安装目录");

        var names = CandidateNames(program);
        foreach (var name in names)
        {
            AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), name), "Program Files");
            AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), name), "Program Files (x86)");
            AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), name), "ProgramData");
            AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name), "LocalAppData");
            AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name), "Roaming");

            if (!string.IsNullOrWhiteSpace(program.Publisher))
            {
                var publisher = program.Publisher!.Trim();
                AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), publisher, name),
                    "LocalAppData\\Publisher");
                AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), publisher, name),
                    "Roaming\\Publisher");
                AddDirectory(Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), publisher, name),
                    "ProgramData\\Publisher");
            }
        }

        foreach (var name in names)
        {
            FindShortcuts(name, AddItem);
            FindRegistryKeys(name, program.Publisher, AddItem);
        }

        return found.Values
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Path, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool IsSafeToDelete(string path)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\');
            var root = Path.GetPathRoot(full)?.TrimEnd('\\');
            if (string.IsNullOrEmpty(root)) return false;

            // 不允许删除盘符根目录或过浅路径。
            if (full.Equals(root, StringComparison.OrdinalIgnoreCase)) return false;
            if (full.Length <= root.Length + 4) return false;

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            var protectedRoots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
                programFiles,
                programFilesX86,
                commonAppData,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                userProfile
            };

            void Protect(string? path)
            {
                if (!string.IsNullOrWhiteSpace(path)) protectedRoots.Add(path!);
            }

            Protect(Combine(programFiles, "Common Files"));
            Protect(Combine(programFilesX86, "Common Files"));
            Protect(Combine(programFiles, "WindowsApps"));
            Protect(Combine(commonAppData, "Microsoft"));

            var usersRoot = Path.GetDirectoryName(userProfile.TrimEnd('\\'));
            if (!string.IsNullOrWhiteSpace(usersRoot))
            {
                Protect(Path.Combine(usersRoot, "Public"));
                Protect(Path.Combine(usersRoot, "Default"));
            }

            foreach (var protectedRoot in protectedRoots)
            {
                if (string.IsNullOrWhiteSpace(protectedRoot)) continue;
                var normalized = protectedRoot.TrimEnd('\\');

                // 不能删除受保护目录本身。
                if (full.Equals(normalized, StringComparison.OrdinalIgnoreCase)) return false;

                // 不能删除任何包含受保护目录的上层目录。
                if (normalized.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            }

            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            if (!string.IsNullOrEmpty(windows) &&
                full.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsSafeRegistryKey(RegistryHive hive, string? subKeyPath)
    {
        if (string.IsNullOrWhiteSpace(subKeyPath)) return false;

        var parts = subKeyPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;

        if (!parts[0].Equals("Software", StringComparison.OrdinalIgnoreCase)) return false;

        // 无论层级多深，都不允许把 Software 下的知名厂商/系统根键作为目标。
        if (ProtectedRegistryRoots.Any(p => p.Equals(parts[1], StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return true;
    }

    private static void FindShortcuts(string name, Action<LeftoverItem> add)
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
        ];

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root) || !System.IO.Directory.Exists(root)) continue;

            try
            {
                foreach (var file in System.IO.Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    var fileName = Path.GetFileNameWithoutExtension(file);
                    if (fileName.Contains(name, StringComparison.OrdinalIgnoreCase))
                    {
                        add(LeftoverItem.File(file, "快捷方式"));
                    }
                }
            }
            catch
            {
                // 权限不足时跳过。
            }
        }
    }

    private static void FindRegistryKeys(string name, string? publisher, Action<LeftoverItem> add)
    {
        var candidates = new List<(RegistryHive Hive, RegistryView View, string SubKey)>
        {
            (RegistryHive.CurrentUser, RegistryView.Registry64, $@"Software\{name}"),
            (RegistryHive.LocalMachine, RegistryView.Registry64, $@"Software\{name}"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, $@"Software\{name}")
        };

        if (!string.IsNullOrWhiteSpace(publisher) &&
            !publisher.Contains('\\') && !publisher.Contains('/'))
        {
            candidates.Add((RegistryHive.CurrentUser, RegistryView.Registry64, $@"Software\{publisher}\{name}"));
            candidates.Add((RegistryHive.LocalMachine, RegistryView.Registry64, $@"Software\{publisher}\{name}"));
            candidates.Add((RegistryHive.LocalMachine, RegistryView.Registry32, $@"Software\{publisher}\{name}"));
        }

        foreach (var (hive, view, subKey) in candidates)
        {
            if (!IsSafeRegistryKey(hive, subKey)) continue;

            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(subKey);
                if (key is null) continue;

                var kind = hive == RegistryHive.CurrentUser ? "HKCU 注册表键" : "HKLM 注册表键";
                add(LeftoverItem.Registry(hive, view, subKey, kind));
            }
            catch
            {
                // 无权限或键不存在时跳过。
            }
        }
    }

    private static string? Combine(string root, params string[] parts)
    {
        if (string.IsNullOrWhiteSpace(root)) return null;
        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part)) return null;
        }

        try
        {
            return Path.Combine([root, .. parts]);
        }
        catch
        {
            return null;
        }
    }

    private static List<string> CandidateNames(InstalledProgram program)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var name = program.DisplayName.Trim();

        if (IsUsableName(name)) names.Add(name);

        var withoutArch = Regex.Replace(name, @"\s*\((x64|x86|32-bit|64-bit)\)\s*$", string.Empty,
            RegexOptions.IgnoreCase).Trim();
        if (IsUsableName(withoutArch)) names.Add(withoutArch);

        var withoutVersion = Regex.Replace(withoutArch, @"\s+v?\d+(\.\d+){1,3}$", string.Empty).Trim();
        if (IsUsableName(withoutVersion)) names.Add(withoutVersion);

        return names.Take(5).ToList();
    }

    private static bool IsUsableName(string name)
    {
        return name.Length >= 2 &&
               name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
               name is not "." and not "..";
    }
}
