using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using GomImportCheck.Import;
using Regression;
using C = ClientPackets;
using S = ServerPackets;

namespace GomImportCheck.Tests;

/// <summary>
/// 搬来的脚本，逐个按钮点一遍：自己写的 GOM 样例 → 搬进测试服 → 真的开服 → 机器人把每个按钮都点到。
/// 有价钱的按钮先缺钱点一次，再有钱连点 3 次，看收的和给的对不对。
/// 样例开头写着在 GOM 里应该怎样：“;期望 @页 扣 金币 100 给 样例药 1 一次”。“不该给”是一次都不能给；“;点不动 @页”是已知点不动、报告里会提醒的。
/// </summary>
internal static class Clicks
{
    private const string Manager = "发钱的人";
    private sealed record Want(string Page, Dictionary<string, long> Cost, Dictionary<string, long> Gain, bool Once, bool Never);
    private sealed record Hit(string Kind, string Case, string Text);

    /// <summary>身上不够数时引擎一件都不收，还停下整段。所以先问有没有这么多，再从大到小一份份收走。</summary>
    private static string Drop(int most, string has, string take) =>
        string.Concat(Enumerable.Range(0, most).Select(i => 1 << most - 1 - i).Select(n => $"#IF\n{string.Format(has, n)}\n#ACT\n{string.Format(take, n)}\n\n"));
    private static string Empty(string item) => Drop(10, "CHECKITEM " + item + " {0}", "TAKEITEM " + item + " {0}");
    private static readonly string EmptyGold = Drop(21, "CHECKGOLD >= {0}", "TAKEGOLD {0}"), EmptyCredit = Drop(18, "CHECKCREDIT >= {0}", "TAKECREDIT {0}");

    /// <summary>这些页里有认不出的条件或命令，应该停用。多停、少停都算错。</summary>
    private static readonly string Stopped = Read("停用的页").Trim();

    private static string Read(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("按钮/" + name)!;
        return new StreamReader(stream, Encoding.UTF8).ReadToEnd().Replace("\r\n", "\n");
    }

    public static async Task Run(string work, (string File, string[] Arguments) self, Action<string, bool, string> check, bool show = false)
    {
        var cases = Cases();
        string version = Version(Path.Combine(work, "按钮版本"), cases), server = ImportSamples.Server(Path.Combine(work, "按钮服务端"));
        var moved = Importer.Run(new() { Version = version, Server = server, Output = Path.Combine(work, "按钮结果"), Trial = false });
        string test = moved.TestServer, npcs = Path.Combine(test, "Envir", "NPCs");
        // 引用文件和名单里的反斜杠只有 Windows 认；在 Linux 上跑测试时换一下
        if (Path.DirectorySeparatorChar == '/')
            foreach (string file in Directory.EnumerateFiles(npcs, "*.txt", SearchOption.AllDirectories))
                File.WriteAllLines(file, File.ReadAllLines(file).Select(l => l.StartsWith("#INCLUDE") || l.Contains(".txt", StringComparison.OrdinalIgnoreCase) ? l.Replace('\\', '/') : l));
        File.WriteAllText(Path.Combine(npcs, Manager + "-3.txt"), "[@Main]\n#SAY\n<a/@Rich> <b/@NoGold> <c/@NoCredit> <d/@NoStone>\n\n" +
            $"[@Rich]\n{Empty("样例石")}{Empty("样例剑")}{Empty("样例药")}{Empty("样例礼盒")}{EmptyGold}{EmptyCredit}#IF\n#ACT\nGIVEGOLD 100000\nGIVECREDIT 10000\nGIVEITEM 样例石 50\nGIVEITEM 样例礼盒 9\n#SAY\n.\n\n" +
            $"[@NoGold]\n{EmptyGold}#IF\n#SAY\n.\n\n[@NoCredit]\n{EmptyCredit}#IF\n#SAY\n.\n\n[@NoStone]\n{Empty("样例石")}#IF\n#SAY\n.\n");

        string stopped = string.Join("\n", moved.Scan.Stopped.Select(s => $"{Path.GetFileNameWithoutExtension(s.File)} {s.Page} {s.HowMuch}").Order(StringComparer.Ordinal));
        if (show) Console.WriteLine("停用的页：\n" + stopped);
        check("逐个按钮点：该停的停，不该停的不停", stopped == Stopped, string.Join("；", stopped.Split('\n').Except(Stopped.Split('\n')).Select(l => "多了 " + l).Concat(Stopped.Split('\n').Except(stopped.Split('\n')).Select(l => "少了 " + l))));

        var hits = await Play(test, self, cases);
        if (show) foreach (var hit in hits) Console.WriteLine($"{hit.Kind}｜{hit.Case}｜{hit.Text}");
        foreach (var hit in hits.Where(h => h.Kind is not ("对" or "停用"))) check("逐个按钮点：" + hit.Case, false, $"{hit.Kind}　{hit.Text}");
        check("逐个按钮点：都点到了", hits.Count > 90, hits.Count.ToString());
        Console.WriteLine($"逐个按钮点：对 {hits.Count(h => h.Kind == "对")}，停用 {hits.Count(h => h.Kind == "停用")}，不对 {hits.Count(h => h.Kind is not ("对" or "停用"))}");
    }

