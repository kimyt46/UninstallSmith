using System.Text;
using UninstallSmith.Models;

namespace UninstallSmith.Services;

public static class CsvExporter
{
    public static void Export(IEnumerable<InstalledProgram> programs, string path)
    {
        var builder = new StringBuilder();
        builder.AppendLine("名称,类型,版本,发布者,安装日期,大小,安装位置,卸载命令,注册表路径");

        foreach (var program in programs)
        {
            builder.AppendLine(string.Join(',',
            [
                Escape(program.DisplayName),
                Escape(program.KindText),
                Escape(program.Version),
                Escape(program.Publisher),
                Escape(program.DateText),
                Escape(program.SizeText),
                Escape(program.InstallLocation),
                Escape(program.UninstallString),
                Escape(program.RegistryPath)
            ]));
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Escape(string? value)
    {
        value ??= string.Empty;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
