using C = ClientPackets;
using static Regression.SampleBench;

namespace Regression;

internal static partial class Scenarios
{
    /// <summary>对照表上标了「跑」的触发：真去做一遍这件事，写「能用」的要跑到，写「不认」的一次都不该跑。</summary>
    [Scenario(913, "GOM 触发对照")]
    public static async Task<string> GomTriggerReference(string root, string evidence, CancellationToken token)
    {
        var rows = new List<(string Use, string Page, bool Runs)>();
        string section = "";
        foreach (string row in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "GomReference.txt")))
        {
            if (row.StartsWith("# ", StringComparison.Ordinal)) { section = row[2..]; continue; }
            string[] cells = row.Split('¦', StringSplitOptions.TrimEntries);
            if (!section.StartsWith("触发", StringComparison.Ordinal) || cells.Length < 5 || cells[4] is not ("跑" or "不跑")) continue;
            if (cells[1].StartsWith("[@", StringComparison.Ordinal)) rows.Add((cells[0], cells[1], cells[2].Length == 0 && cells[4] == "跑"));
            if (cells[2].StartsWith("[@", StringComparison.Ordinal)) rows.Add((cells[0], cells[2], true));
        }
        Directory.CreateDirectory(evidence);
        string pages = Path.Combine(evidence, "触发试页.txt");
        await File.WriteAllLinesAsync(pages, rows.Select((row, number) => $"; 接线：{row.Page.Replace("名称", "短时", StringComparison.Ordinal)} → CALCVAR GLOBAL 触{number} + 1")
            .Append("; 接线：[@_KillMob] → MOV S$杀的怪 <$KILLMONNAME>")
            .Append("; 接线：[@_Die] → GLOBALMESSAGE \"【杀】<$KILLER>\" System")
            .Append("; 接线：[@_AttackDamage] → MOV S$伤害 <$DAMAGE>")
            .Append("[@_CustomCommand(看变量)]\n#IF\n#ACT\nLOCALMESSAGE \"【变】<$STR(S$杀的怪)>，<$STR(S$伤害)>\" System\n\n")
            .Append("[@_CustomCommand(准备)]\n#IF\n#ACT\nADDCUSTOMBUFF 短时 2\nGIVESKILL FlamingSword 3\nGIVESKILL FireBall 3\nGIVESKILL TwinDrakeBlade 3\nGIVEMP 5000\n")
            .Append("[@_CustomCommand(快坏了)]\n#IF\n#ACT\nGIVE 木剑 1\nTAKEONITEM 木剑 武器\nCHANGEITEMDURA 武器 CURRENT = 1\n")
            .Append("[@_CustomCommand(养鸡)]\n#IF\n#ACT\nCHANGEATTACKMODE 全体\nSETONTIMER 1 1\nGIVEPET Hen 1 0\nCHANGESLAVELEVEL * + 1\n")
            .Append("[@_CustomCommand(杀鸡)]\n#IF\n#ACT\nCLEARPETS\nMOVE 3 330 330\n")
            .Append("[@_CustomCommand(放怪)]\n#IF\n#ACT\nMONGENEX 3 <$X_COORD> <$Y_COORD> BoneFighter 1 8\n")
            .Append("[@_CustomCommand(入会)]\n#IF\n#ACT\nADDTOGUILD 对照行会\n"), token);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", Path.GetFullPath(pages));
        try
        {
            await using var bench = await Open(root, evidence, "触发对照", token, 2);
            Bot hero = bench.Hero, mate = bench[1];
            List<string> wrong = [], changed = [];
            async Task Pack(Packet packet, Bot? bot = null)
            {
                await (bot ?? hero).Send(packet, token);
                await Task.Delay(700, token); // 换装、扔东西都有冷却
            }

            await Task.Delay(11000, token); // 刚上线十秒内不让小退
            await mate.Send(new C.LogOut(), token);
            await Task.Delay(500, token);
            mate = await bench.Rejoin(2);
            await bench.Do("等级", hero, 40);
            await bench.Do("组队", hero, mate);
            await bench.Do("打死", hero, "ZumaTaurus", 1);
            await bench.Say("@养鸡");
            await Task.Delay(2500, token);
            await bench.Say("@杀鸡");
            await bench.Say("大家好");
            await bench.Say("@准备");
            await bench.Say("@回城");

            await bench.Set(hero, 0, ("木剑", 1), ("强效太阳水", 2), ("回城卷", 1), ("RedOctagonalBox", 1));
            ulong sword = (await bench.See()).Bag.First(thing => thing.Name == "木剑").Id;
            await Pack(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword });
            await Pack(new C.RemoveItem { Grid = MirGridType.Inventory, To = 20, UniqueID = sword });
            await bench.Use("强效太阳水");
            await Pack(new C.DropItem { UniqueID = sword, Count = 1 });
            await Pack(new C.PickUp());
            ulong box = (await bench.See()).Bag.First(thing => thing.Name.Contains('盒') || thing.Name.Contains("Box")).Id;
            await hero.Use(box, token);
            await Task.Delay(700, token);
            await bench.Use("回城卷");

            await bench.Do("去", hero, "3", 330, 330);
            await bench.Do("去", mate, "3", 332, 330);
            await Task.Delay(1500, token);
            await Pack(new C.Inspect { ObjectID = mate.ObjectId });
            // 面对面交易
            await bench.Do("去", hero, "3", 330, 330);
            await bench.Do("去", mate, "3", 331, 330);
            await Pack(new C.Turn { Direction = MirDirection.Right });
            await Pack(new C.Turn { Direction = MirDirection.Left }, mate);
            await Pack(new C.ChangeTrade { AllowTrade = true }, mate);
            await Pack(new C.TradeRequest());
            await Pack(new C.TradeReply { AcceptInvite = true }, mate);
            await Pack(new C.TradeConfirm { Locked = true });
            await Pack(new C.TradeConfirm { Locked = true }, mate);
            await bench.Do("去", mate, "3", 332, 330);
            await Pack(new C.ChangeAMode { Mode = AttackMode.All });
            await hero.Walk(MirDirection.Right, token);
            await Task.Delay(700, token);
            for (int x = 400; ; x += 7) // 出安全区找一处空地，围上几只会还手的怪
                try { await bench.Do("去", hero, "3", x, 330); await bench.Do("去", mate, "3", x, 330); break; }
                catch (InvalidOperationException) when (x < 600) { }
            await bench.Say("@GAMEMASTER"); // 测试服的账号一上来怪不打，先关掉
            await bench.Say("@放怪");
            await Task.Delay(6000, token); // 先让怪打一会儿
            for (int hit = 0; hit < 16; hit++, await mate.Ping(token))
            {
                await Task.Delay(700, token);
                await hero.Attack((MirDirection)(hit % 8), token);
            }
            await bench.Say("@快坏了");
            for (int hit = 0; hit < 16; hit++, await mate.Ping(token))
            {
                await Task.Delay(700, token);
                await hero.Attack((MirDirection)(hit % 8), token);
            }
            await hero.Send(new C.SpellToggle { Spell = Spell.FlamingSword, canUse = SpellToggleState.True }, token);
            await Task.Delay(500, token);
            await Pack(new C.Magic { ObjectID = hero.ObjectId, Spell = Spell.FlamingSword, Direction = MirDirection.Right, Location = hero.Location });
            await bench.Do("复活", mate);
            await bench.Do("给", mate, "木剑", 5);
            await bench.Do("红名", mate, 300); // 红名死了必掉
            await bench.Do("杀人", hero, mate);
            string killer = await bench.Hear("【杀】");
            if (!killer.Contains(hero.Name, StringComparison.Ordinal)) wrong.Add("<$KILLER> 应当是杀人的那个，实际是 " + killer);
            await bench.Do("复活", mate);
            await bench.Do("建行会", hero, "对照行会");
            await bench.Say("@入会", mate);
            await bench.Leave(2);
            await Task.Delay(1500, token);

            await bench.Do("页", hero, "@_CustomCommand(看变量)");
            string shown = await bench.Hear("【变】");
            if (!System.Text.RegularExpressions.Regex.IsMatch(shown, @"【变】[^，<0]+，\d+")) wrong.Add("<$KILLMONNAME>、<$DAMAGE> 应当有字，实际是 " + shown);
            for (int number = 0; number < rows.Count; number++)
            {
                string count = await bench.Do("全服变量", "触" + number);
                bool ran = long.TryParse(count, out long times) && times > 0;
                if (ran != rows[number].Runs) (ran ? changed : wrong).Add($"{rows[number].Use} {rows[number].Page} 应当{(rows[number].Runs ? "会" : "不会")}跑，实际跑了 {count} 次");
            }
            await File.WriteAllLinesAsync(Path.Combine(evidence, "对照不符.txt"), wrong, token);
            await File.WriteAllLinesAsync(Path.Combine(evidence, "照抄的结果变了.txt"), changed, token); // 引擎后来认了的不算错
            Check.That(wrong.Count == 0, $"{rows.Count} 个触发里 {wrong.Count} 个对不上：" + string.Join("；", wrong.Take(5)));
            return $"{rows.Count} 个触发对照" + (changed.Count > 0 ? $"，原来不跑的有 {changed.Count} 个会跑了，表要更新：" + string.Join("；", changed.Take(5)) : "");
        }
        finally { Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", null); }
    }
}
