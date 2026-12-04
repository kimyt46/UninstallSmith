using UninstallSmith.Models;

namespace UninstallSmith.Services;

public static class ProgramCatalog
{
    public static List<InstalledProgram> ScanAll(out string? uwpError)
    {
        uwpError = null;
        var programs = new List<InstalledProgram>();

        programs.AddRange(new ProgramScanner().ScanAll(includeSystemComponents: true));

        try
        {
            programs.AddRange(new UwpPackageService().Scan());
        }
        catch (Exception ex)
        {
            uwpError = ex.Message;
        }

        return programs;
    }
}
