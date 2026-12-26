using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(10, "底板汉化与双客户端建角")]
    public static async Task<string> LocalizedWorld(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "底板"));
        await lab.Start(Lab.FirstPort, token);
        using var first = await Join(1, Lab.FirstPort, true, token);
        using var second = await Join(2, Lab.FirstPort, true, token);
        foreach (var role in new[] { first, second })
        {
            Check.That(role.MapTitle == Fixture.Title, "地图名未读到中文");
            await role.Until(() => role.Npcs.Values.Any(npc => npc.Name == Fixture.Guide), token);
            var npc = role.Npcs.Values.Single(entry => entry.Name == Fixture.Guide);
            await role.Call(npc.ObjectID, token);
            var dialog = await role.Expect<S.NPCResponse>(token);
            Check.That(dialog.Page.Any(line => line.Contains("欢迎来到自动验收区。")), "NPC 对话未读到中文");
            await role.Until(() => role.Items.Values.Any(item => item.Name == "验收木剑"), token);
        }
        return "两端新建账号和角色，验证世界地图、NPC 对话和物品显示名";
    }

    public static async Task<Bot> Join(int index, int port, bool create, CancellationToken token, byte uiVersion = 0, bool customTooltip = false, MirClass roleClass = MirClass.Warrior, bool multiItemBox = false, bool scriptVisuals = false, bool scriptNotices = false, bool mapWeather = false)
    {
        var bot = new Bot();
        try
        {
            await bot.Open(port, token, uiVersion, customTooltip, multiItemBox, scriptVisuals: scriptVisuals, scriptNotices: scriptNotices, mapWeather: mapWeather);
            await bot.Enter($"QaAccount{index:D3}", Lab.Password, $"QaRole{index:D3}", create, token, roleClass);
            return bot;
        }
        catch { bot.Dispose(); throw; }
    }
}
