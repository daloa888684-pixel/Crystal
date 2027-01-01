
using GomImportCheck.Import;
using Regression;
using S = ServerPackets;

namespace GomImportCheck.Tests;

internal static class LightImportTests
{
    internal const string Shop = "星汀杂货";
    internal const string Bench = "归潮收集";
    internal const string Material = "听潮碎玉";
    internal const string Potion = "草露剂";
    internal const string Title = "浅湾巡守";

    public static string Version(string root, bool gaps)
    {
        string data = Path.Combine(root, "Mir200");
        for (int i = 0; i < 3; i++)
        {
            string id = new[] { "3", "0", "n0" }[i];
            string map = Path.Combine(data, "Map");
            Directory.CreateDirectory(map);
            File.WriteAllBytes(Path.Combine(map, id + ".map"), ImportSamples.Map(72, 72, (byte)i));
        }
        Write("Mir200/Envir/MapInfo.txt", "[3 浅湾驿 0]\n[0 磐沙岗 0]\n[n0 摇风谷 0]\n");
        Write("Mir200/Envir/StartPoint.txt", "3 30 30 0 5 0 0 0\n");
        Write("Mir200/Envir/Titles.txt", $"17|{Title}\n");

        var items = new List<string> { "Idx,Name,StdMode,Shape,Weight,Looks,DuraMax,DC,DC2,AC,AC2,Price,OverLap" };
        for (int i = 0; i < 30; i++)
        {
            int mode = i < 10 ? 5 : i < 20 ? 19 : 22;
            items.Add($"{i},潮痕器{i + 1},{mode},{(i < 10 ? 1 : 0)},1,{(i < 10 ? 30 : 210)},4000,1,{3 + i},0,0,{7 + i},0");
        }
        items.Add($"30,{Potion},0,0,1,200,1,0,0,20,0,4,1");
        items.Add($"31,{Material},42,0,1,223,1,0,0,0,0,2,1");
        Write("Mud2/DB/StdItems.csv", string.Join('\n', items) + "\n");

        var monsters = new List<string> { "Name,Race,RaceImg,Appr,Lvl,Exp,HP,DC,DCMAX,SPEED,HIT,WALK_SPD,ATTACK_SPD" };
        for (int i = 0; i < 20; i++)
        {
            string name = $"白沙雀{i + 1}";
            monsters.Add($"{name},51,11,20,{i + 1},{20 + 3 * i},{3 + i},0,1,1,1,60000,60000");
            Write($"Mir200/Envir/MonItems/{name}.txt", $"1/1 {Material}\n");
        }
        Write("Mud2/DB/Monster.csv", string.Join('\n', monsters) + "\n");
        Write("Mir200/Envir/MonGen.txt", "3 35 30 白沙雀1 0 1 30\n0 28 30 白沙雀2 1 1 30\nn0 29 26 白沙雀3 1 1 30\n");

        var npcs = new List<string>();
        Npc("浅湾杂货", Shop, 32, 30, $"""
            %100
            +0
            +5
            [@main]
            存货都在柜里。
            <买药/@buy> <卖回/@sell>
            [@buy]
            挑一件。
            [@sell]
            请放上物品。
            [goods]
            潮痕器1 20 1
            {Potion} 50 1
            """);
        Npc("岔石渡口", "岔石渡口", 30, 32, """
            [@main]
            <去磐沙岗/@过去>
            [@过去]
            #ACT
            MAPMOVE 0 30 30
            """);
        Npc("归潮收集", Bench, 32, 32, $"""
            [@main]
            <换草露/@换草露> <领取任务物资/@补给>
            [@换草露]
            #IF
            CHECKITEM {Material} 1
            #ACT
            TAKE {Material} 1
            GIVE {Potion} 1
            LOCALMESSAGE "换物结清" Hint
            [@补给]
            #IF
            NOT CHECK [201] 1
            #ACT
            SET [201] 1
            GIVE {Material} 1
            LOCALMESSAGE "补给已领" Hint
            """);
        Npc("薄锤", "薄锤", 31, 33, """
            [@main]
            <强化手持武器/@轻敲>
            [@轻敲]
            #ACT
            SETNEWITEMVALUE 1 7 + 1
            """);
        Npc("渡念", "渡念", 33, 32, """
            [@main]
            <转生一阶/@渡阶>
            [@渡阶]
            #ACT
            SETREBIRTH 1
            """);
        Npc("湾旗", "湾旗", 32, 31, $"""
            [@main]
            <领浅湾巡守/@领称号>
            [@领称号]
            #ACT
            CONFERTITLE {Title}
            """);
        for (int i = 0; i < 4; i++)
            Npc($"岸信{i + 1}", $"岸信{i + 1}", 28 + i, 28, "[@main]\n风标指向浅湾。\n");
        if (gaps)
        {
            ExtraPage("归潮收集", "<回收缺件/@回收缺件>", """
                [@回收缺件]
                #ACT
                TAKE 金币 7
                GIVE 未登记样品 1
                """);
            ExtraPage("薄锤", "<强化旧号/@强化旧号>", """
                [@强化旧号]
                #ACT
                CHANGEITEMADDVALUE -1 13 + 1
                """);
            ExtraPage("岸信1", "<攻沙留档/@攻沙留档>", """
                [@攻沙留档]
                #ACT
                MYSTERYSIEGEOPTION 1
                """);
        }
        Write("Mir200/Envir/Merchant.txt", string.Join('\n', npcs) + "\n");
        Write("Mir200/Exps.ini", "[Exp]\nLevel1=35\nLevel2=85\nLevel3=160\n");
        return root;

        void Npc(string file, string name, int x, int y, string script)
        {
            npcs.Add($"{file} 3 {x} {y} {name} 0 12 0");
            Write($"Mir200/Envir/Market_Def/{file}-3.txt", script + "\n");
        }

        void ExtraPage(string file, string link, string page)
        {
            string path = $"Mir200/Envir/Market_Def/{file}-3.txt";
            string original = File.ReadAllText(Path.Combine(root, path));
            string anchor = "[@main]\r\n";
            Write(path, original.Replace(anchor, anchor + link + "\r\n") + "\r\n" + page + "\r\n");
        }

        void Write(string path, string text)
        {
            string file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text.ReplaceLineEndings("\r\n"), Samples.Utf8);
        }
    }

    public static async Task<int> Run(string work, bool gaps = false)
    {
        string source = Version(Path.Combine(work, "合成轻变"), gaps);
        var scan = Scanner.Scan(source);
        Require(scan.ScriptFiles == 10 && scan.Database.ItemNames.Count == 32 && scan.Database.Monsters.Count == 20,
            "合成输入应包含十个 NPC、三十件装备、药材和二十种怪。");
        string target = Path.Combine(work, "自动搬入");
        using (var job = QuickFolders.Open(source, target, false))
        {
            int code = await QuickTrial.Run(job, (bot, ask, progress, token) => Account(bot, ask, progress, token, gaps));
            if (code != 0) return code;
        }
        var check = QuickTrial.Review(target);
        Require(check.Finished && check.Done.Any(s => s.Contains("换物和任务对账")),
            "一键转应完成首次进图及换物任务对账。");
        if (gaps)
        {
            string page = File.ReadAllText(Path.Combine(target, "搬入-1", ImportGaps.FileName));
            string quick = File.ReadAllText(Path.Combine(target, QuickTrial.ResultFile));
            Require(page.Contains("能直接用的页面") && page.Contains("停用的页面") &&
                page.Contains("已识别路径</dt><dd><strong>0</strong>") &&
                quick.Contains("搬入-1/还差什么.html"), "缺项页应列三种总账和一键转入口。");
            page = System.Net.WebUtility.HtmlDecode(page);
            int recycle = page.IndexOf("点回收缺件", StringComparison.Ordinal);
            int upgrade = page.IndexOf("点强化旧号", StringComparison.Ordinal);
            int siege = page.IndexOf("点攻沙留档", StringComparison.Ordinal);
            Require(recycle >= 0 && recycle < upgrade && upgrade < siege, "三处缺项应按回收、强化、攻沙排序。");
            Console.WriteLine("三处缺项全部列明，已识别的未完成扣费路径为 0。");
        }
        return 0;
    }

    private static async Task Account(Bot bot, Func<string, CancellationToken, Task<QuickHost.Reply>> ask,
        Action<string> progress, CancellationToken token, bool gaps)
    {
        progress("开始核对样例的称号、任务和回收。");
        await bot.Until(() => bot.Npcs.Values.Any(n => n.Name == Bench), token);
        var npc = bot.Npcs.Values.Single(n => n.Name == Bench);
        var titleNpc = bot.Npcs.Values.Single(n => n.Name == "湾旗");
        await bot.Call(titleNpc.ObjectID, token);
        await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains("@领称号")));
        await bot.Select(titleNpc.ObjectID, "@领称号", token);
        await bot.Expect<S.ObjectExtraUpdate>(token, r => r.ObjectID == bot.ObjectId && r.TitleName == Title);

        long beforeMaterial = bot.Bag.Values.Where(i => bot.Items.TryGetValue(i.ItemIndex, out var info) && info.Name == Material)
            .Sum(i => (long)i.Count);
        int potion = bot.Items.Values.Single(i => i.Name == Potion).Index;
        var initialPotion = await ask(potion.ToString(), token);
        var initial = (initialPotion.Gold, Material: beforeMaterial, Potion: initialPotion.Count);
        await Click("@补给", "补给已领");
        await bot.Until(() => bot.Items.Values.Any(i => i.Name == Material), token);
        int material = bot.Items.Values.Single(i => i.Name == Material).Index;
        var supplied = await Balance();
        Require(supplied == (initial.Gold, initial.Material + 1, initial.Potion), "任务只发一份原料。");
        await Click("@换草露", "换物结清");
        var traded = await Balance();
        Require(traded == (initial.Gold, initial.Material, initial.Potion + 1), "回收应扣一份原料并发一瓶药。");
        progress("换物和任务对账通过，金币一致，任务多一份原料，换物扣一份原料并发一瓶药。");
        if (gaps)
        {
            await Click("@回收缺件", ScriptConverter.StoppedMessage);
            Require(await Balance() == traded, "缺发放的回收页停用后，金币和物品账面应一致。");
            progress("缺件回收页已停用，金币及两个物品的账面前后一致。");
        }

        async Task Click(string page, string receipt)
        {
            await bot.Call(npc.ObjectID, token);
            await bot.Expect<S.NPCResponse>(token, r => r.Page.Any(l => l.Contains(page)));
            await bot.Select(npc.ObjectID, page, token);
            await bot.Expect<S.Chat>(token, p => p.Message.Contains(receipt));
        }

        async Task<(uint Gold, long Material, long Potion)> Balance()
        {
            var m = await ask(material.ToString(), token);
            var p = await ask(potion.ToString(), token);
            Require(m.Gold == bot.Gold && m.Gold == p.Gold, "客户端和服务端金币需一致。");
            return (m.Gold, m.Count, p.Count);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
