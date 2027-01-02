using Server;
using Server.MirDatabase;

namespace GomImportCheck.Tests;

internal static class DropDividerTests
{
    internal static void Run(string work, Action<string, bool, string> check)
    {
        string version = Path.Combine(work, "爆率分隔线");
        Samples.Create(version);
        string name = "MonItems/样例鹿.txt";
        string source = Path.Combine(version, "Mir200", "Envir", name);
        string original = File.ReadAllText(source, Samples.Gbk);
        File.WriteAllText(source, "'-----10\n'-----11-12\n'-----\n" +
            "'-----不是编号\n" + original, Samples.Gbk);

        var scan = Scanner.Scan(version);
        string output = scan.Output["Envir/Drops/样例鹿.txt"];
        check("旧编号分隔线只写注释",
            output.StartsWith(";'-----10\r\n;'-----11-12\r\n;'-----\r\n", StringComparison.Ordinal), "");
        check("相似的未知行仍然报错", output.Contains("; [不支持] '-----不是编号"), "");
        check("未登记物品仍然报错", output.Contains("; [不支持] 1/3 没有的物品"), "");

        using var engine = new Engine();
        engine.AddNames(scan.Database.ItemNames, []);
        string path = Path.Combine(engine.Sandbox, "样例鹿.txt");
        File.WriteAllText(path, output, Samples.Utf8);
        while (MessageQueue.Instance.MessageLog.TryDequeue(out _)) { }
        var drops = new List<DropInfo>();
        DropInfo.Load(drops, "样例鹿", path);
        check("引擎读取原有的四条有效爆率", drops.Count == 4 && MessageQueue.Instance.MessageLog.IsEmpty, $"{drops.Count} 条");
    }
}
