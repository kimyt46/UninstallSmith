using System.Drawing;
using Microsoft.Win32;
using UninstallSmith.Models;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace UninstallSmith.Services;

public readonly record struct UwpRemovalResult(bool Success, string Message);

public sealed class UwpPackageService
{
    public List<InstalledProgram> Scan()
    {
        var results = new List<InstalledProgram>();

        try
        {
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUser(string.Empty))
            {
                try
                {
                    if (package.IsFramework || package.IsResourcePackage) continue;
                    if (package.IsStub) continue;

                    var id = package.Id;
                    var name = package.DisplayName;
                    if (string.IsNullOrWhiteSpace(name)) name = id.Name;
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    var version = id.Version;
                    string? installLocation = null;
                    try
                    {
                        installLocation = package.InstalledLocation?.Path;
                    }
                    catch
                    {
                        // 某些系统包的安装位置不可读。
                    }

                    var publisher = SafeString(() => package.PublisherDisplayName);

                    var isSystem = false;
                    try
                    {
                        isSystem = package.SignatureKind == PackageSignatureKind.System;
                    }
                    catch
                    {
                        // 无法读取签名类型时按普通应用处理。
                    }

                    if (!isSystem && !string.IsNullOrWhiteSpace(publisher) &&
                        publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
                    {
                        // 微软内置/商店 UWP（画图、截图工具、WSL 等）默认归入系统组件。
                        isSystem = true;
                    }

                    if (!isSystem && !string.IsNullOrWhiteSpace(installLocation))
                    {
                        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        if (!string.IsNullOrEmpty(windows) &&
                            installLocation!.StartsWith(windows + "\\SystemApps",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            isSystem = true;
                        }
                    }

                    results.Add(new InstalledProgram
                    {
                        Kind = ProgramKind.Uwp,
                        DisplayName = name.Trim(),
                        Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}",
                        Publisher = publisher,
                        InstallLocation = installLocation,
                        RegistryPath = "UWP: " + id.FullName,
                        SubKeyPath = string.Empty,
                        Hive = RegistryHive.LocalMachine,
                        View = RegistryView.Registry64,
                        PackageFullName = id.FullName,
                        FamilyName = id.FamilyName,
                        IsSystemComponent = isSystem,
                        IconBitmap = TryGetLogo(package)
                    });
                }
                catch
                {
                    // 单个包读取失败不影响其它包。
                }
            }
        }
        catch
        {
            // 旧系统或受限环境下不可用，返回空列表。
        }

        return results;
    }

    public async Task<UwpRemovalResult> RemoveAsync(InstalledProgram program)
    {
        if (string.IsNullOrWhiteSpace(program.PackageFullName))
        {
            return new UwpRemovalResult(false, "缺少 UWP 包标识，无法卸载。");
        }

        try
        {
            var manager = new PackageManager();
            var operation = manager.RemovePackageAsync(program.PackageFullName, RemovalOptions.None);
            var result = await operation;

            if (result.ExtendedErrorCode is not null)
            {
                return new UwpRemovalResult(false, result.ExtendedErrorCode.Message);
            }

            return new UwpRemovalResult(true, "UWP 应用卸载请求已提交。");
        }
        catch (Exception ex)
        {
            return new UwpRemovalResult(false, ex.Message);
        }
    }

    private static string? SafeString(Func<string> getter)
    {
        try
        {
            var value = getter();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap? TryGetLogo(Package package)
    {
        try
        {
            var logo = package.Logo;
            if (logo is null) return null;

            var relative = Uri.UnescapeDataString(logo.AbsolutePath)
                .TrimStart('/')
                .Replace('/', '\\');
            if (relative.Length == 0) return null;

            var basePath = package.InstalledLocation?.Path;
            if (string.IsNullOrWhiteSpace(basePath)) return null;

            var path = Path.Combine(basePath, relative);
            if (!File.Exists(path)) return null;

            using var image = Image.FromFile(path);
            return new Bitmap(image, new Size(16, 16));
        }
        catch
        {
            return null;
        }
    }
}
