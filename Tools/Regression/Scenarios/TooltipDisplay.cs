using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(226, "装备信息整页、悬浮框脚本与旧区读回")]
    public static async Task<string> TooltipDisplay(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "装备提示框"));
        await lab.Start(port, token, "tooltip-display");
        string file = Path.Combine(lab.NodeDirectory(port), "Configs", "ExtraEquip.ini");
        var custom = new S.ItemTipOptions(0, 1, 2, 12, 180, false, false, false, false, true, false, true);
        ulong id;
        using (var a = await Join(1, port, true, token, customTooltip: true))
        using (var b = await Join(2, port, false, token, customTooltip: true))
        {
            await Options(a, null);
            await Options(b, null);
            string original = File.ReadAllText(file);
            Check.That(original.Contains("Tuning=默认值待调"), "新服没有待调说明");
            File.WriteAllText(file, original.Replace("UseTooltip=false", "UseTooltip=true")
                .Replace("Layout=0", "Layout=1").Replace("Style=0", "Style=2")
                .Replace("Colour=0", "Colour=12").Replace("Alpha=204", "Alpha=180")
                .Replace("Border=true", "Border=false").Replace("Separators=true", "Separators=false")
                .Replace("ShowAdded=true", "ShowAdded=false").Replace("FollowMouse=true", "FollowMouse=false")
                .Replace("Progress=false", "Progress=true").Replace("Requirements=true", "Requirements=false")
                .Replace("Serial=false", "Serial=true"));
            await a.Chat("@重载装备栏", token);
            await a.Expect<S.Chat>(token, x => x.Message.StartsWith("权限不足", StringComparison.Ordinal));
            await b.Ping(token);
            Check.That(!a.HasBuffered<S.ExtraEquipInfo>(_ => true) && !b.HasBuffered<S.ExtraEquipInfo>(_ => true), "普通角色重载了全服配置");
            await Reload(b);
            await Options(a, custom);
            await Options(b, custom);
            id = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = id }, token);
            await a.Expect<S.EquipItem>(token, p => p.UniqueID == id && p.Success);
            await Page(a, "@Make", "MAKE:10");
            await Page(a, "@Edge", "EDGE:10000:-10000:10");
            await Page(a, "@Read", "READ:10:6:10");
            await a.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == 0 && p.EquippedStats[Stat.MaxDC] == 10 &&
                p.EquippedStats[Stat.MaxMCRatePercent] == 6);
            var note = await a.Expect<S.CustomItemTooltipInfo>(token,
                p => p.ItemId == id && p.Tooltip.Background[2] == 2);
            Verify(note.Tooltip);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.CustomItemTooltipInfo>(p => p.ItemId == id && p.Tooltip.Lines.Count > 0),
                "没有悬停请求就向旁人推送了物品明细");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token, customTooltip: true);
        using var other = await Join(2, port, false, token, customTooltip: true);
        await Options(again, custom);
        await Options(other, custom);
        await Page(again, "@Read", "READ:10:6:10");
        await again.Send(new C.RequestCustomItemTooltip { ItemId = id }, token);
        Verify((await again.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == id)).Tooltip);
        await Page(again, "@One", "ONE");
        await Page(again, "@Read", "READ:0:6:0");
        await again.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == id && p.Tooltip.Lines.Count == 1 && p.Tooltip.Lines[0].Slot == 9);
        await Page(again, "@All", "ALL");
        await Page(again, "@Read", "READ:0:0:0");
        await again.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == id && p.Tooltip.Lines.Count == 0 &&
            p.Tooltip.Top == "" && p.Tooltip.Notes == "" && p.Tooltip.Background.All(v => v == 0));

        string ini = File.ReadAllText(file);
        File.WriteAllText(file, ini.Replace("Preset=0", "Preset=2").Replace("Colour=12", "Colour=-1")
            .Replace("Alpha=180", "Alpha=999999999999999").Replace("Style=2", "Style=4"));
        await Reload(other);
        var fallback = custom with { Preset = 2, Colour = 0, Alpha = 204, Style = 0 };
        await Options(again, fallback);
        await Options(other, fallback);
        Check.That(fallback.Resolve().Style == 2 && !fallback.Resolve().ShowAdded && fallback.Resolve().Serial,
            "快速设置覆盖了内容或未生效");
        File.WriteAllText(file, "[ExtraEquip]\nEnabled=True\nTitle=老服装备\n");
        await Reload(other);
        await Options(again, null, "老服装备");
        await Options(other, null, "老服装备");
        return "默认关闭，在线重载、重启、非法颜色透明度、旧区无新增段，双端一致。9 条指令验值、10 点物攻与 6% 魔法、上下界、备注、色号、背景、单清和全清";

        static void Verify(CustomItemTooltip item)
        {
            Check.That(item.ItemIndex == Fixture.Sword && item.Lines.Count == 2 &&
                item.Lines[0] == new CustomEquipmentLine(0, "裂石", 10, NpcLayout.Palette[251], false, Stat.MaxDC) &&
                item.Lines[1] == new CustomEquipmentLine(9, "宝石", 6, NpcLayout.Palette[250], true, Stat.MaxMC) &&
                item.Top == "试炼之剑" && item.Notes == "比奇装备" && item.NotesColour == NpcLayout.Palette[249] &&
                item.Background.SequenceEqual(new[] { 0, 0, 2 }), $"装备明细不符 {item}");
        }

        async Task Reload(Bot gm)
        {
            await gm.Chat("@重载装备栏", token);
            await gm.Expect<S.Chat>(token, x => x.Message.StartsWith("装备栏扩展配置已重载", StringComparison.Ordinal));
        }

        async Task Options(Bot bot, S.ItemTipOptions? expected, string? title = null)
        {
            var info = await bot.Expect<S.ExtraEquipInfo>(token);
            Check.That(info.Tooltip == expected && (title == null || info.Table.Title == title),
                $"{bot.Name} 显示设置未读回 {info.Tooltip}，扩展标题 {info.Table.Title}");
        }

        async Task Page(Bot bot, string name, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), name, token);
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-TIP:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-TIP:" + expected, $"{name} 应为 {expected}，实际 {msg.Message}");
            await Task.Delay(185, token);
        }
    }
}