    private static string Version(string root, List<string> cases)
    {
        string mir = Path.Combine(root, "Mir200"), db = Path.Combine(root, "Mud2", "DB");
        void Put(string name, string text)
        {
            string path = Path.Combine(mir, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\n", "\r\n"), Samples.Gbk);
        }
        var merchants = new StringBuilder($"{Manager} 3 30 28 {Manager} 0 12 0\n");
        Put($"Envir/Market_Def/{Manager}-3.txt", "[@main]\n发钱。\n");
        for (int i = 0; i < cases.Count; i++)
        {
            Put($"Envir/Market_Def/{cases[i]}-3.txt", Read(cases[i]));
            merchants.Append($"{cases[i]} 3 {26 + i % 8} {32 + i / 8 * 2} {cases[i]} 0 12 0\n");
        }
        Put("Envir/Merchant.txt", merchants.ToString());
        foreach (string name in new[] { "菜单", "记录" }) Put($"Envir/QuestDiary/公用/{name}.txt", Read("公用_" + name));
        foreach (string name in new[] { "领过", "领过2", "或二", "或三", "或四", "会员" }) Put($"Envir/QuestDiary/名单/{name}.txt", "");
        Put("Envir/MapInfo.txt", "[3 样例土城 0]\n");
        Put("Envir/MonGen.txt", "");
        Put("Envir/StartPoint.txt", "3 30 30 0 5 0 0 0\n");
        Put("Envir/MapQuest_def/QManage.txt", "[@Login]\n#IF\nCHECKLEVELEX > 900\n#ACT\nBREAK\n#IF\n#ACT\nSENDMSG 6 欢迎回来\n#IF\nCHECKNOSUCH 1\n#ACT\nGIVE 样例剑 1\n");
        Put("Envir/MapQuest_def/QFunction-0.txt", Read("双击"));
        Directory.CreateDirectory(Path.Combine(mir, "Map"));
        File.WriteAllBytes(Path.Combine(mir, "Map", "3.map"), ImportSamples.Map(100, 100));
        Directory.CreateDirectory(db);
        File.WriteAllText(Path.Combine(db, "StdItems.csv"), "Name,StdMode,Shape,Weight,AniCount,DuraMax,Price,OverLap\r\n样例刀,5,1,1,0,1000,1,0\r\n样例剑,42,1,0,0,100,1,1\r\n样例药,42,2,0,0,100,1,1\r\n样例石,42,0,0,0,100,1,1\r\n样例礼盒,31,0,0,88,1,1,1\r\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(db, "Monster.csv"), "Name,Race,RaceImg,Appr,Lvl,HP\r\n样例鸡,51,11,20,1,5\r\n", Samples.Gbk);
        return root;
    }

    private static List<string> Cases() =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => Regex.IsMatch(n, @"^按钮/\d"))
            .Select(n => n["按钮/".Length..]).Order(StringComparer.Ordinal).ToList();

    private static readonly string SessionKey = Guid.NewGuid().ToString("N")[..12];
    private static string Account(int index) => $"Click{index:000}";
    private static string Role(int index) => "点按钮" + (char)('甲' + index);

    // 按钮自检只需要独立角色。建号、建角由试走单独验证，不清理引擎的建号记录。
    internal static int Host(string server)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var folder = new DirectoryInfo(server);
        if (folder.Name != "测试服" || folder.Parent?.Name != "按钮结果" ||
            folder.Parent.Parent?.Name.StartsWith("GomImportCheckTests_", StringComparison.Ordinal) != true ||
            !File.Exists(Path.Combine(folder.FullName, "Server.MirDB"))) return 2;
        string? key = Console.ReadLine();
        if (key is not { Length: 12 }) return 2;
        int count = Cases().Count + 2; // 另有连续登录、双击礼盒
        return Walk.Host(folder.FullName, Lab.FirstPort + 1, () =>
        {
            var world = Server.MirEnvir.Envir.Main;
            if (!Server.Settings.TestServer || world.AccountList.Count != 0)
                throw new InvalidOperationException("按钮自检只能在空白样例库中准备角色");
            for (int i = 0; i < count; i++)
            {
                var account = new Server.MirDatabase.AccountInfo
                {
                    Index = ++world.NextAccountID, AccountID = Account(i), Password = key
                };
                var role = new Server.MirDatabase.CharacterInfo
                {
                    Index = ++world.NextCharacterID, Name = Role(i), AccountInfo = account,
                    Class = MirClass.Warrior, Heroes = new Server.MirDatabase.HeroInfo[1],
                    CreationDate = world.Now, CreationIP = "127.0.0.1"
                };
                account.Characters.Add(role);
                world.AccountList.Add(account);
                world.CharacterList.Add(role);
            }
        });
    }

