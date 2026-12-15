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
        // Each case is named, so a failing build says which rule regressed.
        var cases = new (string Name, bool Pass)[]
        {
            ("vendor: Dell", Hardware.Vendor("Dell Inc.") == "dell"),
            ("vendor: Hewlett-Packard", Hardware.Vendor("Hewlett-Packard") == "hp"),
            ("vendor: HP", Hardware.Vendor("HP") == "hp"),
            ("vendor: HP Inc. padded", Hardware.Vendor("  HP Inc. ") == "hp"),
            ("vendor: Lenovo", Hardware.Vendor("LENOVO") == "lenovo"),
            ("vendor: VMware unsupported", Hardware.Vendor("VMware") == ""),
            ("vendor: prefix must be a whole word", Hardware.Vendor("HPE") == "" && Hardware.Vendor("Dellwood") == ""),
            ("vendor: empty", Hardware.Vendor("") == ""),
            ("display: Intel by hardware ID", Category("Display", @"PCI\VEN_8086&DEV_1234","") == Plan.IntelGraphics),
            ("display: Intel by lower-case ID and class", Category("display", @"pci\ven_8086&dev_1234","") == Plan.IntelGraphics),
            ("display: Intel by manufacturer", Category("Display", "", "Intel Corporation") == Plan.IntelGraphics),
            ("display: AMD by hardware ID", Category("Display", @"PCI\VEN_1002&DEV_1234","") == Plan.AmdGraphics),
            ("display: AMD by manufacturer", Category("Display", "", "Advanced Micro Devices, Inc.") == Plan.AmdGraphics),
            ("display: NVIDIA is general", Category("Display", @"PCI\VEN_10DE&DEV_0001","") == Plan.General),
            ("display: NVIDIA by manufacturer is general", Category("Display", "", "NVIDIA") == Plan.General),
            ("display: unidentified is skipped", Category("Display", "", "") == Plan.None),
            ("chipset: AMD PCI", Category("System", @"PCI\VEN_1022&DEV_1234","") == Plan.AmdChipset),
            ("chipset: AMD ACPI AMDI", Category("System", @"ACPI\AMDI0030","") == Plan.AmdChipset),
            ("chipset: AMD ACPI AMD0", Category("system", @"acpi\amd0020","") == Plan.AmdChipset),
            ("chipset: Intel System is skipped", Category("System", @"PCI\VEN_8086&DEV_1234","") == Plan.None),
            ("firmware class is skipped", Category("Firmware", @"PCI\VEN_1022&DEV_1234","") == Plan.None),
            ("unknown class is skipped", Category("Printer", "", "") == Plan.None && Category("", "", "") == Plan.None),
            ("general: class match ignores case", Category("net","","") == Plan.General && Category("media","","") == Plan.General),
            ("allowed: Intel graphics needs its own opt-in", !Allowed(Plan.General, Plan.IntelGraphics,true,false,true,"GPU")),
            ("allowed: AMD chipset needs its own opt-in", !Allowed(Plan.AmdGraphics, Plan.AmdChipset,true,false,true,"GPIO")),
            ("allowed: optional software is skipped", !Allowed(Plan.All,Plan.Software,true,false,true,"Preview")),
            ("allowed: interactive is skipped", !Allowed(Plan.All,Plan.Software,false,true,true,"Prompt")),
            ("allowed: unaccepted EULA is skipped", !Allowed(Plan.All,Plan.Software,false,false,false,"EULA")),
            ("allowed: firmware title is skipped", !Allowed(Plan.All,Plan.General,true,false,true,"Vendor - Firmware - 1.2")),
            ("allowed: BIOS title is skipped", !Allowed(Plan.All,Plan.General,true,false,true,"Lenovo System bios Update")),
            ("allowed: uncategorized is never installed", !Allowed(Plan.All,Plan.None,false,false,true,"Unknown")),
            ("allowed: nothing selected", !Allowed(Plan.None,Plan.Software,false,false,true,"KB")),
            ("allowed: required software", Allowed(Plan.Software,Plan.Software,false,false,true,"KB")),
            ("allowed: optional driver when opted in", Allowed(Plan.General,Category("net","",""),true,false,true,"NIC")),
            ("allowed: software excluded from driver-only plan", !Allowed(Plan.All & ~Plan.Software,Plan.Software,false,false,true,"KB")),
        };
        var failed = cases.Where(c => !c.Pass).Select(c => c.Name).ToList();
        foreach (var name in failed) Console.Error.WriteLine($"FAILED | {name}");
        if (failed.Count > 0) return 1;
        Console.WriteLine($"Selection tests passed ({cases.Length} cases)");
        return 0;
    }
}
