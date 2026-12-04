using System.Diagnostics;
using System.Text.RegularExpressions;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public readonly record struct UninstallLaunchResult(bool Success, string? Error)
{
    public static UninstallLaunchResult Ok() => new(true, null);
    public static UninstallLaunchResult Fail(string error) => new(false, error);
}

public static class UninstallService
{
    /// <summary>把 "msiexec /I{ProductCode}" 形式的安装命令转换为卸载命令。</summary>
    public static string NormalizeMsiCommand(string command)
    {
        return Regex.Replace(
            command,
            @"(?i)(msiexec(?:\.exe)?[""']?\s+)/I(?=\s*\{)",
            "$1/X");
    }

    /// <summary>拆分命令行中的可执行文件和参数，支持带引号的路径。</summary>
    public static (string? Executable, string? Arguments) SplitCommand(string command)
    {
        command = command.Trim();
        if (command.Length == 0) return (null, null);

        if (command[0] == '"')
        {
            var end = command.IndexOf('"', 1);
            if (end > 1)
            {
                return (command[1..end], command[(end + 1)..].Trim());
            }
        }

        var space = command.IndexOf(' ');
        return space < 0
            ? (command, string.Empty)
            : (command[..space], command[(space + 1)..].Trim());
    }

    public static string? ExtractExecutablePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;

        var (exe, _) = SplitCommand(command);
        if (string.IsNullOrWhiteSpace(exe)) return null;

        try
        {
            return Environment.ExpandEnvironmentVariables(exe!.Trim().Trim('"'));
        }
        catch
        {
            return exe;
        }
    }

    public static UninstallLaunchResult Launch(InstalledProgram program, bool quiet)
    {
        var raw = quiet
            ? (program.QuietUninstallString ?? program.UninstallString)
            : program.UninstallString;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return UninstallLaunchResult.Fail("该程序没有提供卸载命令，可以使用“强制删除”。");
        }

        var command = NormalizeMsiCommand(raw);
        var (exe, arguments) = SplitCommand(command);
        if (string.IsNullOrWhiteSpace(exe))
        {
            return UninstallLaunchResult.Fail("无法解析卸载命令。");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Environment.ExpandEnvironmentVariables(exe!),
                Arguments = arguments ?? string.Empty,
                UseShellExecute = true
            };
            Process.Start(psi);
            return UninstallLaunchResult.Ok();
        }
        catch (Exception ex)
        {
            return UninstallLaunchResult.Fail("启动卸载程序失败：" + ex.Message);
        }
    }
}
