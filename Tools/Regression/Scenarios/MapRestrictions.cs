using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1606, "按图切换剑法、普通攻击和蓄力状态")]
    public static async Task<string> RestrictedBlades(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "剑法");
        await using (var lab = new Lab(root, path))
            await lab.Start(Lab.FirstPort, token, "storage-RestrictedBlades");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 6 && rows.All(row => row.StartsWith("通过 ")), string.Join("；", rows));
        return "两种地图规则各核对刺杀、半月和攻杀。普通攻击命中面前一格，状态与耗蓝正常";
    }

    private sealed class BladePlayer : PlayerObject
    {
        public readonly List<S.ObjectAttack> Swings = [];
        public int Ready, Hints;
        public override void Broadcast(Packet packet)
        {
            if (packet is S.ObjectAttack attack) Swings.Add(attack);
        }
        public override void Enqueue(Packet packet)
        {
            if (packet is S.SpellToggle { Spell: Spell.Slaying, CanUse: true }) Ready++;
        }
        public override void ReceiveChat(string text, ChatType type)
        {
            if (type == ChatType.Hint) Hints++;
        }
    }

    private sealed class BladeTarget() : MonsterObject(new MonsterInfo { Index = 961, Name = "BladeTarget" });

    internal static void RulesRestrictedBlades(Envir world, string report)
    {
        const string table = "blade-list", original = "blade-m2";
        Spell[] spells = [Spell.Thrusting, Spell.HalfMoon, Spell.Slaying];
        foreach (var spell in spells)
            if (!world.MagicInfoList.Any(m => m.Spell == spell))
                world.MagicInfoList.Add(new MagicInfo { Name = spell.ToString(), Spell = spell, Level1 = 1, BaseCost = 10 });
        MapParameters.SaveConfig(new() { [original] = new MapParameterRule { BlockedSpells = string.Join(",", spells) } });
        world.MapInfoList.Add(new MapInfo { FileName = table, Index = 962 });
        File.WriteAllLines(Path.Combine(Settings.ConfigPath, "MapRestrictions.txt"), spells.Select(s => $"{table}\t禁技能\t{s}"));
        typeof(MapParameters).Assembly.GetType("Server.MirEnvir.MapRestrictions", true)!
            .GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [world]);

        var rows = new List<string>();
        foreach (string file in new[] { original, table })
            foreach (var spell in spells)
                RecordContinuity(rows, file + " " + spell, () => TestBlade(file, spell));
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    private static void TestBlade(string file, Spell spell)
    {
        static Map Arena(string name)
        {
            var map = new Map(new MapInfo { FileName = name })
                { Width = 5, Height = 5, Cells = new Cell[5, 5], DoorIndex = new Door[5, 5] };
            for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++)
                map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            return map;
        }

        var open = Arena("blade-open");
        var blocked = Arena(file);
        var nodes = new LinkedList<MapObject>();
        var user = new BladePlayer
        {
            Info = new CharacterInfo { Name = "Blade", Level = 55, Heroes = [], AccountInfo = new AccountInfo() },
            Stats = new Stats { [Stat.HP] = 100, [Stat.MP] = 100, [Stat.MinDC] = 15, [Stat.MaxDC] = 15 },
            CurrentMap = open, CurrentLocation = new Point(2, 1), AMode = AttackMode.All, HP = 100, MP = 100
        };
        user.Info.Player = user;
        user.Info.Mount = new MountInfo(user);
        user.Account = user.Info.AccountInfo;
        user.Report = new Reporting(user);
        user.Node = nodes.AddLast(user);
        user.Info.Magics.Add(new UserMagic(spell) { Level = 3 });
        var target = new BladeTarget { CurrentMap = blocked, CurrentLocation = new Point(2, 2), HP = 100 };
        target.Node = nodes.AddLast(target);
        blocked.GetCell(target.CurrentLocation).Add(target);

        void Swing(Spell request)
        {
            user.ActionTime = user.AttackTime = 0;
            user.ActionList.Clear();
            user.Swings.Clear();
            user.Attack(MirDirection.Down, request);
        }
        void Charge()
        {
            int before = user.Ready;
            for (int i = 0; i < 128 && !user.Slaying; i++) Swing(Spell.None);
            Check.That(user.Slaying && user.Ready == before + 1, "正常图应收到新的攻杀蓄力");
        }

        if (spell == Spell.Slaying) Charge();
        else user.SpellToggle(spell, SpellToggleState.True);
        if (spell == Spell.Thrusting) Check.That(user.Info.Thrusting, "正常图打开刺杀");
        if (spell == Spell.HalfMoon) Check.That(user.Info.HalfMoon, "正常图打开半月");
        user.CurrentMap = blocked;
        for (int i = 0; i < 3; i++)
        {
            Swing(spell);
            Check.That(user.Swings is [{ Spell: Spell.None, Level: 0 }] && user.ActionTime > 0 &&
                user.ActionList.Count(a => a.Type == DelayedType.Damage && a.Params[0] == target && (int)a.Params[1] == 15) == 1,
                "应有一次普通攻击和对应伤害");
            Check.That(!user.Slaying && user.MP == 100, "普通攻击耗蓝或仍有攻杀蓄力");
        }
        Check.That(user.Hints <= 1, "不应逐刀提示");
        user.CurrentMap = open;
        if (spell == Spell.Slaying) Charge();
        Swing(spell);
        Check.That(user.Swings.Single().Spell == spell, "回到正常图按原剑法攻击");
    }

    [Scenario(1605, "地图死亡保护保留穿戴物，背包和金币分开结算")]
    public static async Task<string> MapEquipmentProtection(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        foreach (bool white in new[] { true, false })
        {
            string mode = white ? "white" : "insured";
            await using var lab = new Lab(root, Path.Combine(evidence, "地图保护-" + mode));
            await lab.Start(port, token, "death-table-" + mode);
            await lab.Stop();
            string configs = Path.Combine(lab.NodeDirectory(port), "Configs");
            File.WriteAllText(Path.Combine(configs, "MapRestrictions.txt"), "REGRESSION\t死亡保装备\n");
            if (white)
            {
                string rules = Path.Combine(configs, "PKRules.ini");
                File.WriteAllText(rules, File.ReadAllText(rules).Replace("ProtectBag=False", "ProtectBag=True"));
            }
            await lab.Start(port, token, "resume-node");
            var expected = new Dictionary<ulong, uint>();
            uint gold = white ? 87u : 100u;
            using (var a = await Join(1, port, false, token))
            using (var b = await Join(2, port, false, token))
            {
                foreach (var item in a.InitialEquipment.OfType<UserItem>().Concat(a.Bag.Values))
                    expected.Add(item.UniqueID, item.Count);
                Check.That(expected.Count == 5, mode + " 初始物品不齐");
                if (white) await Place(a, 18, 16, token);
                await a.Select(await OpenGuide(a, token), "@TestDeath", token);
                await a.Expect<S.Death>(token);
                await Task.WhenAll(a.Ping(token), b.Ping(token));
                Check.That(!b.HasBuffered<S.ObjectItem>(p => p.Name is "验收木剑" or "验收绑定手镯" or "验收项链") &&
                    !a.HasBuffered<S.Chat>(p => p.Message.Contains("死亡投保已生效")), mode + " 穿戴物或保险发生扣减");
                if (white)
                    await b.Expect<S.ObjectGold>(token, p => p.Gold == 13);
                else
                {
                    await b.Expect<S.ObjectItem>(token, p => p.Name.StartsWith("验收药水", StringComparison.Ordinal));
                    var lost = await a.Expect<S.DeleteItem>(token);
                    Check.That(a.InitialEquipment.OfType<UserItem>().All(i => i.UniqueID != lost.UniqueID) &&
                        expected.Remove(lost.UniqueID) && lost.Count == 1, "背包应掉一瓶药");
                }
                Check.That(a.Gold == gold && !a.HasBuffered<S.DeleteItem>(_ => true) &&
                    !b.HasBuffered<S.ObjectItem>(_ => true) && !b.HasBuffered<S.ObjectGold>(_ => true), mode + " 掉落账不符");
            }
            await lab.Stop();
            var saved = ReadAccounts(lab).Single(a => a.AccountID == "QaAccount001");
            var items = saved.Characters.Single().Items;
            Check.That(items.Length == expected.Count && items.All(i => expected.Remove(i.UniqueID, out uint count) && count == i.Count)
                && saved.Gold == gold, mode + " 存档编号、数量或余额不符");
        }
        return "白名保留装备和背包、掉落 13 金币，红名保留装备、掉落一瓶药且未消耗保险，存盘前后逐件相符";
    }
}
