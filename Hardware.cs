using Microsoft.Win32;

namespace WinKit;

[Flags]
internal enum Plan { None=0, Software=1, General=2, IntelGraphics=4, AmdGraphics=8, AmdChipset=16, All=31 }

internal static class Hardware
{
    public static string Vendor(string name)
    {
        var n = name.Trim().ToUpperInvariant();
        if (n == "DELL" || n.StartsWith("DELL ")) return "dell";
        if (n == "HP" || n.StartsWith("HP ") || n.StartsWith("HEWLETT-PACKARD")) return "hp";
        if (n == "LENOVO" || n.StartsWith("LENOVO ")) return "lenovo";
        return "";
    }

    public static string Current => Vendor(Registry.GetValue(
        @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","SystemManufacturer","")?.ToString() ?? "");

    public static string? DellTool => new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
        .Select(folder => Path.Combine(Environment.GetFolderPath(folder), @"Dell\CommandUpdate\dcu-cli.exe"))
        .FirstOrDefault(File.Exists);
}
