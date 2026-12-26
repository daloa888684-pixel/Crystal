using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(233, "自定义属性全服 17 名称、数值与单件原名")]
    public static async Task<string> EquipmentNames(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "装备自定义名称"));
        await lab.Start(port, token, "equipment-names");
        string path = Path.Combine(lab.NodeDirectory(port), "Configs", "NewStats.ini");
        string[] keys = { "MaxAC", "MaxMAC", "MaxDC", "MaxMC", "MaxSC", "HP", "MP", "Free1", "Free2", "Free3", "Free4", "Free5", "Free6", "Free7", "Free8", "Free9", "Free10" };
        string[] names = keys.Select((_, i) => "自定" + (i + 1)).ToArray();
        ulong id, gmId;
        using (var a = await Join(1, port, true, token, customTooltip: true))
        using (var gm = await Join(2, port, false, token, customTooltip: true))
        {
            id = a.Bag.Values.Single(x => x.ItemIndex == Fixture.Sword).UniqueID;
            await gm.Chat("@MAKE 验收木剑", token);
            gmId = (await gm.Expect<S.GainedItem>(token, x => x.Item.ItemIndex == Fixture.Sword)).Item.UniqueID;
            foreach (var pair in new[] { (Bot: a, Id: id), (Bot: gm, Id: gmId) })
            {
                await pair.Bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = pair.Id }, token);
                await pair.Bot.Expect<S.EquipItem>(token, x => x.UniqueID == pair.Id && x.Success);
            }
            await Page(a, "@Bound", "BOUND:3");
            await Page(gm, "@Free", "FREE");
            var old = await Lines(a, id, "攻防");
            var raw = await Lines(gm, gmId, "反序");
            Check.That(old[0].Name == "" && old[2].Name == "单件3" && raw[9].Name == "自由10", "原服名称已被修改");
            await Reload(gm, 1);
            var fill = await Lines(a, id, "攻防");
            Check.That(fill[0].Name == names[0] && fill[1].Name == "单件2" && fill[8].Name == "反序", "仅补空名出错");
            var original = await Lines(gm, gmId, "反序");
            Check.That(original.SequenceEqual(raw), "有单件名仍被强制覆盖");
            await Reload(gm, 2);
            var bound = await Lines(a, id, "攻防");
            Check.That(bound.Take(7).Select(x => x.Name).SequenceEqual(names.Take(7)) &&
                bound[7].Name == names[14] && bound[8].Name == names[16] && bound[9].Name == "准确自定",
                "七绑定、None 按行或扩展属性对应错误");
            Check.That(bound.Select(x => x with { Name = old[x.Slot].Name }).SequenceEqual(old), "改名牵连数值、颜色或绑定");
            var reverse = await Lines(gm, gmId, "反序");
            Check.That(reverse.Select(x => x.Name).SequenceEqual(names.Skip(7).Reverse()) &&
                reverse.All(x => x.Binding == null), "8 至 17 未按实际绑定编号取名");
            await Page(a, "@Read", "READ:3:3");
            await Page(gm, "@Rebind", "CHANGE");
            var changed = await Lines(gm, gmId, "重绑");
            Check.That(changed[0].Name == names[2] && changed[0].Binding == Stat.MaxDC &&
                changed[1].Name == names[16] && changed[1].Binding == null, "切换绑定或拒绝非法编号失败");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token, customTooltip: true);
        using var second = await Join(2, port, false, token, customTooltip: true);
        await first.Send(new C.RequestCustomItemTooltip { ItemId = id }, token);
        await second.Send(new C.RequestCustomItemTooltip { ItemId = gmId }, token);
        Check.That((await Lines(first, id, "攻防"))[6].Name == names[6] &&
            (await Lines(second, gmId, "重绑"))[1].Name == names[16], "重启后绑定编号或名称丢失");
        await Reload(second, 2, bad: true);
        var invalid = await Lines(first, id, "攻防");
        Check.That(invalid[2].Name == "单件3" && invalid[3].Name == names[3], "超长名称未独立忽略");
        await Lines(second, gmId, "重绑");
        await Reload(second, 0);
        var back = await Lines(first, id, "攻防");
        var other = await Lines(second, gmId, "重绑");
        Check.That(back[0].Name == "" && back[4].Name == "单件5" && other[1].Name == "自由2", "原名未恢复");
        await Page(first, "@Read", "READ:3:3");
        return "旧服、补空、统一、17 个编号、反序和换绑、旧无绑定行、越界、重载重启和恢复，物攻增加始终为 3";

        async Task Reload(Bot gm, int mode, bool bad = false)
        {
            var ini = new InIReader(path);
            ini.WriteBatch(() =>
            {
                ini.Write("DisplayNames", "DisplayMode", mode);
                for (int i = 0; i < keys.Length; ++i)
                    ini.Write("DisplayNames", keys[i], bad && i == 2 ? new string('长', 17) : names[i]);
            });
            await gm.Chat("@重载属性", token);
            await gm.Expect<S.Chat>(token, x => x.Message == "新属性配置已重载。");
        }

        async Task<List<CustomEquipmentLine>> Lines(Bot role, ulong uid, string key)
        {
            var packet = await role.Expect<S.CustomItemTooltipInfo>(token, p => p.ItemId == uid && p.Tooltip.Top == key);
            Check.That(packet.Tooltip.Lines.Count == 10, "丢失装备属性行");
            return packet.Tooltip.Lines;
        }

        async Task Page(Bot role, string page, string expected)
        {
            await role.Select(await OpenGuide(role, token), page, token);
            var message = await role.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-NAME:", StringComparison.Ordinal));
            Check.That(message.Message == "QA-NAME:" + expected, $"{page} 预期 {expected}，收到 {message.Message}");
            await Task.Delay(200, token);
        }
    }
}
