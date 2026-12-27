using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1206, "连接上限的范围检查")]
    public static Task<string> ConnectionSettingLimits(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "ConnectionLimits", 4, token);

    private static void Settings_ConnectionLimits(Envir world, int port, Action<string, Func<bool>> track)
    {
        string[] keys = ["TimeOut", "MaxUser", "MaxIP", "MaxPacket"];
        ushort[] Values() => [Settings.TimeOut, Settings.MaxUser, Settings.MaxIP, Settings.MaxPacket];
        ushort[] normal = Values();
        string[] reports = SettingsProbe.Reload("Network", keys.Select(key => (key, "0")).ToArray());
        for (int i = 0; i < keys.Length; i++)
        {
            int index = i;
            track($"{keys[i]} 无效时用默认值并报行号", () => normal[index] > 0 && Values()[index] == normal[index] &&
                reports.Any(row => row.Contains($"[Network] {keys[index]}｜") && row.Contains("第 ")));
        }
    }

    [Scenario(1207, "首领名单按内部名认怪")]
    public static Task<string> BossListNames(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "BossNames", 5, token);

    private static void Settings_BossNames(Envir world, int port, Action<string, Func<bool>> track)
    {
        int index = 7000;
        MonsterInfo Add(string name)
        {
            var info = new MonsterInfo { Index = ++index, Name = name };
            world.MonsterInfoList.Add(info);
            return info;
        }
        var boar = Add("QaBoar");
        var boar1 = Add("QaBoar1");
        var king7 = Add("QaKing7");
        var king8 = Add("QaKing8");
        var other = Add("QaHen");
        File.WriteAllText("Configs/BossList.txt", "QaBoar=验收猪王\nQaKing=验收王\n");
        BossNotice.LoadConfig();
        track("正好是内部名的只认那一只", () => BossNotice.InList(boar) && !BossNotice.InList(boar1));
        track("编号不同的普通怪不借用公告名", () => BossNotice.BossName(boar) == "验收猪王" && BossNotice.BossName(boar1) != "验收猪王");
        track("不是内部名的照旧按显示名认", () => BossNotice.InList(king7) && BossNotice.InList(king8));
        track("公告名照旧", () => BossNotice.BossName(king7) == "验收王");
        track("名单以外的不算", () => !BossNotice.InList(other));
    }
}
