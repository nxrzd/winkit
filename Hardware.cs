using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinKit;

[Flags]
internal enum Plan { None=0, Software=1, General=2, IntelGraphics=4, AmdGraphics=8, AmdChipset=16, NvidiaGraphics=32, IntelChipset=64, All=127 }

internal enum GpuKind { Unknown, Integrated, Discrete }

// A present device. Id carries no instance suffix, so it names a hardware model and never one specific unit.
internal sealed record Device(string Id, string[] Ids, string Class, string Name, string Service);
internal sealed record Gpu(string Vendor, string Name, GpuKind Kind, string Id, bool BasicDriver);
internal sealed record Machine(string Cpu, string Platform, IReadOnlyList<Gpu> Gpus, IReadOnlyList<Device> Devices);

internal static class Hardware
{
    const StringComparison Loose = StringComparison.OrdinalIgnoreCase;
    const string Bios = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";

    public static string Vendor(string name)
    {
        var n = name.Trim().ToUpperInvariant();
        if (n == "DELL" || n.StartsWith("DELL ")) return "dell";
        if (n == "HP" || n.StartsWith("HP ") || n.StartsWith("HEWLETT-PACKARD")) return "hp";
        if (n == "LENOVO" || n.StartsWith("LENOVO ")) return "lenovo";
        return "";
    }

    public static string Current => Vendor(Registry.GetValue(Bios,"SystemManufacturer","")?.ToString() ?? "");

    public static string? DellTool => new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
        .Select(folder => Path.Combine(Environment.GetFolderPath(folder), @"Dell\CommandUpdate\dcu-cli.exe"))
        .FirstOrDefault(File.Exists);

    // ---- Classification. Pure functions, covered by the worker's offline tests. ----

    // PCI\VEN_8086&DEV_A7A0&SUBSYS_...&REV_04\3&11583659&0&10 -> PCI\VEN_8086&DEV_A7A0&SUBSYS_...&REV_04.
    // The dropped suffix is derived from the slot or, on some devices, from a serial number or MAC address.
    public static string Model(string instance)
    {
        int first = instance.IndexOf('\\');
        int second = first < 0 ? -1 : instance.IndexOf('\\', first + 1);
        return (second < 0 ? instance : instance[..second]).ToUpperInvariant();
    }

