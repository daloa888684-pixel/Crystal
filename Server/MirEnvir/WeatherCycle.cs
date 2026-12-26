namespace Server.MirEnvir;

/// <summary>仅控制全服时钟和固定白昼图的免蜡。地图原值和装备光源不写回。</summary>
public sealed class WeatherCycle
{
    public const string FileName = "WeatherCycle.ini";
    public static WeatherCycle Current { get; private set; } = new();
    public bool UseSchedule { get; private init; }
    public bool ForbidAlwaysDay { get; private init; }
    public static readonly string[] Captions = ["日出", "白天", "傍晚", "黑夜"];
    private readonly LightSetting[] _hours = new LightSetting[24];
    public LightSetting this[int hour] => _hours[hour];

    public static string Key(int hour) => $"Hour{hour:D2}";
    public static LightSetting DefaultAt(int hour) => hour switch
    {
        >= 4 and < 7 => LightSetting.Dawn,
        >= 7 and < 17 => LightSetting.Day,
        >= 17 and < 20 => LightSetting.Evening,
        _ => LightSetting.Night
    };

    public static WeatherCycle Read(Func<string, string, string, string> read)
    {
        bool Flag(string key) => read("Cycle", key, "0").Trim().ToUpperInvariant() switch
        {
            "1" or "TRUE" => true, "0" or "FALSE" => false,
            _ => throw new FormatException($"[Cycle] {key} 请填 1 或 0。")
        };
        var table = new WeatherCycle { UseSchedule = Flag("UseSchedule"), ForbidAlwaysDay = Flag("ForbidAlwaysDay") };
        for (int i = 0; i < 24; i++)
        {
            string raw = read("Hours", Key(i), Captions[(int)DefaultAt(i) - 1]).Trim();
            int index = Array.IndexOf(Captions, raw);
            if (index < 0) throw new FormatException($"[Hours] {Key(i)} 应填日出、白天、傍晚或黑夜。");
            table._hours[i] = (LightSetting)(index + 1);
        }
        return table;
    }

    public static void Load()
    {
        try
        {
            var ini = new InIReader(Path.Combine(Settings.ConfigPath, FileName));
            Current = Read((s, k, fallback) => ini.ReadString(s, k, fallback, false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            MessageQueue.Instance.Enqueue($"昼夜设置读取失败，保留原规则。{ex.Message}");
        }
    }

    public LightSetting At(DateTime utc)
    {
        if (UseSchedule) return _hours[utc.ToLocalTime().Hour];
        // 原服时钟为 UTC，每天循环两次。
        int hour = utc.Hour * 2 % 24;
        return hour switch
        {
            6 or 7 => LightSetting.Dawn,
            >= 8 and <= 15 => LightSetting.Day,
            16 or 17 => LightSetting.Evening,
            _ => LightSetting.Night
        };
    }

    public LightSetting MapLight(LightSetting value) =>
        ForbidAlwaysDay && value == LightSetting.Day ? LightSetting.Normal : value;
}
