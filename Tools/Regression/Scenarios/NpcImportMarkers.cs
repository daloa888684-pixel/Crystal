using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1567, "M2 和搬入工具按新增记号分配 NPC 编号")]
    public static Task<string> NpcImportMarkers(string root, string evidence, CancellationToken token)
    {
        var edit = Envir.Edit;
        var map = new MapInfo { Index = 9158, FileName = "搬入地图" };
        int previous = edit.NPCIndex, count = edit.NPCInfoList.Count;
        var existing = new NPCInfo { Index = ++edit.NPCIndex, Name = "原掌柜", MapIndex = map.Index };
        edit.MapInfoList.Add(map);
        edit.NPCInfoList.Add(existing);
        try
        {
            static string Row(string id, string name) =>
                $"{id},来客,搬入地图,31,32,{name},7,2,False,0,False,True,1,2,False,0,0,1,2";
            string marker = $"新{existing.Index}";
            string? error = NPCInfo.FromText(Row(marker, "来客甲"));
            bool added = error == null && edit.NPCInfoList.Count == count + 2
                && edit.NPCInfoList[^1].Name == "来客甲" && edit.NPCInfoList[^1].Index == previous + 2;
            string path = Path.Combine(evidence, "NPC.csv");
            string header = NPCInfo.CsvHeader.Replace("MapFileName,LocationX,LocationY", "Map,X,Y");
            File.WriteAllLines(path, [header, Row(marker, "来客乙"), "", Row("新0", "甲"), Row("新-1", "乙"),
                Row("新", "丙"), Row("新+1", "丁"), Row("坏编号", "戊"), Row("新2", "来客丙")]);
            string report = NPCInfo.ImportFile(path);
            Check.That(added && existing.Name == "原掌柜" && report.Contains("已导入 2 行")
                && Enumerable.Range(4, 5).All(n => report.Contains($"第 {n} 行未导入，编号"))
                && edit.NPCInfoList.Skip(count + 1).Select(n => n.Name).SequenceEqual(["来客甲", "来客乙", "来客丙"])
                && edit.NPCIndex == previous + 4, $"直接搬入 {error ?? "成功"}，表格 {report}");

            File.WriteAllLines(path, [header.Replace("Map,X,Y", "Map,Y,X"), Row("新3", "来客丁")]);
            Check.That(NPCInfo.ImportFile(path).Contains("第 1 行未导入")
                && edit.NPCIndex == previous + 4, "列顺序有误的文件不能分配编号");
            Check.That(NPCInfo.FromText(Row(existing.Index.ToString(), "旧号")) == null && existing.Name == "旧号"
                && NPCInfo.FromText(Row("-1", "来客丁")) == null && edit.NPCIndex == previous + 5,
                "数字编号更新和 -1 新增应沿用原来的处理");
        }
        finally
        {
            edit.NPCInfoList.RemoveRange(count, edit.NPCInfoList.Count - count);
            edit.NPCIndex = previous;
            edit.MapInfoList.Remove(map);
        }
        return Task.FromResult("直接搬入和 NPC 表格各自分配新编号，旧编号可更新，未收的行逐一说明");
    }
}
