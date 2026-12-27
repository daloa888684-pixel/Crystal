using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1106, "补齐限额计数写盘和邮件上限核对")]
    public static async Task<string> Counters(string root, string evidence, CancellationToken token)
    {
        await using (var lab = new Lab(root, evidence))
            await lab.Start(Lab.FirstPort, token, "storage-counters");
        var rows = File.ReadAllLines(Path.Combine(evidence, "计数核对.txt"));
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Length == 6, $"计数核对 {rows.Length} 项，未通过 {bad} 项，详见本机记录");
        return $"{rows.Length} 项限额计数和邮件核对";
    }

    internal static void CheckCounters(Envir world, string report)
    {
        const string state = "Server.MirMonDropLimits.json";
        const BindingFlags inner = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string name, Action action) => RecordContinuity(rows, name, action);
        var info = new ItemInfo { Index = 9001, Name = "QaLimited", StackSize = 1 };
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "MonDropLimitList.txt"), "QaLimited 100\nQaPlenty 1000000\n");
        var counters = typeof(Envir).Assembly.GetType("Server.MirEnvir.DropVisibility", true)!;
        var outcome = counters.GetNestedType("DropResult", inner)!;
        object landed = Enum.Parse(outcome, "Dropped");
        var land = System.Linq.Expressions.Expression.Lambda(typeof(Func<>).MakeGenericType(outcome), System.Linq.Expressions.Expression.Constant(landed)).Compile();
        void Load() => counters.GetMethod("Load", inner)!.Invoke(null, null);
        void Flush() => counters.GetMethod("SaveUsage", inner)!.Invoke(null, null);
        bool Drop() => landed.Equals(counters.GetMethod("TryMonsterDrop", inner)!.Invoke(null, [new UserItem(info) { Count = 1 }, land]));
        int Saved()
        {
            using var file = JsonDocument.Parse(File.ReadAllText(state));
            return file.RootElement.GetProperty("Counts").TryGetProperty("QaLimited", out var count) ? count.GetInt32() : 0;
        }
        void Block(bool on)
        {
            if (on) Directory.CreateDirectory(state + ".tmp");
            else Directory.Delete(state + ".tmp");
        }

        Run("到限额为止", () =>
        {
            File.Delete(state);
            Load();
            int dropped = 0;
            for (int i = 0; i < 130; i++) if (Drop()) dropped++;
            Flush();
            Check.That(dropped == 100 && Saved() == 100, $"掉了 {dropped} 件，文件记了 {Saved()} 件");
            Load();
            Check.That(!Drop(), "重读以后又能掉");
        });
        Run("合并写盘", () =>
        {
            File.Delete(state);
            Load();
            var seen = new HashSet<DateTime>();
            for (int i = 0; i < 60; i++) { Check.That(Drop(), "没有掉落"); if (File.Exists(state)) seen.Add(File.GetLastWriteTimeUtc(state)); Thread.Sleep(5); }
            Check.That(seen.Count <= 2, $"60 件写了 {seen.Count} 次文件");
            Check.That(SpinWait.SpinUntil(() => File.Exists(state) && Saved() == 60, 4000), "后台没有写完");
        });
        Run("写不进去就停", () =>
        {
            File.Delete(state);
            Load();
            info.Name = "QaPlenty";
            Block(true);
            try
            {
                Check.That(Drop(), "一次没写进去就停了");
                Check.That(SpinWait.SpinUntil(() => !Drop(), 6000), "一直写不进去还在掉");
            }
            finally { Block(false); }
            Check.That(SpinWait.SpinUntil(Drop, 4000), "能写以后没有恢复");
            Flush();
            Load();
        });

        MailInfo Letter(int day, bool opened, bool locked, bool gift)
        {
            var mail = new MailInfo(1) { Sender = "核对", Message = "", DateSent = DateTime.Now.AddDays(-day), Locked = locked, Gold = gift ? 10u : 0u };
            if (opened) mail.DateOpened = DateTime.Now.AddDays(-day);
            return mail;
        }
        Settings.MailCapacity = 10;
        var role = new CharacterInfo { Name = "QaMailbox", Index = 9001 };
        for (int i = 0; i < 25; i++) role.Mail.Add(Letter(30 - i, i % 5 != 4, i == 3, i is 1 or 2));
        Run("邮件只统计", () =>
        {
            world.CharacterList.Add(role);
            MessageQueue.Instance.MessageLog.Clear();
            try { typeof(Envir).GetMethod("CleanUp", inner)!.Invoke(world, null); }
            finally { world.CharacterList.Remove(role); }
            string line = MessageQueue.Instance.MessageLog.FirstOrDefault(text => text.Contains("邮件核对：")) ?? "";
            // 前 15 封：3 封没看过，1 封锁着，2 封有附件
            Check.That(role.Mail.Count == 25 && line.Contains("1 个角色") && line.Contains("有 9 封") && line.Contains("有 2 封"), $"剩 {role.Mail.Count} 封，{line}");
        });
        var pick = typeof(PlayerObject).GetMethod("VisibleMail", inner);
        Run("没领附件的先显示", () =>
        {
            var shown = (HashSet<int>)pick!.Invoke(null, [role.Mail, 10])!;
            Check.That(shown.Order().SequenceEqual([1, 2, 17, 18, 19, 20, 21, 22, 23, 24]), string.Join(",", shown.Order()));
        });
        Run("没到上限全显示", () => Check.That(((HashSet<int>)pick!.Invoke(null, [role.Mail, 100])!).Count == 25, "少发了邮件"));
        File.AppendAllLines(Path.Combine(report, "计数核对.txt"), rows);
    }
}
