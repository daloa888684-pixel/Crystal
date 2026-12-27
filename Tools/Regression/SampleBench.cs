using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

/// <summary>跑样例的一个场景：开隔离服、进角色、点 NPC、看对话和提示、向验收台要状态。</summary>
internal sealed class SampleBench : IAsyncDisposable
{
    private readonly Lab lab;
    private readonly string desk, report;
    private readonly List<Bot> roles = [];
    private readonly Dictionary<Bot, List<string>> heard = [];
    private int orders;

    public CancellationToken Token { get; }
    public Bot Hero => roles[0];
    public Bot this[int index] => roles[index];

    private SampleBench(Lab lab, string report, CancellationToken token)
    {
        this.report = report;
        this.lab = lab;
        Token = token;
        desk = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "验收台");
    }

    public static async Task<SampleBench> Open(string root, string evidence, string title, CancellationToken token, int people = 1)
    {
        string report = Path.Combine(evidence, title);
        var bench = new SampleBench(new Lab(root, report), report, token);
        await bench.lab.Start(Lab.FirstPort, token, SampleRig.Profile);
        for (int id = 1; id <= people; id++) await bench.Join(id, true);
        // 样例里只要有一行引擎不认，整套都不算过。场景自己带页来的不看：对照表就是要拿写错的去试。
        var wrong = File.ReadLines(Path.Combine(bench.lab.NodeDirectory(Lab.FirstPort), SampleRig.MessageFile))
            .Where(line => new[] { "看不懂", "脚本报错", "定时脚本失败", "引用文件不存在", "Script Not" }.Any(line.Contains)).ToArray();
        Check.That(wrong.Length == 0 || Environment.GetEnvironmentVariable("ENGINE_SAMPLE_PAGES") is { Length: > 0 }, "脚本装上就报错：" + string.Join(' ', wrong.Take(5)));
        return bench;
    }

    public async Task<Bot> Join(int id, bool create = false)
    {
        var bot = await Scenarios.Join(id, Lab.FirstPort, create, Token, uiVersion: 7, multiItemBox: true);
        while (roles.Count < id) roles.Add(bot);
        roles[id - 1] = bot;
        heard[bot] = [];
        await Task.Delay(400, Token); // 等上线触发跑完，免得它把刚点开的对话顶掉
        await bot.Ping(Token);
        return bot;
    }

    /// <summary>下线，等服务端把人撤掉，再重新登录。</summary>
    public async Task<Bot> Rejoin(int id)
    {
        await Leave(id);
        return await Join(id);
    }

    public async Task Leave(int id)
    {
        string name = roles[id - 1].Name;
        roles[id - 1].Dispose();
        for (int wait = 0; wait < 150; wait++)
        {
            if ((await Order("看", name)).StartsWith('!')) return;
            await Task.Delay(100, Token);
        }
        throw new TimeoutException(name + " 断线后一直没下线");
    }

    public async Task Restart()
    {
        foreach (var role in roles) role.Dispose();
        roles.Clear();
        await lab.Stop();
        await lab.Start(Lab.FirstPort, Token, "resume-node");
    }

    // ------------------------------------------------ 验收台

    private async Task<string> Order(params string[] words)
    {
        string path = Path.Combine(desk, $"{++orders:D5}");
        await File.WriteAllTextAsync(path + ".part", string.Join('\t', words), Token);
        File.Move(path + ".part", path + ".go");
        for (int wait = 0; wait < 1500; wait++)
        {
            if (File.Exists(path + ".done")) return await File.ReadAllTextAsync(path + ".done", Token);
            await Task.Delay(10, Token);
        }
        throw new TimeoutException("验收台没有回话 " + string.Join(' ', words));
    }

    public async Task<string> Do(params object[] words)
    {
        string answer = await Order(words.Select(word => word is Bot bot ? bot.Name : word.ToString()!).ToArray());
        return answer.StartsWith('!') ? throw new InvalidOperationException(string.Join(' ', words) + " " + answer) : answer;
    }

    public async Task<SampleRig.Look> See(Bot? bot = null) =>
        JsonSerializer.Deserialize<SampleRig.Look>(await Do("看", bot ?? Hero))!;

    /// <summary>金币摆成这么多，背包清空，再放进这些东西。</summary>
    public async Task Set(Bot bot, long gold, params (string Name, int Count)[] things)
    {
        await Do("清包", bot);
        await Do("钱", bot, gold);
        foreach (var (name, count) in things) await Do("给", bot, name, count);
    }

    public async Task Fill(Bot bot, int free) => await Do("塞满", bot, free, "木剑");

    public async Task<long> Var(string name, Bot? bot = null) => long.Parse(await Do("变量", bot ?? Hero, name));
    public Task SetVar(string name, long value, Bot? bot = null) => Do("变量", bot ?? Hero, name, value);
    public async Task<long> World(string name) => long.Parse(await Do("全服变量", name));
    public Task SetWorld(string name, long value) => Do("全服变量", name, value);

    // ------------------------------------------------ 玩家这边

    public async Task<uint> Npc(string name, Bot? bot = null)
    {
        bot ??= Hero;
        await bot.Until(() => bot.Npcs.Values.Any(npc => npc.Name == name), Token);
        return bot.Npcs.Values.First(npc => npc.Name == name).ObjectID;
    }

    /// <summary>打开 NPC，返回对话全文。</summary>
    public async Task<string> Talk(string npc, Bot? bot = null)
    {
        bot ??= Hero;
        await Settle(bot);
        await bot.Call(await Npc(npc, bot), Token);
        return await Settle(bot);
    }

    /// <summary>打开 NPC，再顺着这些链接一路点下去，返回最后一下之后看到的对话和提示。</summary>
    public Task<string> Pick(string npc, params string[] pages) => Pick(Hero, npc, pages);

    public async Task<string> Pick(Bot bot, string npc, params string[] pages)
    {
        string seen = await Talk(npc, bot);
        uint id = await Npc(npc, bot);
        foreach (string page in pages)
        {
            Check.That(seen.Contains("/" + page, StringComparison.OrdinalIgnoreCase), $"{npc} 的对话里没有链接 {page}：{seen}");
            await bot.Select(id, page, Token);
            seen = await Settle(bot);
        }
        return seen;
    }

    /// <summary>在已经打开的对话上接着点一下。</summary>
    public async Task<string> Click(string npc, string page, Bot? bot = null)
    {
        bot ??= Hero;
        await bot.Select(await Npc(npc, bot), page, Token);
        return await Settle(bot);
    }

    /// <summary>点一个要填字的链接，填完确定。</summary>
    public async Task<string> Answer(Bot bot, uint npc, string page, string text)
    {
        await bot.Select(npc, page, Token);
        var box = await bot.Expect<S.NPCRequestInput>(Token);
        await bot.Send(new C.NPCConfirmInput { NPCID = box.NPCID, PageName = box.PageName, Value = text }, Token);
        return await Settle(bot);
    }

    /// <summary>单格物品框打开以后，把背包里第一件叫这个名字的放进去。</summary>
    public async Task<string> Put(string item, Bot? bot = null)
    {
        bot ??= Hero;
        var thing = (await See(bot)).Bag.First(entry => entry.Name == item);
        await bot.Send(new C.ItemBoxPut { UniqueID = thing.Id }, Token);
        await Task.Delay(100, Token);
        return await Settle(bot);
    }

    /// <summary>多格物品框，从第一格起依次放。</summary>
    public async Task PutSlots(params ulong[] things)
    {
        for (int slot = 0; slot < things.Length; slot++)
            await Hero.Send(new C.ItemBoxSlotPut { Slot = (byte)slot, UniqueID = things[slot] }, Token);
        await Settle();
    }

    /// <summary>连点：不等回话，把「打开、点」一口气发很多遍。</summary>
    public async Task<string> Hammer(string npc, string page, int times, Bot? bot = null)
    {
        bot ??= Hero;
        await Settle(bot);
        uint id = await Npc(npc, bot);
        for (int count = 0; count < times; count++)
        {
            await bot.Call(id, Token);
            await bot.Select(id, page, Token);
            await bot.Select(id, page, Token);
        }
        return await Settle(bot);
    }

    public async Task<string> Say(string words, Bot? bot = null)
    {
        bot ??= Hero;
        await bot.Chat(words, Token);
        await Task.Delay(200, Token); // 命令触发的页要排到下一轮才跑
        return await Settle(bot);
    }

    public async Task<string> Use(string item, Bot? bot = null)
    {
        bot ??= Hero;
        var thing = (await See(bot)).Bag.First(entry => entry.Name == item);
        await bot.Use(thing.Id, Token);
        await Task.Delay(200, Token);
        return await Settle(bot);
    }

    /// <summary>等服务端把前面的操作处理完，把这期间收到的对话和提示拼成一段。</summary>
    public async Task<string> Settle(Bot? bot = null)
    {
        bot ??= Hero;
        await bot.Ping(Token);
        var lines = new List<string>();
        while (bot.HasBuffered<S.NPCResponse>(_ => true)) lines.AddRange((await bot.Expect<S.NPCResponse>(Token)).Page);
        while (bot.HasBuffered<S.Chat>(_ => true)) lines.Add((await bot.Expect<S.Chat>(Token)).Message);
        return string.Join('\n', lines);
    }

    /// <summary>一直等到提示里出现这句话。</summary>
    public async Task<string> Hear(string words, Bot? bot = null, int seconds = 15)
    {
        bot ??= Hero;
        return (await bot.Expect<S.Chat>(Token, chat => chat.Message.Contains(words, StringComparison.Ordinal), seconds)).Message;
    }

    public static void Has(string text, string words, string why) =>
        Check.That(text.Contains(words, StringComparison.Ordinal), $"{why}：没看到「{words}」，实际是「{text}」");

    public static void Same<T>(T actual, T expected, string what) =>
        Check.That(EqualityComparer<T>.Default.Equals(actual, expected), $"{what}：应当是 {expected}，实际是 {actual}");

    public async ValueTask DisposeAsync()
    {
        foreach (var role in roles) role.Dispose();
        try
        {
            string log = Path.Combine(lab.NodeDirectory(Lab.FirstPort), SampleRig.MessageFile);
            if (File.Exists(log)) File.Copy(log, Path.Combine(report, SampleRig.MessageFile), true);
        }
        finally { await lab.DisposeAsync(); }
    }
}
