using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1202, "换天日期与重开服务")]
    public static Task<string> DailyDateContinuity(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "DailyDate", 9, token);

    private static void Settings_DailyDate(Envir world, int port, Action<string, Func<bool>> track)
    {
        const string record = "Server.MirDailyDate.txt";
        const int daily = 91, once = 92;
        Settings.SaveDelay = 60;
        Settings.Multithreaded = false;
        world.QuestInfoList.Add(new QuestInfo { Index = daily, Name = "QaDaily", Group = "Qa", FileName = "QaDaily", Type = QuestType.Daily });
        world.QuestInfoList.Add(new QuestInfo { Index = once, Name = "QaOnce", Group = "Qa", FileName = "QaOnce", Type = QuestType.General });
        world.SaveDB();
        var map = world.MapInfoList[0];
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaDaily001", Password = Lab.Password };
        account.Characters.Add(new CharacterInfo
        {
            Index = ++world.NextCharacterID, Name = "QaDaily001", Level = 10, Class = MirClass.Warrior, AccountInfo = account,
            Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1",
            CurrentMapIndex = map.Index, CurrentLocation = new Point(16, 15), BindMapIndex = map.Index, BindLocation = new Point(16, 15)
        });
        account.Characters[0].CompletedQuests.AddRange([daily, once]);
        world.AccountList.Add(account);
        world.SaveAccounts();

        string Day(int days) => DateTime.UtcNow.Date.AddDays(days).ToString("yyyy-MM-dd");
        string Saved() => File.Exists(record) ? LabFiles.Published(record).Trim() : "";
        CharacterInfo Role() => world.CharacterList.Single(c => c.Name == "QaDaily001");
        // 开一次服，返回这次有没有换天。while 里再做的事由调用者给。
        bool Session(string? date, Action? inside = null)
        {
            if (date != null) File.WriteAllText(record, date);
            world.Start();
            try
            {
                Check.That(SpinWait.SpinUntil(() => world.NetworkListening, TimeSpan.FromSeconds(15)), "没有开始监听");
                long from = world.Time;
                Check.That(SpinWait.SpinUntil(() => world.Time > from + 1500, TimeSpan.FromSeconds(15)), "主循环没有走动");
                lock (world.Connections)
                {
                    Check.That(Role().CompletedQuests.Contains(once), "普通任务的完成记录不该清掉");
                    bool refreshed = !Role().CompletedQuests.Contains(daily);
                    Check.That(refreshed == Role().NewDay, "任务和换天触发不一致");
                    inside?.Invoke();
                    if (refreshed) Role().CompletedQuests.Add(daily);
                    return refreshed;
                }
            }
            finally { world.Stop(); }
        }

        track("第一次开服没有记录，不补", () => !Session(null) && Saved() == Day(0));
        track("昨天的记录，开服补一次", () => Session(Day(-1)) && Saved() == Day(0));
        track("同一天再开，不重复", () => !Session(null) && !Session(null) && Saved() == Day(0));
        track("隔了很多天，只补一次", () => Session(Day(-40)) && !Session(null));
        track("几号相同、月份不同，也算换天", () => Session(DateTime.UtcNow.Date.AddMonths(-12).ToString("yyyy-MM-dd")));
        track("记录读不懂，按今天算", () => !Session("not-a-day") && Saved() == Day(0));
        track("记录比今天晚，按今天算", () => !Session(Day(3)) && Saved() == Day(0));
        string early = "";
        track("账号没存好以前不改记录", () => Session(Day(-1), () => early = Saved()) && early == Day(-1));
        track("运行中存一次账号就写记录", () => Session(Day(-1), () =>
        {
            // Windows 正在读旧文件时可能挡住原子替换。先看时间戳，再打开新记录核对日期。
            DateTime before = File.GetLastWriteTimeUtc(record);
            world.BeginSaveAccounts();
            Monitor.Exit(world.Connections);
            try
            {
                SpinWait.SpinUntil(() => File.GetLastWriteTimeUtc(record) != before && Saved() == Day(0),
                    TimeSpan.FromSeconds(10));
                early = Saved();
            }
            finally { Monitor.Enter(world.Connections); }
        }) && early == Day(0));
    }
}
