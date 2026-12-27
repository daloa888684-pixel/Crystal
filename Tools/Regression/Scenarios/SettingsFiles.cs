using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1203, "滚动公告间隔的范围检查")]
    public static async Task<string> LineNoticeInterval(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string notice = "验收滚动公告";
        string folder = Path.Combine(evidence, "滚动公告");
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token);
        using (var first = await Join(1, port, true, token)) await first.Ping(token);
        await lab.Stop();
        string setup = Path.Combine(lab.NodeDirectory(port), "Configs", "Setup.ini");
        File.WriteAllText(Path.Combine(lab.NodeDirectory(port), "Envir", "LineMessage.txt"), notice + "\n");
        foreach (int minutes in new[] { 0, 40000 })
        {
            var ini = File.ReadAllLines(setup).Select(row => row.StartsWith("LineMessageTimer=") ? "LineMessageTimer=" + minutes : row).ToArray();
            Check.That(ini.Contains("LineMessageTimer=" + minutes), "没有找到公告间隔的配置行");
            File.WriteAllLines(setup, ini);
            await lab.Start(port, token, "resume-node");
            using (var actor = await Join(1, port, false, token))
            {
                for (int i = 0; i < 6; i++)
                {
                    await Task.Delay(250, token);
                    await actor.Ping(token);
                }
                Check.That(!actor.HasBuffered<S.Chat>(chat => chat.Message.Contains(notice)), $"间隔 {minutes} 时仍在连续发送");
            }
            await lab.Stop();
        }
        return "关闭和超长间隔都不会连续发送，角色照常在线";
    }

    [Scenario(1204, "成组设置整份保存")]
    public static Task<string> SettingsWholeFiles(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "WholeFiles", 9, token);

    private static void Settings_WholeFiles(Envir world, int port, Action<string, Func<bool>> track)
    {
        string At(string name) => Path.Combine("Configs", name);
        // 列表里放一个空条目，让保存在中途停下，原文件应当一个字不变。
        void Interrupted<T>(string title, string name, List<T> rows, Action save) where T : class
        {
            save();
            string[] before = File.ReadAllLines(At(name));
            rows.Insert(0, null!);
            bool stopped = false;
            try { save(); }
            catch (NullReferenceException) { stopped = true; }
            rows.RemoveAt(0);
            track(title + "保存到一半停下，原文件不变", () => stopped && before.Length > 0 &&
                File.Exists(At(name)) && File.ReadAllLines(At(name)).SequenceEqual(before));
        }
        if (Settings.MineSetList.Count == 0) Settings.MineSetList.Add(new MineSet(1));
        Interrupted("行会", "GuildSettings.ini", Settings.Guild_CreationCostList, Settings.SaveGuildSettings);
        Interrupted("挖矿", "Mines.ini", Settings.MineSetList, Settings.SaveMines);
        Interrupted("随机属性", "RandomItemStats.ini", Settings.RandomItemStatsList, Settings.SaveRandomItemStats);
        Interrupted("职业属性", "BaseStatsWarrior.ini", Settings.ClassBaseStats[0].Stats, () => Settings.SaveBaseStats());

        Settings.MineSetList.Add(new MineSet(2));
        Settings.SaveMines();
        int mines = Settings.MineSetList.Count;
        Settings.MineSetList.RemoveAt(mines - 1);
        Settings.SaveMines();
        track("条目变少后，旧条目不留在文件里", () => !File.ReadAllLines(At("Mines.ini")).Contains($"[Mine{mines - 1}]") &&
            File.ReadAllLines(At("Mines.ini")).Contains($"[Mine{mines - 2}]"));

        Settings.FishingAttempts = 37;
        Settings.SaveFishing();
        Settings.MailCapacity = 61;
        Settings.SaveMail();
        Settings.MentorLength = 9;
        Settings.SaveMentor();
        Settings.MarriageCooldown = 8;
        Settings.SaveMarriage();
        Settings.SaveGem();
        track("钓鱼、邮件、师徒、结婚、宝石存完读得回", () => File.ReadAllLines(At("FishingSystem.ini")).Contains("Attempts=37") &&
            File.ReadAllLines(At("MailSystem.ini")).Contains("MailCapacity=61") &&
            File.ReadAllLines(At("MentorSystem.ini")).Contains("MentorshipLength=9") &&
            File.ReadAllLines(At("MarriageSystem.ini")).Contains("MarriageCooldown=8") &&
            File.ReadAllLines(At("GemSystem.ini")).Length > 0);
        track("没有留下临时文件", () => Directory.GetFiles("Configs", "*.tmp").Length == 0);

        string stats = At("BaseStatsWarrior.ini");
        File.WriteAllLines(stats, File.ReadAllLines(stats).Select((row, i) => i == 1 ? "Formula=Helth" : row));
        MessageQueue.Instance.MessageLog.Clear();
        track("职业属性的算法写错，按默认算并报行号", () =>
        {
            Settings.LoadBaseStats();
            return Settings.ClassBaseStats[0].Stats.Single(row => row.Type == Stat.HP).FormulaType == StatFormula.Health &&
                MessageQueue.Instance.MessageLog.Any(row => row.Contains("BaseStatsWarrior.ini｜第 2 行｜[HP] Formula"));
        });
        string awake = At("AwakeningSystem.ini");
        Settings.Save();
        File.AppendAllText(awake, "; 手写的备注\n");
        track("觉醒配置里手改的内容，关程序时不动", () =>
        {
            Settings.Save();
            return File.ReadAllText(awake).Contains("手写的备注");
        });
    }

    [Scenario(1205, "基本配置被别处改过时不覆盖")]
    public static Task<string> SettingsOutsideEdit(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "OutsideEdit", 5, token);

    private static void Settings_OutsideEdit(Envir world, int port, Action<string, Func<bool>> track)
    {
        const string setup = "Configs/Setup.ini";
        bool Refused(Action save)
        {
            try { save(); }
            catch (IOException) { return true; }
            return false;
        }
        Settings.ApplySetup(() => Settings.MaxUser = 71);
        track("没人动过时照常保存", () => File.ReadAllLines(setup).Contains("MaxUser=71"));
        File.WriteAllLines(setup, File.ReadAllLines(setup).Select(row => row.StartsWith("MaxPacket=") ? "MaxPacket=199" : row));
        track("手改以后在窗口里保存会拦下", () => Refused(() => Settings.ApplySetup(() => Settings.MaxUser = 72)) &&
            Settings.MaxUser == 71 && File.ReadAllLines(setup).Contains("MaxPacket=199"));
        track("数值平衡页保存也会拦下", () =>
        {
            byte before = Settings.MagicResistWeight;
            Settings.MagicResistWeight++;
            bool refused = Refused(Settings.SaveEquipmentWeights);
            Settings.MagicResistWeight = before;
            return refused && File.ReadAllLines(setup).Contains("MaxPacket=199");
        });
        track("关程序时的保存也不覆盖", () =>
        {
            Settings.MaxUser = 73;
            bool refused = Refused(Settings.Save);
            return refused && File.ReadAllLines(setup).Contains("MaxPacket=199") && !File.ReadAllLines(setup).Contains("MaxUser=73");
        });
        track("重新读取以后又能保存", () =>
        {
            Settings.Load();
            Settings.ApplySetup(() => Settings.MaxUser = 74);
            return Settings.MaxPacket == 199 && File.ReadAllLines(setup).Contains("MaxPacket=199") && File.ReadAllLines(setup).Contains("MaxUser=74");
        });
    }
}
