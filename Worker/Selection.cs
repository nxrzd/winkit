internal static class Selection
{
    static readonly HashSet<string> Classes = new(StringComparer.OrdinalIgnoreCase)
        { "Net", "Bluetooth", "MEDIA", "Display", "Mouse", "Keyboard", "Camera", "AudioEndpoint", "HIDClass" };

    public static bool Allowed(string mode, bool driver, string cls, bool optional,
        bool interactive, bool accepted, string title)
    {
        if (interactive || !accepted || title.Contains("firmware", StringComparison.OrdinalIgnoreCase)
            || title.Contains("BIOS", StringComparison.OrdinalIgnoreCase)) return false;
        if (driver) return (mode is "both" or "drivers" or "scan") && Classes.Contains(cls);
        return (mode is "both" or "software" or "scan") && !optional;
    }

    internal static int Test()
    {
        if (!Allowed("software",false,"",false,false,true,"KB") ||
            Allowed("software",true,"Net",false,false,true,"NIC") ||
            Allowed("drivers",false,"",false,false,true,"KB") ||
            Allowed("both",false,"",true,false,true,"Preview") ||
            Allowed("both",false,"",false,true,true,"Prompt") ||
            Allowed("both",false,"",false,false,false,"EULA") ||
            Allowed("drivers",true,"Firmware",false,false,true,"EFI") ||
            Allowed("drivers",true,"Net",true,false,true,"Firmware") ||
            !Allowed("drivers",true,"net",true,false,true,"NIC")) return 1;
        Console.WriteLine("Selection tests passed");
        return 0;
    }
}
