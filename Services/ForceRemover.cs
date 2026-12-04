using Microsoft.Win32;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public static class ForceRemover
{
    public static async Task<string> RemoveAsync(InstalledProgram program,
        IReadOnlyList<LeftoverItem> items, UwpPackageService uwpService)
    {
        var messages = new List<string>();

        if (program.Kind == ProgramKind.Uwp)
        {
            var result = await uwpService.RemoveAsync(program);
            messages.Add(result.Message);

            // 卸载未成功时不要删除应用数据，避免破坏仍然安装的应用。
            if (!result.Success)
            {
                messages.Add("UWP 卸载未成功，已跳过数据目录/残留清理。");
                return string.Join(Environment.NewLine, messages);
            }
        }
        else
        {
            messages.Add(RemoveRegistryEntry(program));
        }

        messages.AddRange(DeleteItems(items));

        if (messages.Count == 0)
        {
            messages.Add("没有需要删除的内容。");
        }

        return string.Join(Environment.NewLine, messages);
    }

    public static string RemoveRegistryEntry(InstalledProgram program)
    {
        if (program.Kind == ProgramKind.Uwp)
        {
            return "UWP 应用没有注册表卸载项。";
        }

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(program.Hive, program.View);
            baseKey.DeleteSubKeyTree(program.SubKeyPath, throwOnMissingSubKey: false);
            return "已删除注册表卸载项。";
        }
        catch (Exception ex)
        {
            return "删除注册表卸载项失败：" + ex.Message;
        }
    }

    public static List<string> DeleteItems(IEnumerable<LeftoverItem> items)
    {
        var messages = new List<string>();

        foreach (var item in items)
        {
            switch (item.Type)
            {
                case LeftoverType.Directory:
                    if (!LeftoverScanner.IsSafeToDelete(item.Path))
                    {
                        messages.Add($"已跳过不安全路径：{item.Path}");
                        break;
                    }

                    try
                    {
                        Directory.Delete(item.Path, recursive: true);
                        messages.Add($"已删除目录：{item.Path}");
                    }
                    catch (Exception ex)
                    {
                        messages.Add($"删除目录失败 {item.Path}：{ex.Message}");
                    }
                    break;

                case LeftoverType.File:
                    try
                    {
                        if (File.Exists(item.Path))
                        {
                            File.Delete(item.Path);
                            messages.Add($"已删除文件：{item.Path}");
                        }
                    }
                    catch (Exception ex)
                    {
                        messages.Add($"删除文件失败 {item.Path}：{ex.Message}");
                    }
                    break;

                case LeftoverType.RegistryKey:
                    if (!LeftoverScanner.IsSafeRegistryKey(item.Hive, item.SubKeyPath))
                    {
                        messages.Add($"已跳过不安全的注册表键：{item.Path}");
                        break;
                    }

                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(item.Hive, item.View);
                        baseKey.DeleteSubKeyTree(item.SubKeyPath!, throwOnMissingSubKey: false);
                        messages.Add($"已删除注册表键：{item.Path}");
                    }
                    catch (Exception ex)
                    {
                        messages.Add($"删除注册表键失败 {item.Path}：{ex.Message}");
                    }
                    break;
            }
        }

        return messages;
    }
}
