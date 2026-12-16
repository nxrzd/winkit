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
            if (id.StartsWith(@"PCI\VEN_10DE&") || vendor.Contains("NVIDIA",StringComparison.OrdinalIgnoreCase)) return Plan.NvidiaGraphics;
            if (id.Length == 0 && vendor.Length == 0) return Plan.None;
        }
        if (cls.Equals("System",StringComparison.OrdinalIgnoreCase))
        {
            if (id.StartsWith(@"PCI\VEN_1022&") || id.StartsWith(@"ACPI\AMDI") || id.StartsWith(@"ACPI\AMD0")) return Plan.AmdChipset;
            if (id.StartsWith(@"PCI\VEN_8086&") || id.StartsWith(@"ACPI\INT") || id.StartsWith(@"ACPI\VEN_INT")) return Plan.IntelChipset;
        }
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
            ("display: NVIDIA by hardware ID", Category("Display", @"PCI\VEN_10DE&DEV_0001","") == Plan.NvidiaGraphics),
            ("display: NVIDIA by manufacturer", Category("Display", "", "NVIDIA") == Plan.NvidiaGraphics),
            ("display: other vendors are general", Category("Display", @"PCI\VEN_1414&DEV_5353","Microsoft") == Plan.General),
            ("display: unidentified is skipped", Category("Display", "", "") == Plan.None),
            ("chipset: AMD PCI", Category("System", @"PCI\VEN_1022&DEV_1234","") == Plan.AmdChipset),
            ("chipset: AMD ACPI AMDI", Category("System", @"ACPI\AMDI0030","") == Plan.AmdChipset),
            ("chipset: AMD ACPI AMD0", Category("system", @"acpi\amd0020","") == Plan.AmdChipset),
            ("chipset: Intel PCI", Category("System", @"PCI\VEN_8086&DEV_1234","") == Plan.IntelChipset),
            ("chipset: Intel ACPI", Category("System", @"ACPI\INTC1040","") == Plan.IntelChipset && Category("system", @"acpi\ven_int&dev_3400","") == Plan.IntelChipset),
            ("chipset: other System devices are skipped", Category("System", @"PCI\VEN_10EC&DEV_5227","Realtek") == Plan.None),
            ("chipset: Intel network is general, not chipset", Category("Net", @"PCI\VEN_8086&DEV_15F3","Intel") == Plan.General),
            ("firmware class is skipped", Category("Firmware", @"PCI\VEN_1022&DEV_1234","") == Plan.None),
            ("unknown class is skipped", Category("Printer", "", "") == Plan.None && Category("", "", "") == Plan.None),
            ("general: class match ignores case", Category("net","","") == Plan.General && Category("media","","") == Plan.General),
            ("allowed: Intel graphics needs its own opt-in", !Allowed(Plan.General, Plan.IntelGraphics,true,false,true,"GPU")),
            ("allowed: AMD chipset needs its own opt-in", !Allowed(Plan.AmdGraphics, Plan.AmdChipset,true,false,true,"GPIO")),
            ("allowed: NVIDIA graphics needs its own opt-in", !Allowed(Plan.General, Plan.NvidiaGraphics,true,false,true,"GPU") && Allowed(Plan.NvidiaGraphics, Plan.NvidiaGraphics,true,false,true,"GPU")),
            ("allowed: Intel chipset needs its own opt-in", !Allowed(Plan.All & ~Plan.IntelChipset, Plan.IntelChipset,true,false,true,"Serial IO") && Allowed(Plan.IntelChipset, Plan.IntelChipset,true,false,true,"Serial IO")),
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
        cases = [.. cases, .. Detection()];
        var failed = cases.Where(c => !c.Pass).Select(c => c.Name).ToList();
        foreach (var name in failed) Console.Error.WriteLine($"FAILED | {name}");
        if (failed.Count > 0) return 1;
        Console.WriteLine($"Selection tests passed ({cases.Length} cases)");
        return 0;
    }

    static Device Pci(string id, string cc, string name = "", string service = "", string cls = "") =>
        new(Hardware.Model(id), [id.Split('\\')[1], $@"PCI\CC_{cc}"], cls, name, service);

    // Hardware detection against device lists shaped like the ones Windows reports.
    static (string Name, bool Pass)[] Detection()
    {
        const string intelCpu = "13th Gen Intel(R) Core(TM) i7-13700H", ryzen = "AMD Ryzen 5 5600X 6-Core Processor";
        var hybrid = Hardware.Analyze([
            Pci(@"PCI\VEN_8086&DEV_A7A0&SUBSYS_3E341043&REV_04\3&11583659&0&10","030000","Intel(R) Iris(R) Xe Graphics","igfxn","Display"),
            Pci(@"PCI\VEN_10DE&DEV_28E0&SUBSYS_3E341043&REV_A1\4&1A2B3C4D&0&0008","030200","NVIDIA GeForce RTX 4060 Laptop GPU","nvlddmkm","Display"),
            Pci(@"PCI\VEN_8086&DEV_51EF&SUBSYS_3E341043&REV_01\3&11583659&0&A0","028000","Intel(R) Wi-Fi 6E AX211","Netwtw14","Net"),
            Pci(@"PCI\VEN_8086&DEV_A706&SUBSYS_3E341043&REV_02\3&11583659&0&00","060000","PCI standard host CPU bridge")
        ], "GenuineIntel", intelCpu);
        var desktop = Hardware.Analyze([
            Pci(@"PCI\VEN_1002&DEV_73FF&SUBSYS_E4491DA2&REV_C7\6&2C8F0A1&0&00000019","030000","AMD Radeon RX 6600","amdwddmg","Display"),
            Pci(@"PCI\VEN_1022&DEV_1480&SUBSYS_14801022&REV_00\3&11583659&0&00","060000","PCI standard host CPU bridge")
        ], "AuthenticAMD", ryzen);
        // A clean install: the adapter is found by PCI class code alone and runs on the basic display driver.
        var bare = Hardware.Analyze([
            Pci(@"PCI\VEN_1002&DEV_15BF&SUBSYS_50EE17AA&REV_C1\4&2F5A1B3&0&0041","030000","Microsoft Basic Display Adapter","BasicDisplay","Display")
        ], "AuthenticAMD", "AMD Ryzen 7 7840HS w/ Radeon 780M Graphics");
        var apu = Hardware.Analyze([
            Pci(@"PCI\VEN_1002&DEV_15BF&SUBSYS_50EE17AA&REV_C1\4&2F5A1B3&0&0041","030000","AMD Radeon(TM) 780M Graphics","amdwddmg","Display"),
            Pci(@"PCI\VEN_1002&DEV_7480&SUBSYS_50EE17AA&REV_C7\6&1B2C3D4&0&00000009","038000","AMD Radeon(TM) RX 7600S","amdwddmg","Display")
        ], "AuthenticAMD", "AMD Ryzen 7 7840HS w/ Radeon 780M Graphics");
        var arc = Hardware.Analyze([
            Pci(@"PCI\VEN_8086&DEV_56A0&SUBSYS_10208086&REV_08\6&ABCDEF&0&00000008","030000"),
            Pci(@"PCI\VEN_1002&DEV_164E&SUBSYS_88771043&REV_C5\4&1234&0&0041","030000","AMD Radeon(TM) Graphics","amdwddmg","Display")
        ], "AuthenticAMD", "AMD Ryzen 7 7700 8-Core Processor");
        var radeonOnIntel = Hardware.Analyze([Pci(@"PCI\VEN_1002&DEV_73DF&SUBSYS_1&REV_C1\1","030000")], "GenuineIntel", intelCpu);
        var vm = Hardware.Analyze([Pci(@"PCI\VEN_1414&DEV_5353&SUBSYS_00000000&REV_00\3&267A616A&0&40","030000","Microsoft Hyper-V Video","HyperVideo","Display")], "GenuineIntel", "Intel(R) Xeon(R) Platinum 8370C");
        var empty = Hardware.Analyze([], "", "");
        var none = new Dictionary<string,string> { ["SystemManufacturer"] = "ASUSTeK COMPUTER INC.", ["SystemProductName"] = "ROG Strix G16" };
        string report = Hardware.Report(hybrid, "0.0.0", "10.0.26100.1 24H2", none);
        const Plan basics = Plan.Software | Plan.General;
        return
        [
            ("detect: instance suffix is removed", Hardware.Model(@"pci\ven_8086&dev_a7a0&subsys_1&rev_04\3&11583659&0&10") == @"PCI\VEN_8086&DEV_A7A0&SUBSYS_1&REV_04"),
            ("detect: platform from CPU vendor", Hardware.Platform("GenuineIntel") == "intel" && Hardware.Platform("AuthenticAMD") == "amd" && Hardware.Platform("") == ""),
            ("detect: hybrid laptop finds both adapters", hybrid.Gpus.Count == 2 && hybrid.Platform == "intel"),
            ("detect: Intel integrated", hybrid.Gpus[0] is { Vendor: "intel", Kind: GpuKind.Integrated, BasicDriver: false }),
            ("detect: NVIDIA 3D controller is discrete", hybrid.Gpus[1] is { Vendor: "nvidia", Kind: GpuKind.Discrete, Name: "NVIDIA GeForce RTX 4060 Laptop GPU" }),
            ("detect: network and bridge devices are not graphics", hybrid.Devices.Count == 4),
            ("detect: Radeon RX is discrete", desktop.Gpus.Single() is { Vendor: "amd", Kind: GpuKind.Discrete } && desktop.Platform == "amd"),
            ("detect: adapter without a vendor driver", bare.Gpus.Single() is { Vendor: "amd", Kind: GpuKind.Integrated, BasicDriver: true, Name: "AMD Radeon graphics" }),
            ("detect: basic driver is described", Hardware.Describe(bare.Gpus[0]) == "AMD Radeon graphics (integrated, no vendor driver installed)"),
            ("detect: AMD integrated plus discrete", apu.Gpus.Count == 2 && apu.Gpus[0].Kind == GpuKind.Integrated && apu.Gpus[1].Kind == GpuKind.Discrete),
            ("detect: Intel Arc card is discrete without a driver", arc.Gpus[0] is { Vendor: "intel", Kind: GpuKind.Discrete, BasicDriver: true }),
            ("detect: Radeon Graphics is integrated", arc.Gpus[1].Kind == GpuKind.Integrated),
            ("detect: Radeon on an Intel platform is discrete", radeonOnIntel.Gpus.Single().Kind == GpuKind.Discrete),
            ("detect: virtual adapter is not a known vendor", vm.Gpus.Single() is { Vendor: "other", Kind: GpuKind.Unknown }),
            ("plan: hybrid on unlisted hardware", Hardware.Recommended(hybrid,"") == (basics | Plan.IntelGraphics | Plan.NvidiaGraphics | Plan.IntelChipset)),
            ("plan: AMD desktop on unlisted hardware", Hardware.Recommended(desktop,"") == (basics | Plan.AmdGraphics | Plan.AmdChipset)),
            ("plan: Arc card with Radeon integrated", Hardware.Recommended(arc,"") == (basics | Plan.IntelGraphics | Plan.AmdGraphics | Plan.AmdChipset)),
            ("plan: OEM machines leave chipset to the manufacturer pass", Hardware.Recommended(hybrid,"dell") == (basics | Plan.IntelGraphics | Plan.NvidiaGraphics)),
            ("plan: nothing recognised keeps every graphics group", Hardware.Recommended(empty,"") == (basics | Plan.IntelGraphics | Plan.AmdGraphics | Plan.NvidiaGraphics)
                && Hardware.Recommended(vm,"") == (basics | Plan.IntelGraphics | Plan.AmdGraphics | Plan.NvidiaGraphics | Plan.IntelChipset)),
            ("plan: every group fits in the mask", Enum.GetValues<Plan>().Where(p => p is not (Plan.None or Plan.All)).Aggregate(Plan.None,(a,b) => a | b) == Plan.All),
            ("report: is valid JSON with the detected adapters", System.Text.Json.JsonDocument.Parse(report).RootElement.GetProperty("graphics").GetArrayLength() == 2),
            ("report: carries no instance IDs", !report.Contains("11583659") && !report.Contains("1A2B3C4D")),
            ("report: unlisted manufacturer has no OEM pass", System.Text.Json.JsonDocument.Parse(report).RootElement.GetProperty("oemPass").GetString() == ""),
            ("summary: lists processor, platform and adapters", Hardware.Summary(hybrid).Count() == 4 && Hardware.Summary(empty).Last() == "Graphics: no PCI display adapter found"),
        ];
    }
}