    private static async Task<List<Hit>> Play(string server, (string File, string[] Arguments) self, List<string> cases)
    {
        const int port = Lab.FirstPort + 1;
        var info = new ProcessStartInfo(self.File) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (string argument in self.Arguments.Concat(["--按钮试开", server])) info.ArgumentList.Add(argument);
        using var host = Process.Start(info)!;
        await host.StandardInput.WriteLineAsync(SessionKey);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        try
        {
            string? line = await host.StandardOutput.ReadLineAsync(limit.Token);
            if (line != "开好了") return [new("没开起来", "测试服", line ?? "")];
            // 错开角色进图，避免所有脚本在同一帧启动。
            async Task<List<Hit>> After(int i, Func<Task<List<Hit>>> job) { await Task.Delay(i * 150, limit.Token); return await job(); }
            var jobs = cases.Select((name, i) => Guard(name, () => After(i, () => Case(name, i, port, limit.Token)))).ToList();
            jobs.Add(Guard("连着上线", () => After(cases.Count, () => Greetings(cases.Count, port, limit.Token))));
            jobs.Add(Guard("双击礼盒", () => After(cases.Count + 1, () => Boxes(cases.Count + 1, port, limit.Token))));
            return (await Task.WhenAll(jobs)).SelectMany(h => h).ToList();
        }
        finally { try { host.StandardInput.WriteLine(); if (!host.WaitForExit(5000)) host.Kill(true); } catch (Exception error) when (error is IOException or InvalidOperationException) { } }

        static async Task<List<Hit>> Guard(string name, Func<Task<List<Hit>>> job)
        {
            try { return await job(); }
            catch (Exception error) when (error is TimeoutException or OperationCanceledException or InvalidOperationException or IOException) { return [new("走不下去", name, error.Message)]; }
        }
    }

    // ---------- 一个机器人 ----------

    private static async Task<Bot> Enter(int index, int port, CancellationToken token)
    {
        var bot = new Bot();
        try
        {
            await bot.Open(port, token);
            await bot.Enter(Account(index), SessionKey, Role(index), false, token);
            await bot.Until(() => bot.HasBuffered<S.Chat>(p => p.Message.Contains("欢迎回来")), token);
            return bot;
        }
        catch
        {
            bot.Dispose();
            throw;
        }
    }

    private static async Task<(List<string> Pages, string Chats)> Drain(Bot bot, CancellationToken token, int wait = 260)
    {
        await Task.Delay(Math.Max(250, wait), token);
        await bot.Ping(token);
        var pages = new List<string>();
        var chats = new StringBuilder();
        while (bot.HasBuffered<S.NPCResponse>(_ => true)) pages.Add(string.Join("\n", (await bot.Expect<S.NPCResponse>(token)).Page));
        while (bot.HasBuffered<S.Chat>(_ => true)) chats.Append((await bot.Expect<S.Chat>(token)).Message).Append('|');
        return (pages, chats.ToString());
    }

    private static async Task<uint> Find(Bot bot, string name, CancellationToken token)
    {
        await bot.Until(() => bot.Npcs.Values.Any(n => n.Name == name), token);
        return bot.Npcs.Values.First(n => n.Name == name).ObjectID;
    }

