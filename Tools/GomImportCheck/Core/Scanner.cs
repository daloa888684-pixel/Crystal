using System.Text;
using System.Text.RegularExpressions;

namespace GomImportCheck;

/// <summary>整个流程：读版本 → 检查和改写 → 让引擎载入改好的脚本再验一遍。全程不写版本文件夹。</summary>
public static class Scanner
{
    private static readonly object Gate = new();

    /// <param name="pictures">自己从补丁里导出来的图片，按图库分文件夹放。可以不给。</param>
    public static ScanResult Scan(string folder, Action<string>? progress = null, string? pictures = null)
    {
        // 引擎用全局状态，同一时间只能扫一个
        lock (Gate) return Run(folder, progress ?? (_ => { }), pictures, true);
    }

    /// <summary>别的也要用引擎全局状态的活，和扫描排队做。</summary>
    internal static T Alone<T>(Func<T> work) { lock (Gate) return work(); }

    // 搬入时还要算上底板保留的地图、物品和出生点，只在最终数据上读一次地形。
    internal static ScanResult ForImport(string folder, Action<string> progress, string? pictures, string server)
    {
        lock (Gate) return Run(folder, progress, pictures, false, server);
    }

    private static ScanResult Run(string folder, Action<string> progress, string? pictures, bool readOnly, string? server = null)
    {
        progress("找版本文件…");
        var version = new GameVersion(folder);
        progress("读数据库…");
        var result = new ScanResult { Version = version, Database = new GomDatabase(version) };
        result.Warnings.AddRange(version.Problems);
        result.Pictures = new(version.Find(DialogPictures.ListFile) is { } list ? TextFile.Read(list, DialogPictures.ListFile, false).Lines : [], pictures);
        if (version.OtherEnvirs.Count > 0)
            result.Warnings.Add($"这里面不止一个 Envir，这次扫的是 {Path.GetRelativePath(version.Root, version.Envir)}，没扫：{string.Join("、", version.OtherEnvirs.Take(5))}");
        if (result.Database.Duplicates.Count > 0)
            result.Warnings.Add($"物品数据库里有 {result.Database.Duplicates.Count} 个重名物品（{string.Join("、", result.Database.Duplicates.Distinct().Take(5))}），引擎按名字找物品，重名的会找不准");

        using var engine = new Engine();
        Panels(engine, null); // 上一次扫描打开过的关回去，不然每个页名引擎都说认得
        var data = new DataConverter(engine, result);
        data.ReadMaps();
        var rewriter = new Rewriter(engine, data.Maps, result.Pictures);
        result.Purpose = rewriter.Purpose;
        progress("检查脚本…");
        var scripts = new ScriptConverter(engine, rewriter, result, data.Maps);
        scripts.Read();
        scripts.Convert(server);
        progress("检查地图、刷怪、爆率…");
        data.ConvertMaps();
        data.ConvertSpawns();
        data.ConvertNpcs(scripts.Rate);
        data.ConvertDrops();
        OtherFiles(result);
        AddVariables(result, rewriter);
        progress("让引擎把改好的脚本载入一遍…");
        Verify(engine, result, progress);
        scripts.CheckNpcLinks();
        if (readOnly) result.Checks.Inspect(result);
        result.Pitfalls = Pitfalls.Find(result);
        if (result.ScriptFiles == 0 && result.Encrypted.Count == 0) result.Warnings.Add("Market_Def、QuestDiary 这些文件夹里没有读到脚本，确认一下拖的是不是完整的版本");
        return result;
    }

    private static void AddVariables(ScanResult result, Rewriter rewriter)
    {
        foreach (var (from, to) in rewriter.Variables)
            result.Changes.Add(new("", "（全部脚本）", 0, from, to, $"GOM 的 {from[0]} 变量{Rewriter.VariableMeaning(from[0])}，换成引擎的 {to}，清零的命令补在上线/每天/开服触发里", from[0] is 'P' or 'M'));
        foreach (var (from, to) in rewriter.RobotVariables.OrderBy(v => v.Key))
            result.Changes.Add(new("", "（机器人脚本）", 0, from, to, "机器人没有玩家，变量放到全局里", false));
    }

