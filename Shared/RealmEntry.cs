/// <summary>A launcher's local realm entry. Resource names are identifiers, never directory paths.</summary>
public sealed record RealmEntry(string Name, string Host, int Port, string Version = "", string Skin = "")
{
    public const string FileName = "区列表.txt";
    public int Line { get; init; }

    public static bool ValidVersion(string id) => id is { Length: > 0 and <= 48 } &&
        char.IsAsciiLetterOrDigit(id[0]) && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_') &&
        !DeviceName(id);

    public static bool ValidSkin(string name) => name is { Length: > 0 and <= 120 } && name == name.Trim() &&
        !name.EndsWith('.') && !name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c)) && !DeviceName(name);

    private static bool DeviceName(string name)
    {
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
            "123456789¹²³".Contains(stem[3]);
    }

    public static bool TryParse(string line, out RealmEntry realm)
    {
        realm = null;
        string[] fields = line.Split('|', StringSplitOptions.TrimEntries);
        if (fields.Length is < 3 or > 5 || fields[0].Length is 0 or > 60 || fields[0].Any(char.IsControl) ||
            fields[1].Length is 0 or > 253 || Uri.CheckHostName(fields[1]) == UriHostNameType.Unknown ||
            !ushort.TryParse(fields[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ushort port) ||
            port == 0) return false;
        string version = fields.Length > 3 ? fields[3] : "";
        string skin = fields.Length > 4 ? fields[4] : "";
        if (version.Length > 0 && !ValidVersion(version) || skin.Length > 0 && !ValidSkin(skin)) return false;
        realm = new(fields[0], fields[1], port, version, skin);
        return true;
    }

    public string ToLine() => FormattableString.Invariant($"{Name}|{Host}|{Port}|{Version}|{Skin}");
}