    private static async Task Manage(Bot bot, uint manager, CancellationToken token, params string[] pages)
    {
        foreach (string page in pages)
        {
            await bot.Call(manager, token);
            await Drain(bot, token, 120);
            await bot.Select(manager, "@" + page, token);
            await Drain(bot, token, 160);
        }
    }

    private static Dictionary<string, long> Wealth(Bot bot)
    {
        var all = new Dictionary<string, long> { ["金币"] = bot.Gold, ["元宝"] = bot.Credit };
        foreach (var item in bot.Bag.Values)
            if (bot.Items.TryGetValue(item.ItemIndex, out var kind)) all[kind.Name] = all.GetValueOrDefault(kind.Name) + item.Count;
        return all;
    }

    private static Dictionary<string, long> Change(Dictionary<string, long> before, Dictionary<string, long> after) =>
        before.Keys.Union(after.Keys).ToDictionary(k => k, k => after.GetValueOrDefault(k) - before.GetValueOrDefault(k)).Where(p => p.Value != 0).ToDictionary(p => p.Key, p => p.Value);
    private static string Text(Dictionary<string, long> change) => change.Count == 0 ? "没变" : string.Join(" ", change.Select(p => $"{p.Key}{p.Value:+#;-#}"));
    private static bool Off(string chats) => chats.Contains(ScriptConverter.StoppedMessage);

