using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1562, "M2 任务和 NPC 表格往返及逐行校验")]
    public static Task<string> EditorCsvTests(string root, string evidence, CancellationToken token)
    {
        var edit = Envir.Edit;
        var map = new MapInfo { Index = 8192, FileName = "测试地图" };
        var quest = new QuestInfo { Index = 8181, Name = "问路", GotoMessage = "东,西\"门\"\r\n路口", RequiredMinLevel = 12, RequiredMaxLevel = 48 };
        var npc = new NPCInfo { Index = 8182, FileName = "原文件", MapIndex = map.Index, Name = "向导,甲", Image = 7 };
        edit.MapInfoList.Add(map);
        edit.NPCInfoList.Add(npc);
        edit.QuestInfoList.Add(quest);
        try
        {
            int npcIndex = edit.NPCIndex, questIndex = edit.QuestIndex;
            string before = quest.ToText();
            quest.GotoMessage = "";
            QuestInfo.FromText(before);
            bool roundTrip = quest.GotoMessage == "东,西\"门\"\r\n路口" && quest.RequiredMinLevel == 12 && quest.RequiredMaxLevel == 48;
            QuestInfo.FromText("8181,其他,,0,a,,,,,abc,48,0,1");
            NPCInfo.FromText("8182,b,测试地图,4,5,路人,xx,2,False,0,False,True,1,2,False,0,0,1,2");
            Check.That(roundTrip && quest.Name == "问路" && quest.RequiredMinLevel == 12 && npc.Name == "向导,甲" && npc.Image == 7,
                $"往返 {roundTrip}，任务 {quest.Name} 等级 {quest.RequiredMinLevel}，NPC {npc.Name} 图号 {npc.Image}");
            string npcText = npc.ToText();
            npc.Name = "";
            NPCInfo.FromText(npcText);
            Check.That(npc.Name == "向导,甲" && npc.Image == 7, "NPC 名字或图号不一致");
            string file = Path.Combine(evidence, "任务表.csv");
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            File.WriteAllLines(file, [QuestInfo.CsvHeader, before, " ", "-1,旧表,,0,x,,,,,2,5,0,1,多余", "8181,旧表,,0,x,,,,,2,5,0,1"],
                System.Text.Encoding.GetEncoding(936));
            string report = EditorCsv.Import(file, QuestInfo.CsvHeader, QuestInfo.ImportRow);
            Check.That(report.Contains("已导入 2 行") && report.Contains("第 5 行") && report.Contains("13 列")
                && quest.Name == "旧表" && quest.RequiredMaxLevel == 5, report);
            Check.That(EditorCsv.ReadLines(file)[1].Contains("问路"), "中文表格读取不一致");
            Check.That(NPCInfo.FromText("-1,x,测试地图,4,5,路人,7,2,False,0,False,True,1,2,False,0,0,1,999") != null &&
                edit.NPCIndex == npcIndex && edit.QuestIndex == questIndex, "跳过的行不应占用编号");
        }
        finally
        {
            edit.MapInfoList.Remove(map);
            edit.NPCInfoList.Remove(npc);
            edit.QuestInfoList.Remove(quest);
        }
        return Task.FromResult("任务和 NPC 各列保持一致，未收的行保留原值");
    }
}