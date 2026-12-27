using EngineConsole;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1412, "控制台备份和还原运行数据整套")]
    public static Task<string> ConsoleBackups(string root, string evidence, CancellationToken token)
    {
        string server = Path.Combine(evidence, "控制台备份区");
        Directory.CreateDirectory(server);
        string[] running = ["Server.MirADB", "Server.MirItemDetails.json", "Server.MirChatBans.json", "Server.MirScriptVars.json", "Server.MirDailyDate.txt", "Guilds/0.mgd",
            "Conquests/1.mcd", "Conquests/1.script-war.json", "Envir/Goods/3.msd", "Envir/RecyclePlayers/7.ini"];
        foreach (string file in running.Append("Server.MirDB").Append("Configs/Setup.ini").Append("Configs/DuelArenas.json")) Write(file, "旧 " + file);
        Write("Guilds/备注.txt", "不备份");

        var data = new ConsoleData(server);
        Check.That(data.SelectBackupFiles(false, false, true, false, false).Order().SequenceEqual(running.Order()), "选账号时没有带上整套运行数据");
        Check.That(data.SelectBackupFiles(false, true, false, false, false).SequenceEqual(["Configs/DuelArenas.json"]), "功能配置没有带上 json");
        string archive = data.CreateArchive(data.SelectBackupFiles(true, true, true, true, false));

        // 备份以后又玩了一阵：改了存档，多建了一个行会，二手货卖空了。
        foreach (string file in running) Write(file, "新 " + file);
        Write("Guilds/1.mgd", "新行会");
        Write("Server.MirDungeon.json", "新文件");
        File.Delete(Full("Envir/Goods/3.msd"));
        Directory.Delete(Full("Envir/Goods"));
        string rollback = data.RestoreArchive(archive)!;
        Check.That(running.All(file => Read(file) == "旧 " + file) && !File.Exists(Full("Guilds/1.mgd")) && !File.Exists(Full("Server.MirDungeon.json")) &&
            File.Exists(Full("Guilds/备注.txt")), "还原以后新旧文件混在一起");

        data.RestoreArchive(rollback);
        Check.That(Read("Guilds/1.mgd") == "新行会" && Read("Server.MirDungeon.json") == "新文件" && Read("Server.MirADB") == "新 Server.MirADB" &&
            !File.Exists(Full("Envir/Goods/3.msd")), "用还原前备份没有回到还原前");

        string settings = data.CreateArchive(["Configs/Setup.ini"]);
        Write("Configs/Setup.ini", "改过");
        data.RestoreArchive(settings);
        Check.That(Read("Configs/Setup.ini") == "旧 Configs/Setup.ini" && File.Exists(Full("Guilds/1.mgd")), "只还原配置时动了运行数据");

        // 备份之后才有的记录，旁边引擎留的 .bak 也要退回，不然开服时会从它读回来。
        Write("Server.MirDungeon.json", "新文件");
        Write("Server.MirDungeon.json.bak", "新文件");
        data.RestoreArchive(archive);
        Check.That(!File.Exists(Full("Server.MirDungeon.json")) && !File.Exists(Full("Server.MirDungeon.json.bak")), "备份之后才有的记录还能从 .bak 读回来");

        // 存盘存到一半断电：标记、新旧文件都还在。
        string batch = "." + Guid.NewGuid().ToString("N");
        string[] leftovers = ["Server.MirADB.pending", $"Server.MirADB{batch}.old", $"Guilds/0.mgd{batch}.old", $"Conquests/1.mcd{batch}.tmp"];
        foreach (string file in leftovers) Write(file, "半途 " + file);
        Write("Server.MirADB", "半途");
        Check.That(data.SaveInterrupted && Refused(() => data.CreateArchive(data.SelectBackupFiles(false, false, true, false, false))).Contains("没存完"),
            "存到一半的存档照样备份了");
        data.CreateArchive(["Configs/Setup.ini"]);
        string half = data.RestoreArchive(archive)!;
        Check.That(!data.SaveInterrupted && leftovers.All(file => !File.Exists(Full(file))) && Read("Server.MirADB") == "旧 Server.MirADB",
            "还原以后还留着存到一半的文件，开服会把旧的换回来");
        data.RestoreArchive(half);
        Check.That(leftovers.All(file => Read(file) == "半途 " + file) && Read("Server.MirADB") == "半途", "还原前备份没有留底存到一半的文件");

        // 换文件以前先记一笔，换完才删。
        bool noted = false;
        using (var watcher = new FileSystemWatcher(server, "控制台还原未完成.json") { EnableRaisingEvents = true })
        {
            watcher.Renamed += (_, _) => noted = true;
            data.RestoreArchive(archive);
            for (int i = 0; i < 100 && !noted; i++) Thread.Sleep(20);
        }
        Check.That(noted && data.RestoreWarning == null, "还原时没有先记一笔，或者换完没有清掉");

        // 还原到一半断电：记录还在，文件有新有旧，还剩临时文件。
        File.WriteAllText(Full("控制台还原未完成.json"), System.Text.Json.JsonSerializer.Serialize(new { Archive = archive, Rollback = rollback }));
        Write("Guilds/0.mgd", "没换到");
        string temporary = $"Guilds/0.mgd.{Guid.NewGuid():N}.restore";
        Write(temporary, "临时");
        Check.That(data.RestoreWarning is { } warning && warning.Contains(Path.GetFileName(archive)) && warning.Contains(Path.GetFileName(rollback)),
            "还原没做完却没有提示");
        Check.That(Refused(() => data.CreateArchive(["Configs/Setup.ini"])).Contains("没有做完") && Refused(() => data.RestoreArchive(settings)).Contains("没有做完"),
            "还原没做完时还能备份，或者还原别的");
        Check.That(data.RestoreArchive(archive) == rollback && data.RestoreWarning == null && Read("Guilds/0.mgd") == "旧 Guilds/0.mgd" && !File.Exists(Full(temporary)),
            "重新还原以后没有收拾干净，或者没有指回最早那份还原前备份");

        // 换到一半出错：退回原样，不留记录。
        foreach (string file in running) Write(file, "新 " + file);
        File.Delete(Full("Guilds/0.mgd"));
        Directory.CreateDirectory(Full("Guilds/0.mgd"));
        Check.That(Refused(() => data.RestoreArchive(archive)).Contains("已撤回") && data.RestoreWarning == null && Read("Server.MirADB") == "新 Server.MirADB",
            "还原出错以后没有退回原样");
        return Task.FromResult("选账号就备份整套运行数据；还原后备份之后才有的行会和记录一起退回，能用还原前备份再回来；只还原配置时不动存档；存盘或还原断在半路时会停下提示，整套还原能收拾干净");

        static string Refused(Action act)
        {
            try { act(); return ""; }
            catch (Exception error) when (error is IOException or InvalidOperationException) { return error.Message; }
        }

        string Full(string file) => Path.Combine(server, file.Replace('/', Path.DirectorySeparatorChar));
        string Read(string file) => File.ReadAllText(Full(file));
        void Write(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(file))!);
            File.WriteAllText(Full(file), text);
        }
    }
}
