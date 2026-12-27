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
            if (!section.StartsWith("触发", StringComparison.Ordinal) || cells.Length < 5 || cells[4] != "跑") continue;
            if (cells[1].StartsWith("[@", StringComparison.Ordinal)) rows.Add((cells[0], cells[1], cells[2].Length == 0));
            if (cells[2].StartsWith("[@", StringComparison.Ordinal)) rows.Add((cells[0], cells[2], true));
        }
        Directory.CreateDirectory(evidence);
        string pages = Path.Combine(evidence, "触发试页.txt");
        await File.WriteAllLinesAsync(pages, rows.Select((row, number) => $"; 接线：{row.Page} → CALCVAR GLOBAL 触{number} + 1")
            .Append("[@_CustomCommand(养鸡)]\n#IF\n#ACT\nCHANGEATTACKMODE 全体\nSETONTIMER 1 1\nGIVEPET Hen 1 0\nCHANGESLAVELEVEL * + 1\n")
            .Append("[@_CustomCommand(杀鸡)]\n#IF\n#ACT\nCLEARPETS\nMOVE 3 330 330\n")
            .Append("[@_CustomCommand(放怪)]\n#IF\n#ACT\nMONGENEX 3 <$X_COORD> <$Y_COORD> BoneFighter 1 8\n")
            .Append("[@_CustomCommand(入会)]\n#IF\n#ACT\nADDTOGUILD 对照行会\n"), token);
        Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", Path.GetFullPath(pages));
        try
        {
            await using var bench = await Open(root, evidence, "触发对照", token, 2);
            Bot hero = bench.Hero, mate = bench[1];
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
            await Pack(new C.ChangeAMode { Mode = AttackMode.All });
            await hero.Walk(MirDirection.Right, token);
            await Task.Delay(700, token);
            for (int x = 400; ; x += 7) // 出安全区找一处空地，围上几只会还手的怪
                try { await bench.Do("去", hero, "3", x, 330); await bench.Do("去", mate, "3", x, 330); break; }
                catch (InvalidOperationException) when (x < 600) { }
            await bench.Say("@GAMEMASTER"); // 测试服的账号一上来怪不打，先关掉
            await bench.Say("@放怪");
            await Task.Delay(6000, token); // 先让怪打一会儿
            for (int hit = 0; hit < 16; hit++)
            {
                await Task.Delay(700, token);
                await hero.Attack((MirDirection)(hit % 8), token);
            }
            await bench.Do("杀人", hero, mate);
            await bench.Do("复活", mate);
            await bench.Do("建行会", hero, "对照行会");
            await bench.Say("@入会", mate);
            await bench.Leave(2);
            await Task.Delay(1500, token);

            var wrong = new List<string>();
            for (int number = 0; number < rows.Count; number++)
            {
                string count = await bench.Do("全服变量", "触" + number);
                bool ran = long.TryParse(count, out long times) && times > 0;
                if (ran != rows[number].Runs) wrong.Add($"{rows[number].Use} {rows[number].Page} 应当{(rows[number].Runs ? "会" : "不会")}跑，实际跑了 {count} 次");
            }
            await File.WriteAllLinesAsync(Path.Combine(evidence, "对照不符.txt"), wrong, token);
            Check.That(wrong.Count == 0, $"{rows.Count} 个触发里 {wrong.Count} 个对不上：" + string.Join("；", wrong.Take(5)));
            return $"{rows.Count} 个触发对照";
        }
        finally { Environment.SetEnvironmentVariable("ENGINE_SAMPLE_PAGES", null); }
    }
}
