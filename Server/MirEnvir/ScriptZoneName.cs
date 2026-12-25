namespace Server.MirEnvir;

public static class ScriptZoneName
{
    public const string DefaultName = "雄哥引擎";
    private static readonly object SaveLock = new();
    private static string ConfigFile => Path.Combine(Settings.ConfigPath, "ScriptVariableValues.ini");

    public static string ReadSaved(bool createIfMissing = false)
    {
        lock (SaveLock)
        {
            if (createIfMissing && !File.Exists(ConfigFile))
                Save(DefaultName);

            string name = new InIReader(ConfigFile).ReadString("Script", "ServerName", DefaultName, false).Trim();
            return name.Length == 0 ? DefaultName : name;
        }
    }

    public static void Save(string name)
    {
        name = name.Trim();
        if (name.Contains('=') || name.Any(char.IsControl))
            throw new InvalidOperationException("区服名不能包含等号或控制字符。");

        lock (SaveLock)
        {
            var file = new InIReader(ConfigFile);
            file.WriteBatch(() => file.Write("Script", "ServerName", name.Length == 0 ? DefaultName : name));
        }
    }
}
