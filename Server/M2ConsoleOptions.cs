using System.Collections.Concurrent;

namespace Server;

/// <summary>分类窗独立于原有日志，不把任意脚本文字、命令实参、账号、IP 或错误消息带入。</summary>
public sealed record M2ConsoleOptions(int Mode = 0, int Seconds = 300, int Factor = 1,
    bool Gm = false, bool Speed = false, bool Login = false, bool Errors = false)
{
    public enum Category { Gm, Speed, Login, Error }
    public readonly record struct Line(Category Group, string Message);
    private static readonly ConcurrentQueue<Line> Entries = new();
    private static M2ConsoleOptions _current = new();
    public static M2ConsoleOptions Current => Volatile.Read(ref _current);
    public static bool Take(out Line line) => Entries.TryDequeue(out line);
    public int Interval => Mode == 1 ? Seconds : 300;

    public static void Load()
    {
        var reader = new InIReader(Path.Combine(Settings.ConfigPath, "GoodsSystem.ini"));
        int Get(string key, int fallback, int min, int max)
        {
            int value = reader.ReadInt32("OnlineNotice", key, fallback, false);
            return value >= min && value <= max ? value : fallback;
        }
        bool Flag(string key) => reader.ReadBoolean("Console", key, false, false);
        var next = new M2ConsoleOptions(Get("Mode", 0, 0, 2), Get("Seconds", 300, 1, 86400),
            Get("Factor", 1, 1, 100), Flag("ShowGm"), Flag("ShowSpeed"), Flag("ShowLogin"), Flag("ShowErrors"));
        Volatile.Write(ref _current, next);
    }

    public string BroadcastText(int count)
    {
        if (Mode == 2) return null;
        string text = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.OnlinePlayers, count);
        return Mode == 1 && Factor != 1 ? $"{text}（×{Factor} 折算 {(long)count * Factor}）" : text;
    }

    private static void Add(Category category, string text)
    {
        while (Entries.Count >= 200 && Entries.TryDequeue(out _)) { }
        Entries.Enqueue(new Line(category, $"[{DateTime.Now}]: {text}{Environment.NewLine}"));
    }

    // command 是命令表解析出的固定键，不能传入玩家原文。
    internal static void GmDecision(int role, string command, bool allowed)
    {
        if (Current.Gm)
            Add(Category.Gm, $"角色 #{role}  @{command}  权限检查{(allowed ? "通过" : "拒绝")}");
    }

    public static void RateLimit(int actual, int maximum)
    {
        if (Current.Speed && actual > maximum)
            Add(Category.Speed, $"5 秒收包次数超限，实际 {actual}，上限 {maximum}");
    }

    public static void LoginRejected()
    {
        if (Current.Login) Add(Category.Login, "登录被拒绝，凭据无效或账号受限。");
    }

    public static void ServerError(Exception ex)
    {
        if (Current.Errors && ex != null) Add(Category.Error, $"服务器异常 {ex.GetType().Name}");
    }
}
