/// <summary>两端只交换一个目录名。即使服务端运行在 Linux，也按 Windows 客户端的文件名规则校验。</summary>
public static class InterfaceSetName
{
    public const string BuiltIn = "自带";
    public const int MaximumLength = 255;

    public static bool Valid(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaximumLength || name != name.Trim() ||
            name.EndsWith('.') || name.Any(c => char.IsControl(c) || "<>:\"/\\|?*~\uFFFD".Contains(c))) return false;
        string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return false;
        return !(device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) &&
            "0123456789¹²³".Contains(device[3]));
    }
}
