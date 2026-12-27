using EngineConsole;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1412, "控制台备份和还原运行数据整套")]
    public static Task<string> ConsoleBackups(string root, string evidence, CancellationToken token)
    {
        string server = Path.Combine(evidence, "控制台备份区");
        Directory.CreateDirectory(server);
        string[] running = ["Server.MirADB", "Server.MirItemDetails.json", "Server.MirChatBans.json", "Server.MirScriptVars.json", "Guilds/0.mgd",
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
        return Task.FromResult("选账号就备份整套运行数据；还原后备份之后才有的行会和记录一起退回，能用还原前备份再回来；只还原配置时不动存档");

        string Full(string file) => Path.Combine(server, file.Replace('/', Path.DirectorySeparatorChar));
        string Read(string file) => File.ReadAllText(Full(file));
        void Write(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(file))!);
            File.WriteAllText(Full(file), text);
        }
    }
}
