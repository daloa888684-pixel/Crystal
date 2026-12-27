// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;

namespace DropTool.Tests;

/// <summary>工具自己读的（带行号）和引擎 DropInfo.Load 读的比一比。</summary>
public static class Verify
{
    public static bool Same(DropTable table, out string why)
    {
        why = "";
        List<DropInfo> engine;
        try { engine = EngineHost.ReadFile(table.File).Drops; }
        catch (Exception error) { why = "引擎读这个文件出错：" + error.Message; return false; }
        if (table.NoPages) typeof(DropInfo).GetMethod("RefusePages", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [engine, table.File]);
        // 引擎读完会按物品类型排一次序，比的时候两边都按内容排
        var mine = table.Nodes.Select(Describe).Order(StringComparer.Ordinal).ToList();
        var theirs = engine.Select(Describe).Order(StringComparer.Ordinal).ToList();
        if (mine.SequenceEqual(theirs)) return true;
        why = $"工具 {mine.Count} 条，引擎 {theirs.Count} 条；只有工具有：{string.Join("、", mine.Except(theirs).Take(3))}；只有引擎有：{string.Join("、", theirs.Except(mine).Take(3))}";
        return false;
    }

    private static string Describe(DropNode n) => $"{n.Chance}|{n.Item?.Index}|{n.Gold}|{n.Quest}|{n.Page?.Page}|{n.Group}[{string.Join(",", n.Children.Select(Describe))}]";
    private static string Describe(DropInfo d) => $"{d.Chance}|{d.Item?.Index}|{d.Gold}|{d.QuestRequired}|{d.Page}|{(d.GroupedDrop == null ? "" : d.GroupedDrop.Random ? "Random" : d.GroupedDrop.First ? "First" : "All")}[{(d.GroupedDrop == null ? "" : string.Join(",", d.GroupedDrop.Select(Describe)))}]";

    public static void EngineLoad(string type) => typeof(Envir).Assembly.GetType(type)!.GetMethod("Load", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, [])!.Invoke(null, null);

    /// <summary>让引擎真的载入这个服务端的 00Default.txt，爆率页就能真的跑。</summary>
    public static void EngineScripts(string server)
    {
        foreach (string file in Directory.EnumerateFiles(Path.Combine(server, "Envir"), "*.txt", SearchOption.AllDirectories))
        {
            string target = Path.Combine(global::Server.Settings.EnvirPath, Path.GetRelativePath(Path.Combine(server, "Envir"), file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
        Envir.Main.DefaultNPC = global::Server.MirObjects.NPCScript.GetOrAdd((uint)Random.Shared.Next(1000000, 1999999), global::Server.Settings.DefaultNPCFilename, global::Server.MirObjects.NPCScriptType.AutoPlayer);
    }

    /// <summary>换掉引擎正在用的每日限爆表。</summary>
    public static void EngineLimits(IReadOnlyDictionary<string, int> limits) => typeof(Envir).Assembly.GetType("Server.MirEnvir.DropVisibility")!
        .GetField("_limits", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new Dictionary<string, int>(limits, StringComparer.OrdinalIgnoreCase));

    public static int Server(string folder, string report = "")
    {
        var watch = Stopwatch.StartNew();
        var world = World.Load(folder, Console.WriteLine);
        Console.WriteLine($"物品 {world.Items.Count}，怪物 {world.Monsters.Count}，爆率表 {world.Tables.Count}，文件 {world.Files.Count}，读完用了 {watch.Elapsed.TotalSeconds:0.0} 秒");
        int bad = 0;
        foreach (var table in world.Tables.Where(t => t.Kind != TableKind.Dragon))
            if (!Same(table, out string why)) { bad++; if (bad <= 20) Console.WriteLine($"{table.File}：{why}"); }
        Console.WriteLine(bad == 0 ? $"全部 {world.Tables.Count} 张表和引擎读出来的一样" : $"{bad} 张表对不上");
        watch.Restart();
        var issues = Checker.Run(world, new HighOdds(), new Rates { Global = world.DropRate });
        Console.WriteLine($"检查用了 {watch.Elapsed.TotalSeconds:0.0} 秒：" + string.Join("，", issues.GroupBy(i => i.Kind).Select(g => $"{g.Key} {g.Count()}")));
        if (report.Length > 0) File.WriteAllText(report, Checker.Report(world, issues));
        return bad == 0 ? 0 : 1;
    }
}