    /// <summary>GOM 还有些配置表，这个工具不处理，但不能装作没看见。</summary>
    private static void OtherFiles(ScanResult result)
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["MakeItem.txt"] = "打造配方", ["UnbindList.txt"] = "捆绑物品拆包", ["ItemBindAccount.txt"] = "物品绑定", ["DisableMakeItem.txt"] = "禁止打造", ["MonDropLimitList.txt"] = "限爆表",
            ["ShopItemList.txt"] = "商铺物品", ["Command.ini"] = "GM 命令名", ["String.ini"] = "系统提示文字", ["!Setup.txt"] = "引擎参数", ["Exps.ini"] = "升级经验", ["MonSayMsg.txt"] = "怪物说话",
            ["ItemDescList.txt"] = "物品说明", ["SuitItemList.txt"] = "套装", ["GroupItemList.txt"] = "套装", ["TitleList.txt"] = "称号", ["UserCmd.txt"] = "",
        };
        foreach (string folder in new[] { result.Version.Envir, Path.GetDirectoryName(result.Version.Envir)! }.Distinct())
            foreach (string path in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { IgnoreInaccessible = true }))
                if (known.GetValueOrDefault(Path.GetFileName(path), "") is { Length: > 0 } what) result.NotChecked.Add($"{Path.GetFileName(path)}（{what}）");
        foreach (string name in new[] { "Castle", "Mon_Def", "MonUseItems" })
            if (result.Version.Files.Any(f => f.Name.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase)))
                result.NotChecked.Add(name switch { "Castle" => "Castle 文件夹（沙城配置）", "MonUseItems" => "MonUseItems 文件夹（人形怪装备）", _ => "Mon_Def 文件夹（怪物脚本）" });
    }

    private static void Verify(Engine engine, ScanResult result, Action<string> progress)
    {
        foreach (var (name, content) in result.Output)
        {
            if (!name.StartsWith("Envir/")) continue;
            string path = Path.Combine(engine.Sandbox, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // 引用路径写的是 Windows 的反斜杠；这个检查也会在 Linux 上跑测试
            string local = Path.DirectorySeparatorChar == '\\' ? content : Regex.Replace(content, @"(?m)^#INCLUDE \[[^\]]+\]", m => m.Value.Replace('\\', '/'));
            File.WriteAllText(path, local, new UTF8Encoding(false));
        }
        // 面板的内容页没有别的页点过去，引擎开着面板才收
        Panels(engine, result.Output.GetValueOrDefault(ScriptConverter.PanelFile));
        try { LoadAll(engine, result, progress); }
        finally { Panels(engine, null); }
    }

    private static void Panels(Engine engine, string? config)
    {
        string path = Path.Combine(engine.Sandbox, "Configs", "ScriptPanels.ini");
        File.Delete(path);
        if (config != null) File.WriteAllText(path, config, new UTF8Encoding(false));
        Server.MirEnvir.ScriptPanels.Load();
    }

    private static void LoadAll(Engine engine, ScanResult result, Action<string> progress)
    {
        engine.AddNames(result.Database.ItemNames, result.Database.Monsters);
        var missing = result.Missing.Where(m => m.Kind == "物品").Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var npcs = result.Output.Keys.Where(k => k.StartsWith("Envir/NPCs/", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (string name in npcs)
        {
            if (result.LoadedScripts % 100 == 0) progress($"让引擎把改好的脚本载入一遍… {result.LoadedScripts:N0} / {npcs.Count:N0}");
            string script = name["Envir/NPCs/".Length..^4];
            var (pages, messages) = engine.Load(script.Replace('/', Path.DirectorySeparatorChar), script.Equals("00Default", StringComparison.OrdinalIgnoreCase));
            result.LoadedScripts++;
            foreach (string message in messages.Distinct())
            {
                // 没有数据库时查不到物品是必然的；数据库里真没有的已经列在“找不到的东西”里
                if (message.Contains("找不到物品") && (result.Database.ItemNames.Count == 0 || missing.Any(message.Contains))) continue;
                result.LoadProblems.Add((script, Regex.Replace(message.Replace(engine.Sandbox, ""), @"^[\\/]+", "")));
            }
            if (pages == 0 && result.Output[name].Contains("[@")) result.LoadProblems.Add((script, "引擎载入后一个页面都没有"));
        }
        if (result.Output.ContainsKey("Envir/Robot_def/RobotManage.txt") && engine.CheckRobots() is { Length: > 0 } problem) result.LoadProblems.Add(("RobotManage", problem));
    }
}
