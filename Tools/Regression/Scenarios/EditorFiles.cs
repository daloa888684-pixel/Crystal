using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1564, "M2 编辑保留附注、检测外部修改和兑换比率回读")]
    public static async Task<string> EditorFiles(string root, string evidence, CancellationToken token)
    {
        string folder = Path.Combine(evidence, "窗口保存");
        await using var lab = new Lab(root, folder);
        await lab.Start(Lab.FirstPort, token, "storage-EditorFiles");
        return File.ReadAllText(Path.Combine(folder, "结果.txt"));
    }

    internal static void RulesEditorFiles(Envir world, string report)
    {
        File.AppendAllText(CurrencySystem.ConfigPath, "\n;记录\n[附加]\n扩展=留着\n");
        var rules = CurrencySystem.Rules.ToArray();
        rules[0] = rules[0] with { Icon = 17 };
        CurrencySystem.Save(rules);
        var ini = File.ReadAllText(CurrencySystem.ConfigPath);
        File.WriteAllText(MapParameters.ConfigPath, """{"abc":{"DropPercent":120,"Note":{"x":17}}}""");
        var edit = MapParameters.ReadConfig();
        edit["abc"].DropPercent = 130;
        MapParameters.SaveConfig(edit);
        string json = File.ReadAllText(MapParameters.ConfigPath);
        bool kept = ini.Contains(";记录") && ini.Contains("扩展=留着") && ini.Contains("Icon=17") &&
            json.Contains("Note") && json.Contains("130");
        File.WriteAllText(Path.Combine(report, "结果.txt"), $"货币 {ini.Contains("扩展=留着")} 地图 {json.Contains("Note")}");
        Check.That(kept, "未保留附注");

        string file = Path.Combine(Settings.DropPath, "校验.txt");
        var first = new EditorFile(file);
        first.Write(file, ";一");
        first.Write(file, ";二");
        File.WriteAllText(file, ";外部");
        try { first.Write(file, "覆盖"); throw new Exception("未拦截冲突"); }
        catch (IOException) { Check.That(File.ReadAllText(file) == ";外部", "外部内容未保留"); }
        File.Delete(file);
        try { first.Write(file, "重建"); throw new Exception("未发现删除"); }
        catch (IOException) { Check.That(!File.Exists(file), "意外重建"); }
        world.ItemInfoList.Add(new ItemInfo { Name = "验收药" });
        var warnings = DropInfo.CheckEditorText(world, file, ";分类\n#CHILD 1/2 RANDOM (\n1/3 验收药 Q\n)\n1/2 Gold 0\n1/2 不存在物品\n1/0 验收药");
        Check.That(warnings.Count == 3 && warnings[0].Contains("第 5 行") && warnings[2].Contains("第 7 行"), string.Join(",", warnings));
        Settings.SaveShopRate(47);
        var setup = new InIReader(Path.Combine(Settings.ConfigPath, "Setup.ini"));
        Check.That(setup.ReadExisting("Database", "CredxGold") == "47", "商城比率未写入");
        File.WriteAllText(Path.Combine(report, "结果.txt"), "附注和扩展保留，连续保存、外改和删除检查通过，爆率行号和商城比率已核对");
    }
}