using System.Drawing;
using Microsoft.Win32;

namespace UninstallSmith.Models;

public enum ProgramKind
{
    Win32,
    Msi,
    Uwp
}

public sealed class InstalledProgram
{
    public ProgramKind Kind { get; init; } = ProgramKind.Win32;
    public string? PackageFullName { get; init; }
    public string? FamilyName { get; init; }

    public required string DisplayName { get; init; }
    public string? Version { get; init; }
    public string? Publisher { get; init; }
    public string? InstallDate { get; init; }
    public long? EstimatedSizeBytes { get; init; }
    public string? InstallLocation { get; init; }
    public string? UninstallString { get; init; }
    public string? QuietUninstallString { get; init; }
    public string? DisplayIcon { get; init; }

    /// <summary>例如 HKEY_LOCAL_MACHINE\SOFTWARE\...\Uninstall\{GUID}</summary>
    public required string RegistryPath { get; init; }

    /// <summary>相对于注册表根键的路径，用于删除。</summary>
    public required string SubKeyPath { get; init; }

    public required RegistryHive Hive { get; init; }
    public required RegistryView View { get; init; }

    public bool IsMsi { get; init; }
    public bool IsSystemComponent { get; init; }
    public bool IsUpdate { get; init; }

    public Bitmap? IconBitmap { get; init; }
    public int ImageIndex { get; set; } = -1;

    public string KindText => Kind switch
    {
        ProgramKind.Uwp => "UWP",
        ProgramKind.Msi => "MSI",
        _ => "Win32"
    };

    public string SizeText
    {
        get
        {
            if (EstimatedSizeBytes is not > 0) return string.Empty;
            var mb = EstimatedSizeBytes.Value / 1024d / 1024d;
            return mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0.0} MB";
        }
    }

    public string DateText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(InstallDate)) return string.Empty;
            return DateTime.TryParseExact(InstallDate, "yyyyMMdd", null,
                System.Globalization.DateTimeStyles.None, out var dt)
                ? dt.ToString("yyyy-MM-dd")
                : InstallDate;
        }
    }

    public override string ToString() => DisplayName;
}
