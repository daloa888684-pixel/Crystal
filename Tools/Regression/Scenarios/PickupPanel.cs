using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(229, "内挂控制二人物浮字、显血、元素和保护整页")]
    public static async Task<string> PickupPanel(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "人物信息提示"));
        await lab.Start(port, token, "et-experience");
        string file = Path.Combine(lab.NodeDirectory(port), "Configs", "PickupSystem.ini");
        string extra = Path.Combine(lab.NodeDirectory(port), "Configs", "ExtraEquip.ini");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Pair(a, b, null, null);
        }
        await lab.Stop();
        var ini = new InIReader(file);
        ini.WriteBatch(() =>
        {
            foreach (string key in new[] { "DisableScroll", "DisableLogout", "ShowPlayerHp", "ShowMonsterHp" })
                ini.Write("Panel", key, true);
            for (int i = 0; i < 9; ++i) ini.Write("Panel", "Element" + i, true);
            int index = 0;
            foreach (string section in new[] { "NoticeItem", "NoticeExperience", "NoticeLevel" })
            {
                ini.Write(section, "Enabled", true);
                ini.Write(section, "FromRight", index != 1);
                ini.Write(section, "X", 310 + index);
                ini.Write(section, "Y", 420 + index);
                ini.Write(section, "Foreground", 110 + index);
                ini.Write(section, "Background", 60 + index++);
            }
        });
        var all = new S.PickupPanelOptions(true, true, true, true, 511,
            new(true, 110, 60, 310, 420, true), new(true, 111, 61, 311, 421, false), new(true, 112, 62, 312, 422, true));
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Pair(a, b, all, null);
            await a.Chat("@MAKE 验收木剑", token);
            await a.Expect<S.GainedItem>(token, x => x.Item.ItemIndex == Fixture.Sword);
            uint npc = await OpenGuide(a, token);
            await a.Select(npc, "@Gain", token);
            await a.Expect<S.GainExperience>(token, x => x.Amount == 250);
            await a.Expect<S.LevelChanged>(token, x => x.Level == 2 && x.Experience == 50);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.GainExperience>(_ => true) && !b.HasBuffered<S.LevelChanged>(_ => true) &&
                !b.HasBuffered<S.GainedItem>(_ => true), "消息跨角色");
        }
        await lab.Stop();
        ini = new InIReader(file);
        ini.WriteBatch(() =>
        {
            ini.Write("NoticeItem", "X", -99);
            ini.Write("NoticeExperience", "Y", 7000);
            ini.Write("NoticeLevel", "Background", 400);
            ini.Write("NoticeLevel", "Foreground", -3);
            ini.Write("Panel", "Element1", false);
            ini.Write("Panel", "DisableScroll", false);
        });
        var together = all with
        {
            Item = all.Item with { X = 0 }, Experience = all.Experience with { Y = 4096 },
            Level = all.Level with { Background = 255, Foreground = 0 }, ElementMask = 509, DisableScroll = false
        };
        new InIReader(extra).Write("Tooltip", "UseTooltip", true);
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Pair(a, b, together, new S.ItemTipOptions());
        }
        return "双端核对旧配置、三种消息实收、31 项设置、坐标色号边界、属性独立位及装备提示并存重启";

        async Task Pair(Bot a, Bot b, S.PickupPanelOptions panel, S.ItemTipOptions tip)
        {
            foreach (var bot in new[] { a, b })
            {
                var packet = await bot.Expect<S.ExtraEquipInfo>(token);
                Check.That(packet.Display.Pickup == panel && packet.Tooltip == tip,
                    $"重启反馈 {packet.Display.Pickup} / {packet.Tooltip}");
                Check.That(packet.Display.AllowMiniMapPath && !packet.Display.ShowCreditOverlay &&
                    packet.Display.CreditOverlayX == 12 && packet.Display.CreditOverlayY == 96, "覆盖其他页面设置");
            }
        }
    }
}
