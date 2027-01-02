// SPDX-License-Identifier: GPL-3.0-only
using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class EtSocketPairsTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string source = ImportSamples.Version(Path.Combine(work, "镶嵌小版本"), [("核对样例石", 53)]);
        string server = ImportSamples.Server(Path.Combine(work, "镶嵌小底板"));
        const string gem = "核对样例石";
        var original = new GomDatabase(new GameVersion(source));
        int id = original.Looks.Single(row => row.Value.Name == gem).Key;
        string configs = Path.Combine(server, "Configs");
        Directory.CreateDirectory(configs);
        File.WriteAllText(Path.Combine(configs, "EtSocketGems.txt"), $"{id}={gem}\n");
        string file = Path.Combine(source, "Mir200", "Envir", "Market_Def", "核对-3.txt");
        string insert = $"SOCKETABLEITEM * * * * 1 0 * * {id + 1} *";
        string remove = "SOCKETABLEITEM * * * * 1 0 * * 0 *";
        File.WriteAllText(file, $"""
            [@核对放入]
            #ACT
            TAKE {gem} 1
            {insert}
            [@核对取出]
            #ACT
            {remove}
            GIVE {gem} 1
            [@核对不同材料]
            #ACT
            TAKE 样例药 1
            {insert}
            [@核对提示]
            #ACT
            TAKE {gem} 1
            SENDMSG 6 核对提示
            LOCALMESSAGE "实物继续核对" System
            {insert}
            [@核对动态提示]
            #ACT
            {remove}
            LOCALMESSAGE "<$USERNAME>" System
            GIVE {gem} 1
            [@核对收费同段]
            #ACT
            TAKEGOLD 3
            TAKE {gem} 1
            {insert}
            """, Samples.Gbk);
        var scan = Importer.Run(new()
        {
            Version = source, Server = server, Output = Path.Combine(work, "镶嵌结果"), Trial = true
        }).Scan;
        var sockets = scan.Findings.Where(row => row.Name.Equals("SOCKETABLEITEM", StringComparison.OrdinalIgnoreCase)).ToList();
        check("只合并可复核的实物和固定提示", sockets.Count == 6 &&
            sockets.Count(row => row.Outcome == Outcome.Auto) == 3 &&
            sockets.Any(row => row.After.Contains("ETSOCKETMOVE IN")) &&
            sockets.Any(row => row.After.Contains("ETSOCKETMOVE OUT")), string.Join(" / ", sockets.Select(row => row.Note)));
        check("不同材料、动态提示或额外收费的段保持停用", sockets.Count(row => row.Outcome == Outcome.No) == 3 &&
            scan.Stopped.Count(page => page.File.EndsWith("核对-3.txt")) == 3, "");
    }
}
