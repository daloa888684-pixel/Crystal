using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(173, "内挂药品预设整页保存、重启和实际喝药")]
    public static async Task<string> AutoPotionPresets(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "内挂药品预设"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "auto-potion-presets");
        using (var first = await Join(1, port, true, token))
        {
            var original = await first.Expect<S.AutoPlayRules>(token);
            Check.That(original.AllowPotion && original.PotionPresets.Length == 0, "旧配置未沿用原选药");
            Check.That(Select(first, original)?.ItemIndex == Fixture.Potion, "空名单原本应优先自动选择小药");
            await lab.RequestConfiguration(port, "potion-presets-save", "QA-POTION-PRESETS-SAVED", token);

            using var beforeRestart = await Join(2, port, true, token);
            var before = await beforeRestart.Expect<S.AutoPlayRules>(token);
            Check.That(before.PotionPresets.Length == 0, "保存后尚未重启就切换了药品配置");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            var rules = await first.Expect<S.AutoPlayRules>(token);
            var secondRules = await second.Expect<S.AutoPlayRules>(token);
            Check.That(rules.AllowPotion && secondRules.AllowPotion &&
                rules.PotionPresets == "验收高等级药,验收大红药" && secondRules.PotionPresets == rules.PotionPresets,
                "双端重启后的药品配置一致性错误");
            var preferred = Select(first, rules);
            Check.That(preferred?.ItemIndex == 34, "预设未跳过等级不足的药或未优先使用命中的大药");
            Check.That(Select(second, secondRules, "验收药水")?.ItemIndex == Fixture.Potion,
                "预设覆盖了玩家手工指定的选药");
            ulong useId = preferred!.UniqueID;
            await first.Send(new C.AutoPlayUseItem { UniqueID = useId }, token);
            await first.Expect<S.UseItem>(token, p => p.UniqueID == useId && p.Success);
            Check.That(!first.Bag.ContainsKey(useId), "实际喝药后预设药未消耗");
            Check.That(Select(first, rules)?.ItemIndex == Fixture.Potion, "预设药用完后未恢复原选药");
            Check.That(second.Bag.Values.Any(item => item.ItemIndex == 34), "另一角色的药品被消耗");
        }

        return "双开实测旧配置、保存重启、中文排序、等级过滤、人工选择优先、预设药只消耗一份及缺药回退";

        static UserItem? Select(Bot player, S.AutoPlayRules rules, string requested = "")
        {
            var known = player.Bag.Values.ToArray();
            foreach (var item in known)
            {
                if (item.Info == null && player.Items.TryGetValue(item.ItemIndex, out var definition)) item.Info = definition;
            }
            return AutoPotionSelection.Find(known, Stat.HP, 0, 10, requested, AutoPotionSelection.Presets(rules.PotionPresets));
        }
    }
}
