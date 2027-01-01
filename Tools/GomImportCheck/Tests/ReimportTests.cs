using System.Security.Cryptography;
using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class ReimportTests
{
    public static async Task<int> Run(string work)
    {
        Directory.CreateDirectory(work);
        string source = LightImportTests.Version(Path.Combine(work, "合成轻变"));
        string target = Path.Combine(work, "再搬验收");
        string server;
        bool onlineDenied = false;
        using (var first = QuickFolders.Open(source, target, false))
        {
            int result = await QuickTrial.Run(first, (_, _, _, _) =>
            {
                try { Reimport.Run(first, false, _ => { }); }
                catch (IOException ex) when (ex.Message.Contains("已停服")) { onlineDenied = true; }
                return Task.CompletedTask;
            });
            if (result != 0) return result;
            server = first.Server;
        }
        Require(onlineDenied, "模拟玩家在线时必须由服务端持锁拦住再搬。");
        Console.WriteLine("通过 真实试开和玩家在线互斥");

        const string dialogue = "Envir/NPCs/浅湾杂货-3.txt", drop = "Envir/Drops/白沙雀1.txt", rates = "Configs/ExpList.ini";
        string[] local = [dialogue, drop, rates];
        foreach (string path in local) File.AppendAllText(Path.Combine(server, path), "\r\n; 本地手改：" + path + "\r\n");
        Require(File.Exists(Path.Combine(server, "Server.MirADB")), "首次试走须留下实际玩家账号。");
        foreach (string path in new[] { "Guilds/测试行会.txt", "Conquests/测试沙城归属.txt", "Archive/玩家另存.MirCA" })
            Put(server, path, "受保护 " + path);
        var before = Snapshot(server);
        string beforeWorld = Envir.ReimportTemplateHash(Path.Combine(server, "Server.MirDB"));

        string sourceShop = Path.Combine(source, "Mir200/Envir/Market_Def/浅湾杂货-3.txt");
        File.WriteAllText(sourceShop, File.ReadAllText(sourceShop).Replace("存货都在柜里。", "第二次导入，存货表更新。"));
        File.AppendAllText(Path.Combine(source, "Mir200/Envir/Merchant.txt"), "岬灯 3 27 32 岬灯 0 12 0\r\n");
        Put(source, "Mir200/Envir/Market_Def/岬灯-3.txt", "[@main]\r\n新补的向导。\r\n");
        string items = Path.Combine(source, "Mud2/DB/StdItems.csv");
        File.WriteAllText(items, File.ReadAllText(items).Replace("4000,1,3,0,0,7,0", "4000,1,5,0,0,7,0"));

        using var finished = QuickFolders.OpenFinished(target);
        string resultPage = Reimport.Run(finished, false, Console.WriteLine);
        var after = Snapshot(server);
        Require(local.All(p => before[p] == after[p]), "三处手改须逐字保留。");
        Require(after.ContainsKey("Envir/NPCs/岬灯-3.txt"), "新增 NPC 脚本须补入。");
        Require(beforeWorld != Envir.ReimportTemplateHash(Path.Combine(server, "Server.MirDB")), "没手改的世界库须更新。");
        Require(before.Where(p => p.Key.StartsWith("Server.Mir") && p.Key != "Server.MirDB" ||
                p.Key.StartsWith("Guilds/") || p.Key.StartsWith("Conquests/") || p.Key.StartsWith("Archive/"))
            .All(p => after[p.Key] == p.Value), "账号、角色、行会和沙城归属须逐字不变。");
        string report = File.ReadAllText(resultPage);
        Require(report.Contains("两边都变了") && report.Contains("保留手改") &&
            File.ReadAllText(Path.Combine(Path.GetDirectoryName(resultPage)!, "新版候选", dialogue)).Contains("存货表更新"),
            "新版候选、两种手改状态和路径都须可核对。");
        Console.WriteLine("通过 三处手改、新 NPC 与世界库更新、冲突候选、玩家及行会沙城数据不变");

        Require(Reimport.Run(finished, true, Console.WriteLine) == resultPage, "撤回须返回同批报告。");
        var restored = Snapshot(server);
        Require(restored.Count == before.Count && before.All(p => restored.GetValueOrDefault(p.Key) == p.Value),
            "撤回须恢复再搬前的每个文件并去掉新补的文件。");
        Console.WriteLine($"通过 撤回后 {before.Count} 个文件的相对路径与 SHA-256 完全相同");

        var batch = Path.GetDirectoryName(resultPage)!;
        string id = Path.GetFileName(batch)["再搬-".Length..];
        finished.Put("再搬状态.json", System.Text.Json.JsonSerializer.Serialize(new { Pending = id }));
        File.WriteAllText(Path.Combine(server, ReimportOfflineLease.Pending), id);
        File.Copy(Path.Combine(batch, "待替换", "Server.MirDB"), Path.Combine(server, "Server.MirDB"), overwrite: true);
        Require(Reimport.Run(finished, true, Console.WriteLine) == resultPage, "应先恢复中断的批次。");
        restored = Snapshot(server);
        Require(restored.Count == before.Count && before.All(p => restored.GetValueOrDefault(p.Key) == p.Value),
            "掉电后半写入的批次须撤回至同一份文件状态。");
        Console.WriteLine("通过 半批写入后恢复");
        return 0;
    }

    private static Dictionary<string, string> Snapshot(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'), file =>
        {
            using var stream = File.OpenRead(file);
            return Convert.ToHexString(SHA256.HashData(stream));
        });

    private static void Put(string root, string path, string value)
    {
        string file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, value);
    }

    private static void Require(bool pass, string text)
    {
        if (!pass) throw new InvalidOperationException(text);
    }
}