// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace ScriptCheckup.Tests;

public sealed record Sample(string Name, string Rule, bool Bad, Dictionary<string, List<string>> Files, bool Gbk)
{
    /// <summary>引擎要认得（Wanted 是真）或者还没认得这条命令，这段样例才算数。空的就是都算。</summary>
    public string Needs { get; init; } = "";
    public bool Wanted { get; init; } = true;
    public bool Fits(EngineHost engine) => Needs.Length == 0 || (engine.IsCommand(Needs, false) || engine.IsCommand(Needs, true)) == Wanted;

    /// <summary>这一处毛病说的那一行原文。</summary>
    public string? Line(Finding found)
    {
        string file = found.File.StartsWith("Envir\\") ? found.File[6..] : found.File;
        var lines = Files.GetValueOrDefault(file) ?? (file == $"NPCs\\{Name}.txt" ? Files.GetValueOrDefault(Samples.Default) : null);
        return lines != null && found.Line <= lines.Count ? lines[found.Line - 1] : null;
    }
}

public static class Samples
{
    /// <summary>没写文件名的样例，就是一个普通 NPC。</summary>
    public const string Default = "";

    public static List<Sample> Read()
    {
        var list = new List<Sample>();
        Sample? now = null;
        List<string>? file = null;
        foreach (string raw in Resource("样例.txt").Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (raw.StartsWith("=== "))
            {
                var parts = raw.Split(' ');
                bool bad = parts[2] == "会报";
                now = new Sample($"样例{parts[1]}_{parts[2]}{list.Count(s => s.Rule == parts[1] && s.Bad == bad) + 1}", parts[1], bad, [], parts.Contains("老编码"))
                {
                    Needs = parts.Select(p => p.Split('=')).FirstOrDefault(p => p.Length == 2 && p[0] is "要" or "没有")?[1] ?? "", Wanted = !parts.Any(p => p.StartsWith("没有=")),
                };
                list.Add(now);
                file = now.Files[Default] = [];
            }
            else if (raw.StartsWith("# ----")) now = null;
            else if (now != null && raw.StartsWith("@文件 ")) file = now.Files[raw[4..]] = [];
            else if (now != null && raw.Length > 0) file!.Add(raw.Replace('^', '\t').Replace("~", " "));
        }
        foreach (var sample in list)
            if (sample.Files[Default].Count == 0) sample.Files.Remove(Default);
            else if (!sample.Files[Default][0].StartsWith('[')) sample.Files[Default].Insert(0, "[@MAIN]");
        return list;
    }

    public static string Resource(string name)
    {
        using var stream = typeof(Samples).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>规则源码里写着的全部编号。</summary>
    public static HashSet<string> RuleIds() => typeof(Samples).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("规则/"))
        .SelectMany(n => Regex.Matches(Resource(n), "\"([1-7]\\d\\d)\"").Select(m => m.Groups[1].Value)).ToHashSet();

    public static ScanResult Scan(string server, string database, IEnumerable<Sample> samples)
    {
        Directory.CreateDirectory(Path.Combine(server, "Envir", "NPCs"));
        foreach (var sample in samples)
            foreach (var (name, lines) in sample.Files)
                Write(server, name == Default ? $"NPCs\\{sample.Name}.txt" : name, lines, sample.Gbk);
        // 数据库里每个 NPC 的脚本名就是样例名，没有的文件引擎不会去读
        File.Copy(Path.Combine(database, "Server.MirDB"), Path.Combine(server, "Server.MirDB"), true);
        return Scanner.Scan(server);
    }

    public static void Write(string server, string name, IEnumerable<string> lines, bool gbk = false)
    {
        string file = Path.Combine(server, "Envir", name.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, string.Join("\r\n", lines) + "\r\n", gbk ? Encoding.GetEncoding("GB18030") : new UTF8Encoding(false));
    }

    /// <summary>自己写的小数据库：两张地图、一只怪、几样东西，再给每段样例摆一个 NPC。</summary>
    public static void CreateDatabase(string folder) => CreateDatabase(folder, Read().Where(s => s.Files.ContainsKey(Default)).Select(s => s.Name).Append("普通"));

    /// <summary>给人看的样例服务端：几个 NPC，故意写错几处。</summary>
    public static void Demo(string server)
    {
        Directory.CreateDirectory(server);
        string? name = null;
        var lines = new List<string>();
        var names = new List<string>();
        foreach (string raw in (Resource("样例服务端.txt") + "\n@文件 完").Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (!raw.StartsWith("@文件 ")) { lines.Add(raw.Replace('^', '\t').Replace("~", " ")); continue; }
            if (name != null)
            {
                Write(server, name, lines, name.Contains("老编码"));
                if (name.StartsWith("NPCs\\") && !name.Contains("00Default")) names.Add(name["NPCs\\".Length..^4]);
            }
            name = raw[4..];
            lines.Clear();
        }
        CreateDatabase(server, names.Where(n => !n.Contains("没人用")));
    }

    private static void CreateDatabase(string folder, IEnumerable<string> npcs)
    {
        string before = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = folder;
            var world = Envir.Main;
            world.MapInfoList.AddRange([new MapInfo { Index = 1, FileName = "0", Title = "比奇省" }, new MapInfo { Index = 2, FileName = "3", Title = "盟重省" }]);
            world.MonsterInfoList.Add(new MonsterInfo { Index = 1, Name = "Hen" });
            world.ItemInfoList.AddRange([new ItemInfo { Index = 1, Name = "屠龙" }, new ItemInfo { Index = 2, Name = "祖玛头像" }, new ItemInfo { Index = 3, Name = "强效 药水" }]);
            int index = 0;
            foreach (string name in npcs)
                world.NPCInfoList.Add(new NPCInfo { Index = ++index, MapIndex = 1, FileName = name, Name = name });
            world.SaveDB();
        }
        finally { Environment.CurrentDirectory = before; }
    }
}
