using System.Text.Json;
using System.Text.Json.Nodes;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1420, "收费地图重登沿用已付门票和原到期时间")]
    public static async Task<string> MapVisitResume(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const string destination = "regression-route";
        const uint price = 600;
        await using var lab = new Lab(root, Path.Combine(evidence, "收费地图重登"));
        string node = lab.NodeDirectory(port);
        string visits = Path.Combine(node, "Server.MirMapVisits.json");
        string account = Path.Combine(node, "Server.MirADB");
        await StartWithScripts(lab, "et-routes", token, folder =>
        {
            WriteNpc(folder, "RegressionGuide", """
                [@Main]
                #SAY
                <入场/@Go>

                [@Go]
                #ACT
                MOVE regression-route 10 10
                """);
            File.WriteAllText(Path.Combine(folder, "Configs", "MapParameters.json"),
                JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    [destination] = new { Currency = "金币", CurrencyAmount = price, SpendCurrency = true,
                        MaxSeconds = 3600, ExitMap = "regression", ExitX = 10, ExitY = 10 }
                }));
        });
        Check.That(!File.Exists(visits), "未进图的旧档应当没有停留记录");
        using (var first = await Join(1, port, true, token))
        {
            Check.That(first.Gold == Fixture.StartingGold, "入场前金币不符");
            await first.Select(await OpenGuide(first, token), "@Go", token);
            await first.Expect<S.MapChanged>(token, p => p.FileName == destination);
            await first.Ping(token);
            Check.That(first.Gold == Fixture.StartingGold - price, "入场应只扣一次门票");
        }
        await lab.Stop();

        byte[] saved = File.ReadAllBytes(visits);
        var visit = JsonNode.Parse(saved)!.AsObject();
        var entry = visit.Single().Value!;
        Check.That(entry["DeadlineUtc"]!.GetValue<long>() > DateTime.UtcNow.Ticks, "已付门票应在有效期内");
        var batch = Guid.NewGuid();
        string suffix = "." + batch.ToString("N");
        File.WriteAllBytes(visits + suffix + ".old", saved);
        entry["DeadlineUtc"] = 1L;
        File.WriteAllText(visits, visit.ToJsonString());
        File.Copy(account, account + suffix + ".tmp");
        string marker = account + ".pending";
        File.WriteAllText(marker, JsonSerializer.Serialize(new
        {
            Batch = batch, Guilds = -1, Details = false, Created = new string?[2],
            GuildFiles = Array.Empty<int>(), CastleFiles = Array.Empty<int>(), Extras = new[] { Path.GetFileName(visits) }
        }));

        await lab.Start(port, token, "resume-node");
        Check.That(!File.Exists(marker) && saved.SequenceEqual(File.ReadAllBytes(visits)), "停留记录没有和账号同步恢复");
        using (var again = await Join(1, port, false, token))
        {
            await again.Ping(token);
            Check.That(again.MapFile == destination, $"应留在原地图，实际在 {again.MapFile}");
            Check.That(again.Gold == Fixture.StartingGold - price, "重新登录重复扣了入场费");
        }
        await lab.Stop();
        Check.That(saved.SequenceEqual(File.ReadAllBytes(visits)), "重新登录后原到期时间改变了");
        return "无停留文件的旧档能开服，重登在原地图，门票只扣一次，到期时间不变";
    }
}
