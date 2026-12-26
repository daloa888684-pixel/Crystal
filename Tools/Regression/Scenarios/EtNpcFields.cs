using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(207, "ET 位置式文本与数值输入、重复提交和旧表单")]
    public static async Task<string> EtNpcFields(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET位置式输入"));
        await lab.Start(Lab.FirstPort, token, "et-npc-fields");
        using var a = await Join(1, Lab.FirstPort, true, token, C.ClientVersion.EtNpcFieldsVersion);
        using var b = await Join(2, Lab.FirstPort, true, token, C.ClientVersion.EtNpcFieldsVersion);
        var (npc, page) = await Form(a, "@Entry");
        var (other, second) = await Form(b, "@Entry");
        var tags = new List<NpcLayoutTag>();
        foreach (string line in page.Page) NpcAdvancedLayout.ExtractWidgets(line, tags);
        Check.That(page.FormVersion != 0 && second.FormVersion != 0 && tags.Count == 3 &&
            tags.All(t => EtNpcField.TryParse(t, out _)) && tags[0].Get("prompt") == "输入称呼" &&
            tags[1].GetInt("background") == -1 && tags[1].GetInt("border") == -1 &&
            page.Page.Any(line => line.Contains("<全部登记/@Save>") && line.Contains("<查看称呼/@Name>")), "标签、颜色、文字入口或版本号不符");

        var badFields = new[] { "INPUTTEXT:21", "INPUTNUM:41", "INPUTTEXT:0", "INPUTNUM:01" };
        foreach (string bad in badFields)
        {
            var sample = new List<NpcLayoutTag>();
            NpcAdvancedLayout.ExtractWidgets($"<{bad}:0:0:120:21:0:249:255:0:0: : :160>", sample);
            Check.That(!EtNpcField.TryParse(sample.Single(), out _), "编号越界仍可解析");
        }

        await a.Select(npc, "@Save", token);
        await Reject(a, "未填表直接进入提交页");
        foreach (var input in new[] { ("单", "1", "0"), ("超过六个中文字", "1", "0"),
            ("合法", "0", "-1"), ("合法", "101", "0"), ("合法", "", "-1"),
            ("合法", "1.5", "0"), ("合法", "1", "-5"), ("合法", "10", "1") })
            await a.Send(Submit(npc, page, input.Item1, input.Item2, input.Item3), token);
        var missing = Submit(npc, page);
        missing.Variables.Remove("2");
        await a.Send(missing, token);
        var foreign = Submit(npc, page);
        foreign.Variables.Remove("1");
        foreign.Variables["3"] = "未登记";
        await a.Send(foreign, token);
        await Reject(a, "不合法的字段或数值进入回调");
        await b.Send(Submit(other, second, "第二个人", "100", "-4", "[@Name]"), token);
        await Reply(b, "QA-NAME:第二个人");
        var good = Submit(npc, page, "甲<乙>", "1", "0");
        await a.Send(good, token);
        await Reply(a, "QA-FORM:甲＜乙＞|1|0");
        await a.Send(good, token);
        await Reject(a, "同一提交被重复受理");

        var (_, previous) = await Form(b, "@Entry");
        var (_, free) = await Form(b, "@Free");
        Check.That(previous.FormVersion != free.FormVersion && free.FormVersion != 0, "换页没有换版本");
        await b.Send(Submit(other, previous), token);
        var mixed = new C.NpcAdvancedSubmit
        {
            NPCID = other, FormVersion = free.FormVersion, Page = "[@FreeSave]",
            Variables = new() { ["20"] = "", ["3"] = "9223372036854775808", ["Note"] = "原值" }
        };
        await b.Send(mixed, token);
        await Reject(b, "跨页或整数越界");
        mixed.Variables["3"] = "-9223372036854775808";
        await b.Send(mixed, token);
        await Reply(b, "QA-FREE:|-9223372036854775808|原值");

        var (_, full) = await Form(b, "@AllFields");
        Check.That(full.FormVersion != 0 && full.Page.Count(NpcAdvancedLayout.HasWidgets) == 40, "满页标签数量错误");
        await b.Send(new C.NpcAdvancedSubmit
        {
            NPCID = other, FormVersion = full.FormVersion, Page = "[@AllSave]",
            Variables = Enumerable.Range(1, 40).ToDictionary(i => i.ToString(), i => (100 - i).ToString())
        }, token);
        await Reply(b, "QA-ALL:99|60");

        var (_, old) = await Form(a, "@Old");
        await a.Send(new C.NpcAdvancedSubmit
        {
            NPCID = npc, FormVersion = old.FormVersion, Page = "[@OldSave]",
            Variables = new() { ["First"] = "旧表单" }
        }, token);
        await Reply(a, "QA-OLD:旧表单");
        foreach (string invalid in new[] { "@Duplicate", "@Backwards" })
        {
            var (_, fail) = await Form(a, invalid);
            Check.That(fail.FormVersion == 0 && fail.Page.Any(v => v.Contains("参数有误")), "错误配置未拦截");
            await a.Select(npc, "@Save", token);
            await Reject(a, "错误配置进入提交页");
        }

        using var older = await Join(3, Lab.FirstPort, true, token, C.ClientVersion.ShopDescriptionUiVersion);
        var (legacyNpc, legacy) = await Form(older, "@Entry");
        Check.That(legacy.FormVersion == 0 && legacy.Page.Single().Contains("更新客户端"), "旧客户端未提示更新");
        await older.Select(legacyNpc, "@Save", token);
        await Reject(older, "旧端绕过输入直接提交");
        return "两角色分别提交中文与有符号数，混合旧控件、越界、缺项、过期、重复提交、错误配置和旧端回退通过";

        async Task<(uint, S.NPCResponse)> Form(Bot bot, string route)
        {
            uint id = await OpenGuide(bot, token);
            await bot.Select(id, route, token);
            return (id, await bot.Expect<S.NPCResponse>(token, p => p.Page.Count > 0));
        }

        static C.NpcAdvancedSubmit Submit(uint id, S.NPCResponse response, string name = "合法",
            string age = "9", string offset = "-3", string route = "[@Save]") => new()
        {
            NPCID = id, Page = route, FormVersion = response.FormVersion,
            Variables = new() { ["1"] = name, ["2"] = age, ["40"] = offset }
        };

        async Task Reject(Bot bot, string failure)
        {
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(IsReply), failure);
        }

        async Task Reply(Bot bot, string expected)
        {
            var chat = await bot.Expect<S.Chat>(token, IsReply);
            Check.That(chat.Message == expected, $"期望 {expected} 实际 {chat.Message}");
        }

        static bool IsReply(S.Chat value) => value.Message.StartsWith("QA-", StringComparison.Ordinal);
    }
}
