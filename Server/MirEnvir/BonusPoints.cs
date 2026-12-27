using System.Text;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>
/// 老 GOM 的人物属性点（claude/gom-cmd2-player）。点数存在人物脚本变量里，属性走人物属性来源“属性点”，不改存档格式。
/// </summary>
internal static class BonusPoints
{
    public const int Slots = 14, Most = 100_000_000;
    /// <summary>一项最多加多少。再大，和百分比加成乘起来会超出整数。</summary>
    public const int SlotMost = 1_000_000;
    private const int Absorb = 14, AbsorbMost = 90;
    private const string Source = "属性点";

    // GOM 的位置：1 攻击 2 魔法 3 道术 4 防御 5 魔防 6 生命 7 魔法值 8 准确 9 躲避 10 防御下限 11 防御上限 12 魔御下限 13 魔御上限 14 吸收伤害（百分比）
    private static readonly Stat[] SlotStats =
    [
        Stat.MaxDC, Stat.MaxMC, Stat.MaxSC, Stat.MaxAC, Stat.MaxMAC, Stat.HP, Stat.MP, Stat.Accuracy, Stat.Agility,
        Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.DamageReductionPercent,
    ];

    private static readonly Lazy<bool> Charged = new(LoadConfig);

    /// <summary>点数不够时跟在日志后面。老版本常拿 USEBONUSPOINT 当“永久加属性”，从来不给点数。</summary>
    public const string FreeHint = "老脚本拿这条命令直接加属性、不管点数的，把 Configs\\BonusPoint.ini 的“扣点”改成 0";

    private static bool LoadConfig()
    {
        string path = Path.Combine(Settings.ConfigPath, "BonusPoint.ini");
        try
        {
            if (!File.Exists(path))
                File.WriteAllText(path, """
                    ; 老 GOM 属性点（BONUSPOINT、USEBONUSPOINT）。改完重启服务端。
                    [属性点]
                    ; 1 = USEBONUSPOINT 先扣 BONUSPOINT 给的点数，不够就不加
                    ; 0 = 不管点数直接加属性，老版本里拿它当“永久加属性”用的脚本写 0
                    扣点=1
                    """, new UTF8Encoding(false));
            string setting = File.ReadLines(path).Select(line => line.Split('=', 2)).FirstOrDefault(pair => pair.Length == 2 && pair[0].Trim() == "扣点")?[1].Trim();
            if (setting is not (null or "0" or "1")) MessageQueue.Instance.Enqueue($"Configs\\BonusPoint.ini：扣点只能写 0 或 1，现在是「{setting}」，按 1 算。");
            return setting != "0";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"Configs\\BonusPoint.ini 读不了，按扣点算：{error.Message}");
            return true;
        }
    }

    private static ScriptVars.VarRef Var(string name) => ScriptVars.Named(null, ScriptVars.VarScope.Player, "属性点" + name, false);
    private static long Read(PlayerObject player, string name) => ScriptVars.GetInt(player, Var(name));
    private static void Write(PlayerObject player, string name, long value) => ScriptVars.SetInt(player, Var(name), value);

    /// <summary>还没用掉的点数。</summary>
    public static long Left(PlayerObject player) => Read(player, "未用");
    public static void SetLeft(PlayerObject player, long value) => Write(player, "未用", Math.Clamp(value, 0, Most));

    /// <summary>这一项已经加了多少。</summary>
    public static long Used(PlayerObject player, int slot) => slot is < 1 or > Slots ? 0 : Read(player, slot.ToString());

    /// <summary>把这一项改成 target 点。先扣点再给属性，返回错误信息，成功返回 null。</summary>
    public static string Use(PlayerObject player, int slot, long target)
    {
        int most = slot == Absorb ? AbsorbMost : SlotMost;
        if (target > most) return $"这一项最多加到 {most}。";
        target = Math.Max(target, 0);
        long old = Used(player, slot), left = Left(player), paid = Read(player, "已扣");
        // 往下减时最多退回扣过的点数，免得不扣点时加的属性变成点数。
        long price = target > old ? (Charged.Value ? target - old : 0) : -Math.Min(old - target, paid);
        if (price > left) return $"属性点不够，要 {price} 点，只剩 {left} 点。";

        SetLeft(player, left - price);
        Write(player, "已扣", paid + price);
        Write(player, slot.ToString(), target);
        string error = Apply(player, SlotStats[slot - 1]);
        if (error == null) return null;

        SetLeft(player, left);
        Write(player, "已扣", paid);
        Write(player, slot.ToString(), old);
        return $"属性没加上（{error}），点数退回了。";
    }

    /// <summary>加过的全部收回，扣过的点数退回来。</summary>
    public static void Reset(PlayerObject player)
    {
        SetLeft(player, Left(player) + Read(player, "已扣"));
        Write(player, "已扣", 0);
        for (int slot = 1; slot <= Slots; slot++) Write(player, slot.ToString(), 0);
        PlayerAttrSystem.ClearSource(player, Source, null);
    }

    /// <summary>有两对位置加的是同一项属性（4 和 11，5 和 13），合起来算。</summary>
    private static string Apply(PlayerObject player, Stat stat)
    {
        long total = Enumerable.Range(1, Slots).Where(slot => SlotStats[slot - 1] == stat).Sum(slot => Used(player, slot));
        return PlayerAttrSystem.ChangeSource(player, Source, stat, (int)total, add: false);
    }
}
