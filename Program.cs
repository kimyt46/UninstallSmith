using System.Runtime.InteropServices;
using System.Text;
using UninstallSmith.Services;

namespace UninstallSmith;

internal static class Program
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    private static int Main(string[] args)
    {
        var cliMode = args.Any(a =>
            a.Equals("--list", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--compare", StringComparison.OrdinalIgnoreCase));

        if (cliMode)
        {
            return RunCliMode(args);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunCliMode(string[] args)
    {
        AttachConsole(AttachParentProcess);
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // 某些宿主不允许修改控制台编码。
        }

        var programs = ProgramCatalog.ScanAll(out var uwpError);
        if (!string.IsNullOrWhiteSpace(uwpError))
        {
            Console.WriteLine("UWP 枚举警告: " + uwpError);
        }

        var outPath = GetArgument(args, "--out");
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            CsvExporter.Export(
                programs.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase),
                outPath);
            Console.WriteLine("CSV 已导出: " + outPath);
        }

        var snapshotPath = GetArgument(args, "--snapshot");
        if (!string.IsNullOrWhiteSpace(snapshotPath))
        {
            try
            {
                SnapshotService.Save(programs, snapshotPath);
                Console.WriteLine("快照已保存: " + snapshotPath);
            }
            catch (Exception ex)
            {
                Console.WriteLine("保存快照失败: " + ex.Message);
                return 1;
            }
        }

        var comparePath = GetArgument(args, "--compare");
        if (!string.IsNullOrWhiteSpace(comparePath))
        {
            try
            {
                var snapshot = SnapshotService.Load(comparePath);
                var comparison = SnapshotService.Compare(snapshot, programs);
                Console.WriteLine(
                    $"快照时间 {snapshot.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}：" +
                    $"新增 {comparison.Added.Count}，移除 {comparison.Removed.Count}，版本变化 {comparison.Changed.Count}");

                foreach (var entry in comparison.Added)
                {
                    Console.WriteLine($"+ {entry.Name}\t{entry.Version}");
                }

                foreach (var entry in comparison.Removed)
                {
                    Console.WriteLine($"- {entry.Name}\t{entry.Version}");
                }

                foreach (var (before, after) in comparison.Changed)
                {
                    Console.WriteLine($"~ {after.Name}\t{before.Version} -> {after.Version}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("对比快照失败: " + ex.Message);
                return 1;
            }
        }

        Console.WriteLine($"已安装程序数量: {programs.Count}");
        foreach (var program in programs.OrderBy(
                     p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            Console.WriteLine(
                $"{program.DisplayName}\t{program.KindText}\t{program.Version}\t{program.Publisher}\t{program.RegistryPath}");
        }

        return 0;
    }

    private static string? GetArgument(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