    static string PciVendor(string id)
    {
        var m = Regex.Match(id, @"^PCI\\VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : "";
    }

    static int PciDevice(string id)
    {
        var m = Regex.Match(id, @"&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        return m.Success ? Convert.ToInt32(m.Groups[1].Value, 16) : -1;
    }

    // The CPU vendor decides which chipset driver family applies on every current x64 platform.
    public static string Platform(string cpuVendor) =>
        cpuVendor.Contains("Intel", Loose) ? "intel" : cpuVendor.Contains("AMD", Loose) ? "amd" : "";

    // PCI base class 03 is a display controller. This also finds adapters that have no driver yet.
    public static bool IsDisplay(Device d) => d.Id.StartsWith(@"PCI\", Loose)
        && (d.Class.Equals("Display", Loose) || d.Ids.Any(id => id.Contains("CC_03", Loose)));

    static bool IntelDiscrete(int device, string name) =>
        device is (>= 0x4905 and <= 0x4909) or (>= 0x5690 and <= 0x56CF) or (>= 0xE200 and <= 0xE2FF)
        || Regex.IsMatch(name, @"Arc(\(TM\))?\s+(Pro\s+)?[AB]\d{3}", RegexOptions.IgnoreCase);

    static GpuKind AmdKind(string name, string platform, string cpu, int amdGpus)
    {
        if (platform == "intel") return GpuKind.Discrete;
        string n = name.Replace("(TM)", "", Loose).Replace("(R)", "", Loose).Trim();
        // Integrated Radeon names end in "Graphics" or use a three-digit M or four-digit S model number.
        if (n.EndsWith("Graphics", Loose) || Regex.IsMatch(n, @"\b\d{3}M\b|\b80[456]0S\b", RegexOptions.IgnoreCase)) return GpuKind.Integrated;
        if (n.Contains("Radeon", Loose) || n.Contains("FirePro", Loose)) return GpuKind.Discrete;
        // No vendor driver yet, so there is no model name. A lone Radeon beside a CPU sold with Radeon graphics is the integrated one.
        return amdGpus == 1 && cpu.Contains("Radeon", Loose) ? GpuKind.Integrated : GpuKind.Unknown;
    }

    static Gpu Classify(Device d, string platform, string cpu, int amdGpus)
    {
        string vendor = PciVendor(d.Id) switch { "8086" => "intel", "1002" => "amd", "10DE" => "nvidia", _ => "other" };
        bool basic = d.Service.Length == 0 || d.Service.Equals("BasicDisplay", Loose);
        var kind = vendor switch
        {
            "nvidia" => GpuKind.Discrete,
            "intel" => IntelDiscrete(PciDevice(d.Id), d.Name) ? GpuKind.Discrete : GpuKind.Integrated,
            "amd" => AmdKind(basic ? "" : d.Name, platform, cpu, amdGpus),
            _ => GpuKind.Unknown
        };
        string label = vendor switch { "intel" => "Intel graphics", "amd" => "AMD Radeon graphics", "nvidia" => "NVIDIA graphics", _ => "Display adapter" };
        return new Gpu(vendor, basic || d.Name.Length == 0 ? label : d.Name, kind, d.Id, basic);
    }

    public static Machine Analyze(IEnumerable<Device> devices, string cpuVendor, string cpuName)
    {
        var list = devices.DistinctBy(d => d.Id).ToList();
        string platform = Platform(cpuVendor), cpu = Regex.Replace(cpuName.Trim(), @"\s+", " ");
        var displays = list.Where(IsDisplay).ToList();
        int amd = displays.Count(d => PciVendor(d.Id) == "1002");
        return new Machine(cpu, platform, displays.Select(d => Classify(d, platform, cpu, amd)).ToList(), list);
    }

    // The Windows Update groups that fit this machine. oem is "dell", "hp", "lenovo" or "" for everything else.
    public static Plan Recommended(Machine m, string oem)
    {
        var plan = Plan.Software | Plan.General;
        // Nothing recognisable was found, for example on a virtual machine. Leave every graphics group eligible.
        if (!m.Gpus.Any(g => g.Vendor != "other")) plan |= Plan.IntelGraphics | Plan.AmdGraphics | Plan.NvidiaGraphics;
        foreach (var g in m.Gpus)
            plan |= g.Vendor switch { "intel" => Plan.IntelGraphics, "amd" => Plan.AmdGraphics, "nvidia" => Plan.NvidiaGraphics, _ => Plan.None };
        // Dell, HP and Lenovo have their own driver pass for the chipset. Other machines rely on Windows Update for it.
        if (oem.Length == 0) plan |= m.Platform switch { "intel" => Plan.IntelChipset, "amd" => Plan.AmdChipset, _ => Plan.None };
        return plan;
    }

    public static string Describe(Gpu g)
    {
        string kind = g.Kind switch { GpuKind.Integrated => "integrated", GpuKind.Discrete => "discrete", _ => "" };
        string driver = g.BasicDriver ? "no vendor driver installed" : "";
        string detail = string.Join(", ", new[] { kind, driver }.Where(s => s.Length > 0));
        return detail.Length > 0 ? $"{g.Name} ({detail})" : g.Name;
    }

    public static IEnumerable<string> Summary(Machine m)
    {
        yield return "Processor: " + (m.Cpu.Length > 0 ? m.Cpu : "not identified");
        yield return "Chipset platform: " + (m.Platform switch { "intel" => "Intel", "amd" => "AMD", _ => "not identified" });
        if (m.Gpus.Count == 0) yield return "Graphics: no PCI display adapter found";
        foreach (var g in m.Gpus) yield return "Graphics: " + Describe(g);
    }

    static bool Generic(string id) => new[] { @"ACPI\PNP", @"ACPI\ACPI", @"ACPI\GENUINEINTEL", @"ACPI\AUTHENTICAMD", @"ACPI\THERMALZONE", @"ACPI\FIXEDBUTTON", @"ACPI_HAL\" }
        .Any(prefix => id.StartsWith(prefix, Loose));

    // The anonymous hardware report. It holds model-level facts only: no computer or user name, serial number,
    // UUID, MAC or IP address, and no device instance IDs.
    public static string Report(Machine m, string version, string windows, IReadOnlyDictionary<string,string> system)
    {
        var data = new
        {
            schema = 1,
            winkit = version,
            windows,
            system,
            oemPass = Vendor(system.GetValueOrDefault("SystemManufacturer", "")),
            processor = m.Cpu,
            platform = m.Platform,
            recommendedPlan = Recommended(m, Vendor(system.GetValueOrDefault("SystemManufacturer", ""))).ToString(),
            graphics = m.Gpus.Select(g => new { vendor = g.Vendor, name = g.Name, kind = g.Kind.ToString().ToLowerInvariant(), id = g.Id, basicDriver = g.BasicDriver }),
            devices = m.Devices.Where(d => !Generic(d.Id)).OrderBy(d => d.Id, StringComparer.Ordinal)
                .Select(d => new { id = d.Id, @class = d.Class, name = d.Name, service = d.Service })
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
    }

    // ---- Collection. Windows only. ----

    static readonly string[] SystemFields = ["SystemManufacturer", "SystemProductName", "SystemVersion", "SystemFamily", "SystemSKU",
        "BaseBoardManufacturer", "BaseBoardProduct", "BIOSVendor", "BIOSVersion", "BIOSReleaseDate"];

    public static IReadOnlyDictionary<string,string> SystemInfo() =>
        SystemFields.ToDictionary(f => f, f => Registry.GetValue(Bios, f, "")?.ToString()?.Trim() ?? "");

    public static string WindowsVersion()
    {
        const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var v = Environment.OSVersion.Version;
        return $"{v.Major}.{v.Minor}.{v.Build}.{Registry.GetValue(key, "UBR", 0)} {Registry.GetValue(key, "DisplayVersion", "")}".Trim();
    }

    public static string Report(Machine m, string version) => Report(m, version, WindowsVersion(), SystemInfo());

    public static Machine Detect()
    {
        const string cpu = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
        return Analyze(Present("PCI").Concat(Present("ACPI")),
            Registry.GetValue(cpu, "VendorIdentifier", "")?.ToString() ?? "",
            Registry.GetValue(cpu, "ProcessorNameString", "")?.ToString() ?? "");
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint length, uint flags);

    // Instance IDs of the devices of one enumerator that are present right now. Device Manager's hidden,
    // disconnected entries are left out.
    static List<Device> Present(string enumerator)
    {
        const uint flags = 0x1 | 0x100;     // CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT
        const int bufferSmall = 0x1A;       // CR_BUFFER_SMALL: a device arrived between the two calls
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (CM_Get_Device_ID_List_SizeW(out uint length, enumerator, flags) != 0 || length <= 1) break;
            var buffer = new char[length];
            int result = CM_Get_Device_ID_ListW(enumerator, buffer, length, flags);
            if (result == bufferSmall) continue;
            if (result != 0) break;
            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(Read).ToList();
        }
        return [];
    }

    static readonly Dictionary<string,string> ClassNames = new(StringComparer.OrdinalIgnoreCase);
    static string ClassName(string guid)
    {
        if (guid.Length == 0) return "";
        if (ClassNames.TryGetValue(guid, out var known)) return known;
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + guid);
        return ClassNames[guid] = key?.GetValue("Class") as string ?? "";
    }

    static Device Read(string instance)
    {
        string[] ids = [];
        string cls = "", name = "", service = "";
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instance);
            if (key != null)
            {
                ids = [.. (key.GetValue("HardwareID") as string[]) ?? [], .. (key.GetValue("CompatibleIDs") as string[]) ?? []];
                // Current Windows stores only the class GUID on the device. The class key holds its name.
                cls = (key.GetValue("Class") as string) ?? ClassName((key.GetValue("ClassGUID") as string) ?? "");
                // "@oem12.inf,%device%;NVIDIA GeForce RTX 3060" -> the readable part.
                string description = key.GetValue("DeviceDesc") as string ?? "";
                name = description[(description.LastIndexOf(';') + 1)..].Trim();
                service = key.GetValue("Service") as string ?? "";
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return new Device(Model(instance), ids, cls, name, service);
    }
}
