
using System.Security.Cryptography;

namespace GomImportCheck.Tests;

internal static class BatchScannerTests
{
    public static int Run(string work, string original)
    {
        string samples = Path.Combine(work, "三套验收版本");
        Sample(samples, "星汀", 82, 3, false, 300_000, 90, 1_500, false, false);
        Sample(samples, "远礁", 180, 7, false, 2_500_000_000, 2_000, 20_000_000, true, false);
        Sample(samples, "霁环", 900, 12, true, 900_000_000_000, 2_000_000, 900_000_000, false, true);

        string[] folders = [.. BatchScanner.ChildFolders(samples), original];
        Require(folders.Length == 4, "一级子文件夹应得到三个样例");
        var before = Hashes(original);
        var rows = BatchScanner.Scan(folders, Console.WriteLine);
        var after = Hashes(original);
        Require(before.SequenceEqual(after), "原件文件清单或 SHA-256 有变化");
        Require(rows.Count == 4 && rows.All(r => r.Scripts > 0),
            "应该列出四个可读版本");
        string[] sampleOrder = rows.Select(r => r.Name).Where(n => n is "星汀" or "远礁" or "霁环").ToArray();
        Require(sampleOrder.SequenceEqual(["星汀", "远礁", "霁环"]), "样例应优先排可搬且无英雄的版本");

        Expect("星汀", "像轻变", 82, 3, false, 0, 0);
        Expect("远礁", "像中变", 180, 7, false, 1, 0);
        Expect("霁环", "像超变", 900, 12, true, 0, 1);

        string csv = Path.Combine(work, "对比表.csv");
        BatchScanner.SaveCsv(csv, rows);
        Require(File.ReadAllLines(csv).Length == 5 && File.ReadAllBytes(csv).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }),
            "CSV 应含一个表头、四个版本及 UTF-8 BOM");
        try
        {
            BatchScanner.SaveCsv(Path.Combine(samples, "星汀", "拒绝写入.csv"), rows);
            throw new InvalidOperationException("把对比表写进原件应该被拒绝");
        }
        catch (UserException) { }

        Console.WriteLine($"原件 {before.Length} 个文件 SHA-256 前后一致");
        foreach (var row in rows)
            Console.WriteLine($"{row.Name}｜脚本 {row.Scripts}｜可自动搬 {row.Ready}%｜缺物品 {row.MissingItems}｜加密 {row.Encrypted}｜地图 {row.Maps}｜怪物 {row.Monsters}｜最高等级 {row.MaxLevel?.ToString() ?? "看不出"}｜转生 {row.Rebirths?.ToString() ?? "看不出"}｜英雄 {BatchScanner.Columns[9].Value(row)}｜{row.Kind}｜{row.Seconds} 秒｜{row.Evidence}");

        return 0;

        void Expect(string name, string kind, int level, int rebirths, bool heroes, int missing, int encrypted)
        {
            VersionComparison row = rows.Single(r => r.Name == name);
            Require(row.Kind == kind && row.MaxLevel == level && row.Rebirths == rebirths && row.Heroes == heroes &&
                row.MissingItems == missing && row.Encrypted == encrypted && row.Maps == 2 && row.Monsters == 2 && row.Scripts == 1,
                $"{name} 统计不符：{row}");
        }
    }

    private static void Sample(string parent, string title, int level, int rebirths, bool heroes,
        long experience, int attack, int hp, bool missing, bool encrypted)
    {
        string root = Path.Combine(parent, title);
        const string given = "潮针坠";
        Write("Mir200/Envir/MapInfo.txt", "[A10 星砂栈 0]\n[A11 浅雾坡 0]\n");
        Write("Mir200/Envir/Market_Def/潮堤-A10.txt",
            $"[@main]\n#ACT\nGIVE {(missing ? "无源砂尺" : given)} 1\n");
        Write("Mud2/DB/StdItems.csv", $"Idx,Name,StdMode,Shape,DC2\n1,{given},19,0,{attack}\n");
        Write("Mud2/DB/Monster.csv", $"Idx,Name,Lvl,HP,Exp\n1,潮步鸥,8,40,17\n2,云脊甲虫,19,{hp},29\n");
        Write("Mir200/Setup.ini", $"MaxPlayerLevel={level}\nMaxRebirth={rebirths}\nHeroEnabled={(heroes ? 1 : 0)}\n");
        Write("Mir200/Exps.ini", $"[Exp]\nLevel1=25\nLevel{level}={experience}\n");
        if (encrypted)
            File.WriteAllBytes(Path.Combine(root, "Mir200", "Envir", "Market_Def", "不可读-A10.txt"), new byte[200]);

        void Write(string file, string text)
        {
            string path = Path.Combine(root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, Samples.Utf8);
        }
    }

    private static (string Path, string Hash)[] Hashes(string root) =>
        Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Select(path =>
            {
                using var file = File.OpenRead(path);
                return (Path.GetRelativePath(root, path), Convert.ToHexString(SHA256.HashData(file)));
            }).ToArray();

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
