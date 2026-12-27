using Server;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(273, "脚本收取与材料核对")]
    public static async Task<string> MaterialAccounting(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        await lab.Start(port, token, "material-checks");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        await first.Chat("@CREATEGUILD QaMaterialGuild", token);
        await first.Expect<S.GuildStatus>(token, packet => packet.GuildName == "QaMaterialGuild");
        await lab.RequestConfiguration(port, "material-review", "QA-MATERIAL-OK", token);
        await Task.WhenAll(first.Ping(token), second.Ping(token));
        var source = File.ReadAllLines(Path.Combine(lab.NodeDirectory(port), "Envir", "NPCs", "QaMaterials.txt"));
        for (int i = 0; i < MaterialCosts.Length; i++)
            await first.Expect<S.Chat>(token, chat => chat.Message.Contains("收取失败"), 4);
        Check.That(!second.HasBuffered<S.Chat>(chat => chat.Message.Contains("收取失败")), "个人提示应只发给操作者");
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "材料核对停服异常");
        var rows = File.ReadAllLines(Path.Combine(evidence, "材料核对.txt")).ToList();
        var lines = File.ReadAllLines(Path.Combine(evidence, $"server-{port}.log"));
        for (int i = 0; i < MaterialCosts.Length; i++)
        {
            string key = MaterialCosts[i].Split(' ')[0];
            int row = Array.IndexOf(source, MaterialCosts[i] + " 2") + 1;
            bool logged = row > 0 && lines.Count(s => s.Contains("脚本报错｜") &&
                s.Contains($"QaMaterials.txt｜第 {row} 行｜{key}｜") && s.Contains("QaRole001") &&
                s.Contains($"[@QADEBIT{i}]", StringComparison.OrdinalIgnoreCase)) == 1;
            rows.Add((logged ? "通过 " : "失败 ") + key + " 原位置及上下文");
        }
        File.WriteAllLines(Path.Combine(evidence, "材料核对.txt"), rows);
        int bad = rows.Count(s => !s.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Count == 96, $"脚本材料核对 {rows.Count} 项，未通过 {bad} 项");
        return $"两端在线，{rows.Count} 项材料资格、收取结果及日志检查";
    }

    private static readonly string[] MaterialCosts =
    [
        "TAKEGOLD", "TAKECREDIT", "TAKEPEARLS", "TAKEGUILDGOLD", "TAKEITEM RegressionSword",
        "TAKE RegressionSword", "TAKESTORAGEITEM RegressionSword", "CHANGEEXP -", "TAKECURRENCY CREDITPOINT",
        "CREDITPOINT -", "GAMEPOINT -", "GAMEGIRD -", "GAMEDIAMOND -", "GAMEGLORY -", "GAMETOKEN -",
        "TAKEITEM RegressionSw*"
    ];

    internal static void InspectMaterials(Envir world, string report)
    {
        var rows = new List<string>();
        void Note(string label, bool ok) => rows.Add((ok ? "通过 " : "失败 ") + label);
        lock (world.Connections)
        {
            var p = world.GetCharacterInfo("QaRole001").Player;
            var bag = p.Info.Inventory;
            var store = p.Account.Storage;
            UserItem Sword() => world.CreateFreshItem(world.GetItemInfo("RegressionSword"));
            UserItem Potion() => world.CreateFreshItem(world.GetItemInfo("RegressionPotion"));
            var pages = new List<string>();
            var links = new List<string>();
            void Add(string key, string body)
            {
                links.Add($"<核对/@{key}>");
                pages.Add($"[@{key}]\n{body}\n");
            }
            for (int i = 0; i < MaterialCosts.Length; i++)
                Add("QaDebit" + i, $"#ACT\n{MaterialCosts[i]} 2\nSET [184] 1");
            Add("QaHas", "#IF\nCHECKITEM RegressionSword 1\n#ACT\nSET [184] 1");
            Add("QaNumbers", "#ACT\nGETITEMSNUMBER RegressionSword U411\nGETITEMCOUNT 0 RegressionSword U412\n" +
                "GETITEMCOUNT 4 RegressionSword U413\nGETSTORAGEITEMCOUNT RegressionSword U414");
            Add("QaChoose", "#ACT\nTAKEITEM RegressionSword 1\nSET [184] 1");
            Add("QaFromStore", "#ACT\nTAKESTORAGEITEM RegressionSword 1\nSET [184] 1");
            Add("QaIndependent", "#ACT\nTAKEGOLD 1\nSET [184] 1\n#IF\n#ACT\nSET [185] 1");
            Add("QaArgs", "#ACT\nTAKEGOLD\nSET [184] 1");
            Add("QaOtherwise", "#IF\nCHECKITEM RegressionSword 3\n#ELSEACT\nTAKEGOLD 1\nSET [184] 1");
            Add("QaExtra", "#ACT\nSETCUSTOMITEMLINE BOX1 0 5 251 0 Accuracy 准确");
            Add("QaLimit", "#ACT\nTAKEBAGITEM RegressionSword 1 1 0 0 0 U415");
            Add("QaForm", "#ACT\nTAKEGOLD 1\n#SAY\n<收取完毕/@QaDone>\n#IF\n#SAY\n<帮助/@QaHelp>");
            Add("QaDone", "#ACT\nSET [186] 1");
            Add("QaHelp", "#ACT\nSET [187] 1");
            File.WriteAllLines(Path.Combine(Settings.NPCPath, "QaMaterials.txt"), ["[@Main]", "#SAY", ..links, ..pages]);
            var script = NPCScript.GetOrAdd(0, "QaMaterials", NPCScriptType.Normal);
            bool Run(string key)
            {
                p.Info.Flags[184] = false;
                var page = script.NPCPages.Single(x => x.Key.Equals($"[@{key}]", StringComparison.OrdinalIgnoreCase));
                foreach (var segment in page.SegmentList) segment.Check(p);
                return p.Info.Flags[184];
            }
            long Count(string key)
            {
                Check.That(ScriptVars.TryParseVar(key, out var v), "测试变量读取");
                return ScriptVars.GetInt(p, v);
            }
            void Fill(int amount)
            {
                Array.Clear(bag);
                Array.Clear(store);
                for (int j = 0; j < amount; j++) { bag[j] = Sword(); store[j] = Sword(); }
                p.Account.Gold = p.Account.Credit = p.MyGuild.Gold = (uint)amount;
                p.Info.PearlCount = amount;
                p.Info.Experience = amount;
                Array.Fill(p.Info.CurrencyBalances, (long)amount);
            }
            long[] Amounts() => [p.Account.Gold, p.Account.Credit, p.Info.PearlCount, p.MyGuild.Gold,
                bag.Count(x => x != null), store.Count(x => x != null), p.Info.Experience, ..p.Info.CurrencyBalances];
            int[] slots = [0, 1, 2, 3, 4, 4, 5, 6, 7, 7, 8, 9, 10, 11, 9, 4];
            for (int i = 0; i < MaterialCosts.Length; i++)
            {
                Fill(1);
                long[] before = Amounts();
                Note(MaterialCosts[i] + " 不足", !Run("QaDebit" + i) && before.SequenceEqual(Amounts()));
                Fill(2);
                long[] expected = Amounts();
                expected[slots[i]] = 0;
                Note(MaterialCosts[i] + " 足额", Run("QaDebit" + i) && expected.SequenceEqual(Amounts()));
            }
            Fill(0);
            Note("仅中止当前段", !Run("QaIndependent") && p.Info.Flags[185]);
            Note("参数提示", !Run("QaArgs"));
            Note("否则分支", !Run("QaOtherwise"));
            p.NPCObjectID = p.CurrentMap.NPCs.First().ObjectID;
            script.Call(p, p.NPCObjectID, NPCScript.MainKey);
            script.Call(p, p.NPCObjectID, "[@QAFORM]");
            var choices = p.NPCPage.SegmentList;
            Note("本段不登记按钮", choices.Count == 2 && !p.NPCSuccess.ContainsKey(choices[0]) &&
                p.NPCSuccess.ContainsKey(choices[1]) && !p.NPCSpeech.Any(t => t.Contains("收取完毕")));
            script.Call(p, p.NPCObjectID, "[@QAHELP]");
            Note("独立段仍可选", !p.Info.Flags[186] && p.Info.Flags[187]);
            p.NPCPage = new NPCPage(NPCScript.RefineKey);
            RebirthTitleConfig.RebirthRules[1] = new RebirthRule { Level = 1, ItemName = "RegressionSword", ItemCount = 1 };
            foreach (var (kind, mark) in new (string, Action<UserItem>)[]
            {
                ("租赁", x => x.RentalInformation = new()), ("婚戒", x => x.WeddingRing = 1), ("封印", x => x.SealedInfo = new())
            })
            {
                Fill(1);
                mark(bag[0]);
                mark(store[0]);
                Note(kind + " 检查", !Run("QaHas"));
                Run("QaNumbers");
                Note(kind + " 数量", new[] { "U411", "U412", "U413", "U414" }.All(v => Count(v) == 0));
                Note(kind + " 转生", !p.CanRebirth());
                ItemBoxSystem.Open(p, "", "核对", "");
                ItemBoxSystem.Put(p, bag[0].UniqueID, false);
                Note(kind + " 物品框", ItemBoxSystem.GetBoxItem(p) == null);
                ItemBoxSystem.Close(p);
                p.DepositRefineItem(0, 0);
                Note(kind + " 升级", bag[0] != null && p.Info.Refine[0] == null);
                p.Info.Refine[0] = null;
                Fill(1);
                mark(bag[0]);
                mark(store[0]);
                Note(kind + " 收取", !Run("QaChoose") && bag[0] != null);
                Note(kind + " 仓库", !Run("QaFromStore") && store[0] != null);
            }
            Fill(1);
            Run("QaNumbers");
            Note("正常数量", new[] { "U411", "U412", "U413", "U414" }.All(v => Count(v) == 1));
            Note("正常资格", Run("QaHas") && p.CanRebirth());
            ItemBoxSystem.Open(p, "", "核对", "");
            ItemBoxSystem.Put(p, bag[0].UniqueID, false);
            Note("正常入框", ItemBoxSystem.GetBoxItem(p) == bag[0]);
            bag[0].WeddingRing = 1;
            Note("确认时复查", !ItemBoxSystem.TakeItem(p, "QaBox") && bag[0] != null);
            ItemBoxSystem.Close(p);
            Fill(1);
            p.DepositRefineItem(0, 0);
            Note("正常升级材料", bag[0] == null && p.Info.Refine[0] != null);
            p.Info.Refine[0] = null;
            foreach (var (kind, mark) in new (string, Action<UserItem>)[]
            {
                ("强化", x => x.StrengthenLevel = 1), ("宝石", x => x.GemCount = 1),
                ("镶嵌", x => x.Slots = [Potion()]), ("附加", x => x.AddedStats[Stat.HP] = 1)
            })
            {
                Fill(2);
                mark(bag[0]);
                mark(store[0]);
                Note(kind + " 普通优先", Run("QaChoose") && bag[0] != null && bag[1] == null);
                Note(kind + " 仓库普通优先", Run("QaFromStore") && store[0] != null && store[1] == null);
                Note(kind + " 最后可收", Run("QaChoose") && bag[0] == null);
            }
            Fill(2);
            ItemBoxSystem.Open(p, "", "核对", "");
            ItemBoxSystem.Put(p, bag[0].UniqueID, false);
            Run("QaExtra");
            ItemBoxSystem.Close(p);
            Note("有效自定义属性后收", Run("QaChoose") && bag[0] != null && bag[1] == null);
            Fill(2);
            bag[0].AddedStats[Stat.HP] = 1;
            Run("QaLimit");
            Note("限件回收普通优先", bag[0] != null && bag[1] == null && Count("U415") == 1);
            Fill(1);
            bag[1] = Potion();
            var table = StrengthenTable.Current;
            table.Enabled = table.PlayerCommand = true;
            table.AllowedMask = ushort.MaxValue;
            table.ProtectItemName = "RegressionPotion";
            table.ProtectCount = 1;
            var rule = table.GetRule(1);
            rule.Gold = rule.Credit = 1;
            rule.Rate = 100;
            rule.ItemName = "RegressionPotion";
            rule.ItemCount = 1;
            StrengthenSystem.Strengthen(p, bag[0].UniqueID, true);
            Note("强化材料和保护符同时检查", bag[0].StrengthenLevel == 0 && bag[1] != null &&
                p.Account.Gold == 1 && p.Account.Credit == 1);
            Fill(1);
            bag[1] = Potion();
            bag[2] = Potion();
            bag[1].SealedInfo = new();
            StrengthenSystem.Strengthen(p, bag[0].UniqueID, true);
            Note("强化材料资格", bag[0].StrengthenLevel == 0 && bag[2] != null && p.Account.Gold == 1);
            Fill(1);
            bag[1] = Potion();
            bag[2] = Potion();
            StrengthenSystem.Strengthen(p, bag[0].UniqueID, true);
            Note("强化成功保留保护符", bag[0].StrengthenLevel == 1 && bag[1] == null && bag[2] != null &&
                p.Account.Gold == 0 && p.Account.Credit == 0);
        }
        File.WriteAllLines(Path.Combine(report, "材料核对.txt"), rows);
    }
}