    private static async Task<List<Hit>> Case(string name, int index, int port, CancellationToken token)
    {
        var hits = new List<Hit>();
        void Note(string kind, string text) => hits.Add(new(kind, name, text));
        string[] source = Read(name).Split('\n');
        var wants = source.Where(l => l.StartsWith(";期望")).Select(Parse).ToList();
        var dead = source.Where(l => l.StartsWith(";点不动")).Select(l => l.Split(' ')[1].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var bot = await Enter(index, port, token);
        uint npc = await Find(bot, name, token), manager = await Find(bot, Manager, token);
        await Drain(bot, token, 600);
        await Manage(bot, manager, token, "Rich");

        async Task<(List<string> Pages, string Chats)> Go(IEnumerable<string> path)
        {
            await bot.Call(npc, token);
            var result = await Drain(bot, token);
            foreach (string page in path) { await bot.Select(npc, page, token); result = await Drain(bot, token); }
            return result;
        }
        static string Last(List<string> pages) => pages.LastOrDefault(p => p.Trim().Length > 0) ?? "";
        static List<string> Buttons(string page) => Regex.Matches(page, @"/(@[^<>/|]+)>|link=(@[^<>|]+)").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Where(b => !b.Equals("@exit", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();

        var (pages, chats) = await Go([]);
        if (Last(pages).Length == 0) { Note(Off(chats) ? "停用" : "打不开", "首页"); return hits; }
        // 按钮 → 从首页点过去的路
        var seen = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<List<string>>();
        void Add(string page, List<string> path) { foreach (string button in Buttons(page)) if (seen.TryAdd(button, [.. path, button])) queue.Enqueue([.. path, button]); }
        Add(Last(pages), []);
        while (queue.TryDequeue(out var path))
        {
            string button = path[^1].TrimStart('~');
            if (button.Equals("@main", StringComparison.OrdinalIgnoreCase) || wants.Any(w => w.Page.Equals(button, StringComparison.OrdinalIgnoreCase))) continue;
            await Go(path[..^1]);
            var before = Wealth(bot);
            await bot.Select(npc, path[^1], token);
            (pages, chats) = await Drain(bot, token);
            var change = Change(before, Wealth(bot));
            string page = Last(pages), way = string.Join(">", path);
            if (dead.Contains(button)) Note(page.Length == 0 && chats.Length == 0 ? "对" : "又点得动了", way + " 点不动");
            else if (change.Count > 0) Note("没写期望却变了", $"{way}：{Text(change)}");
            else if (page.Length == 0 && chats.Length == 0) Note("点了没反应", way);
            else Note(Off(chats) ? "停用" : "对", way + " 打开了");
            Add(page, path);
        }
        foreach (var want in wants)
        {
            var path = seen.FirstOrDefault(s => s.Key.TrimStart('~').Equals(want.Page, StringComparison.OrdinalIgnoreCase)).Value;
            if (path == null) { Note(want.Never ? "对" : hits.Any(h => h.Kind == "停用") ? "停用" : "走不到", want.Page + " 没有路过去"); continue; }
            foreach (string missing in want.Cost.Keys)
            {
                await Manage(bot, manager, token, "Rich", missing switch { "金币" => "NoGold", "元宝" => "NoCredit", _ => "NoStone" });
                await Go(path[..^1]);
                var before = Wealth(bot);
                await bot.Select(npc, path[^1], token);
                await Drain(bot, token, 400);
                var lack = Change(before, Wealth(bot));
                if (lack.Count > 0) Note(lack.Values.Any(v => v > 0) ? "没扣就给" : "扣了没给", $"{want.Page} 缺{missing}：{Text(lack)}");
            }
            await Manage(bot, manager, token, "Rich");
            var got = new List<Dictionary<string, long>>();
            bool stopped = false;
            for (int i = 0; i < 3; i++)
            {
                await Go(path[..^1]);
                var before = Wealth(bot);
                await bot.Select(npc, path[^1], token);
                (_, chats) = await Drain(bot, token, 400);
                got.Add(Change(before, Wealth(bot)));
                stopped |= Off(chats);
            }
            string all = $"{want.Page} 连点 3 次：{string.Join(" | ", got.Select(Text))}";
            bool none = got.All(g => g.Count == 0);
            if (want.Never) Note(none ? "对" : "不该给却给了", all);
            else if (none) Note(stopped ? "停用" : "什么都没办", all);
            else Note((want.Once ? Full(got[0]) && got.Skip(1).All(g => g.Count == 0) : got.All(Full)) ? "对" : "数目不对", all);

            bool Full(Dictionary<string, long> change)
            {
                var due = want.Cost.Keys.Union(want.Gain.Keys).ToDictionary(k => k, k => want.Gain.GetValueOrDefault(k) - want.Cost.GetValueOrDefault(k));
                return change.Count == due.Count && due.All(d => change.GetValueOrDefault(d.Key) == d.Value);
            }
        }
        return hits;
    }

    private static Want Parse(string line)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).ToArray();
        var (cost, gain) = (new Dictionary<string, long>(), new Dictionary<string, long>());
        for (int i = 2; i < words.Length; i++)
            if (words[i] is "扣" or "给") { (words[i] == "扣" ? cost : gain)[words[i + 1]] = long.Parse(words[i + 2]); i += 2; }
        bool never = cost.Remove("不该给");
        return new(words[1], cost, gain, words[^1] == "一次", never);
    }

    /// <summary>上线触发的后半截停用了，前面的欢迎每次都要有。</summary>
    private static async Task<List<Hit>> Greetings(int index, int port, CancellationToken token)
    {
        var times = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            using (var bot = await Enter(index, port, token)) times.Add(Regex.Matches((await Drain(bot, token, 900)).Chats, "欢迎回来").Count);
            await Task.Delay(700, token);
        }
        return [new(times.All(t => t == 1) ? "对" : "时有时无", "连着上线", "5 次的欢迎：" + string.Join(",", times))];
    }

    /// <summary>双击页停用时不收元宝，原礼盒编号和数量都不变。</summary>
    private static async Task<List<Hit>> Boxes(int index, int port, CancellationToken token)
    {
        using var bot = await Enter(index, port, token);
        uint manager = await Find(bot, Manager, token);
        await Drain(bot, token, 900); // 等上线触发做完
        await Manage(bot, manager, token, "Rich");
        var got = new List<string>();
        for (int i = 0; i < 5; i++)
        {
            var box = bot.Bag.Values.FirstOrDefault(b => bot.Items.TryGetValue(b.ItemIndex, out var kind) && kind.Name == "样例礼盒");
            if (box == null) { got.Add("没有礼盒了"); break; }
            var before = Wealth(bot);
            ushort count = box.Count;
            await bot.Use(box.UniqueID, token);
            await Drain(bot, token, 700);
            bool kept = bot.Items[box.ItemIndex].Type == ItemType.Nothing &&
                bot.Bag.TryGetValue(box.UniqueID, out var original) && original.Count == count;
            got.Add(Text(Change(before, Wealth(bot))) + (kept ? "，原件保留" : ""));
        }
        return [new(got.All(g => g == "没变，原件保留") ? "停用" : "数目不对", "双击礼盒", string.Join(" | ", got))];
    }
}
