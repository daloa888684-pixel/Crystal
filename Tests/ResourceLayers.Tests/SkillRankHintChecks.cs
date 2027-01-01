using Client.MirScenes;
using S = ServerPackets;
using Field = SkillRankSettings.Field;

internal static class SkillRankHintChecks
{
    public static void Run()
    {
        int checks = 0;
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
            checks++;
        }

        var settings = new SkillRankSettings();
        settings.TryAdd(Field.Cooldown, [5500, 4250, 3200, 2100]);
        settings.TryAdd(Field.Distance, [2, 4, 6, 8]);
        settings.TryAdd(Field.Damage, [0, 4, 9, 16]);
        settings.TryAdd(Field.Radius, [0, 1, 2, 3]);
        var line = new SkillRankSettings();
        line.TryAdd(Field.Length, [2, 3, 4, 5]);
        var packet = new S.UserInformation
        {
            Name = "法师", GlobalFastRun = true,
            Magics =
            [
                new ClientMagic { Name = "冰咆哮", Spell = Spell.IceStorm, Delay = 5500, Range = 2 },
                new ClientMagic { Name = "治愈术", Spell = Spell.Healing, Range = 9, Delay = 1800 }
            ]
        };
        S.UserInformation Receive(byte[] first)
        {
            byte[] next = new S.KeepAlive().GetDeliveryBytes(false);
            byte[] bytes = [.. first, .. next];
            var info = (S.UserInformation)Packet.ReadServerFrame(bytes, 0, first.Length);
            Check(Packet.ReadServerFrame(bytes, first.Length, next.Length) is S.KeepAlive, "后一帧应保持独立");
            return info;
        }

        byte[] empty = packet.GetDeliveryBytes(false);
        Check(empty[^1] == 0, "未设置技能分重时也要写出零计数");
        var decoded = Receive(empty);
        Check(decoded.GlobalFastRun && decoded.SkillRanks == null && decoded.Magics.Count == 2, "带零计数的空表应沿用原技能");
        packet.SkillRanks = new Dictionary<Spell, SkillRankSettings>();
        Check(empty.SequenceEqual(packet.GetDeliveryBytes(false)), "空集合与未设置写法一致");

        // 旧服在 GlobalFastRun 后直接结束这一帧。
        byte[] legacy = empty[..^1];
        BitConverter.TryWriteBytes(legacy, (ushort)legacy.Length);
        var old = Receive(legacy);
        Check(old.GlobalFastRun && old.SkillRanks == null && old.Magics.Count == 2, "旧服字段或下一包被误读");
        packet.SkillRanks = new Dictionary<Spell, SkillRankSettings> { [Spell.IceStorm] = settings, [Spell.Lightning] = line };
        var info = Receive(packet.GetDeliveryBytes(false));
        Check(info.GlobalFastRun && info.SkillRanks.Count == 2 && info.Magics[1].Name == "治愈术", "技能记录错位");
        var skill = info.Magics[0];
        for (byte level = 0; level <= 3; level++)
        {
            skill.Level = level;
            skill.Delay = new[] { 5500, 4250, 3200, 2100 }[level];
            SkillRankHints.Apply(skill, info.SkillRanks);
            string list = SkillRankHints.Details(skill, true);
            string bar = SkillRankHints.Details(skill, false);
            Check(skill.Range == 2 + 2 * level && bar.Contains($"施法距离 {skill.Range} 格"), "施法距离没有跟升重变化");
            Check(bar.Contains($"作用范围 {1 + 2 * level}×{1 + 2 * level} 格"), "半径没有换成完整范围");
            Check(bar.Contains("本重额外伤害 +" + new[] { 0, 4, 9, 16 }[level]), "本重额外伤害不符");
            Check(list.Replace("\n技能冷却 " + SkillRankHints.Cooldown(skill), "") == bar && !bar.Contains("冷却"), "技能条与 F11 提示不同");
        }
        skill.CastTime = 321;
        skill.Delay = 1100;
        Check(MapControl.SkillCoolingDown(skill, 1420) && !MapControl.SkillCoolingDown(skill, 1421), "分重冷却应到点立即可用");
        skill.Delay = 0;
        Check(!MapControl.SkillCoolingDown(skill, 321), "零冷却不应额外等待");
        skill.Delay = 1100;
        Check(SkillRankHints.Cooldown(skill) == "1100 毫秒" && SkillRankHints.Details(skill, true).Contains("1100 毫秒"), "减冷却后显示旧值");
        var fresh = new ClientMagic { Spell = Spell.Lightning, Level = 3, Range = 9 };
        SkillRankHints.Apply(fresh, info.SkillRanks);
        Check(SkillRankHints.Details(fresh, true) == "\n直线长度 5 格" && fresh.Range == 9, "新学技能或未填写项错误");
        var other = info.Magics[1];
        SkillRankHints.Apply(other, info.SkillRanks);
        Check(SkillRankHints.Details(other, true) == "" && other.Range == 9, "未配置技能不应增加提示");
        Check(MapControl.SkillCoolingDown(other, other.CastTime + other.Delay), "未配置技能应沿用原判断");
        SkillRankHints.Apply(skill, null);
        Check(SkillRankHints.Details(skill, true) == "", "切换旧服后提示残留");
        Console.WriteLine($"分重同步和技能提示通过 {checks} 项");
    }
}
