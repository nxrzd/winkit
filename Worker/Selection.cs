using WinKit;

internal static class Selection
{
    static readonly HashSet<string> Classes = new(StringComparer.OrdinalIgnoreCase)
        { "Net", "Bluetooth", "MEDIA", "Display", "Mouse", "Keyboard", "Camera", "AudioEndpoint", "HIDClass" };

    internal static Plan Category(string cls, string hardware, string vendor)
    {
        string id = hardware.ToUpperInvariant();
        bool display = cls.Equals("Display",StringComparison.OrdinalIgnoreCase);
        if (display)
        {
            if (id.StartsWith(@"PCI\VEN_8086&") || vendor.Contains("Intel",StringComparison.OrdinalIgnoreCase)) return Plan.IntelGraphics;
            if (id.StartsWith(@"PCI\VEN_1002&") || vendor.Contains("Advanced Micro Devices",StringComparison.OrdinalIgnoreCase)
                || vendor.Contains("AMD",StringComparison.OrdinalIgnoreCase)) return Plan.AmdGraphics;
            if (id.Length == 0 && vendor.Length == 0) return Plan.None;
        }
        if (cls.Equals("System",StringComparison.OrdinalIgnoreCase) &&
            (id.StartsWith(@"PCI\VEN_1022&") || id.StartsWith(@"ACPI\AMDI") || id.StartsWith(@"ACPI\AMD0")))
            return Plan.AmdChipset;
        return Classes.Contains(cls) ? Plan.General : Plan.None;
    }

    public static bool Allowed(Plan selection, Plan category, bool optional, bool interactive, bool accepted, string title)
    {
        return (selection & category) != 0 && (category != Plan.Software || !optional) && !interactive && accepted
            && !title.Contains("firmware",StringComparison.OrdinalIgnoreCase)
            && !title.Contains("BIOS",StringComparison.OrdinalIgnoreCase);
    }

    internal static int Test()
    {
        if (Hardware.Vendor("Dell Inc.") != "dell" || Hardware.Vendor("Hewlett-Packard") != "hp" ||
            Hardware.Vendor("HP") != "hp" || Hardware.Vendor("LENOVO") != "lenovo" || Hardware.Vendor("VMware") != "" ||
            Category("Display", @"PCI\VEN_8086&DEV_1234","") != Plan.IntelGraphics ||
            Category("Display", @"PCI\VEN_1002&DEV_1234","") != Plan.AmdGraphics ||
            Category("Display", "", "Advanced Micro Devices, Inc.") != Plan.AmdGraphics ||
            Category("Display", @"PCI\VEN_10DE&DEV_0001","") != Plan.General ||
            Category("System", @"PCI\VEN_1022&DEV_1234","") != Plan.AmdChipset ||
            Category("System", @"ACPI\AMDI0030","") != Plan.AmdChipset ||
            Category("System", @"PCI\VEN_8086&DEV_1234","") != Plan.None ||
            Category("Firmware", @"PCI\VEN_1022&DEV_1234","") != Plan.None ||
            Allowed(Plan.General, Plan.IntelGraphics,true,false,true,"GPU") ||
            Allowed(Plan.AmdGraphics, Plan.AmdChipset,true,false,true,"GPIO") ||
            Allowed(Plan.All,Plan.Software,true,false,true,"Preview") ||
            Allowed(Plan.All,Plan.Software,false,true,true,"Prompt") ||
            Allowed(Plan.All,Plan.Software,false,false,false,"EULA") ||
            Allowed(Plan.All,Plan.General,true,false,true,"Firmware") ||
            !Allowed(Plan.Software,Plan.Software,false,false,true,"KB") ||
            !Allowed(Plan.General,Category("net","",""),true,false,true,"NIC")) return 1;
        Console.WriteLine("Selection tests passed");
        return 0;
    }
}
