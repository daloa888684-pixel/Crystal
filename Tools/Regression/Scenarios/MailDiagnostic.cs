using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(257, "普通与 ET 邮件参数定位和草稿隔离")]
    public static async Task<string> VerifyMailParameters(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        const byte version = C.ClientVersion.EtMailVersion;
        string dir = Path.Combine(evidence,"邮件脚本报错");
        await using var lab = new Lab(root,dir);
        await lab.Start(port, token, "mail-diagnostics");
        ulong[] ids;
        using (var a = await Join(1, port, true, token, version))
        using (var b = await Join(2, port, true, token, version))
        {
            await Page(a, "@Wrong", "END");
            await Page(a, "@Good", "GOOD");
            ids = await ReadBack(a,b);
            await Page(a, "@Count", "READ:2");
            await Page(b, "@Count", "READ:1");
        }
        await lab.Stop();
        var logs = File.ReadAllLines(Path.Combine(dir, $"server-{port}.log"))
            .Where(row => row.Contains("脚本报错｜") && row.Contains("RegressionGuide.txt｜")).ToArray();
        var source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"Fixtures","MailDiagnostic.txt"));
        var expected = new Dictionary<int,string>
        {
            [8]="数量", [12]="数量", [15]="数量", [18]="数量", [21]="找不到物品", [24]="重名",
            [28]="附件", [32]="金币", [36]="数量", [38]="重名", [40]="找不到物品",
            [42]="规则", [44]="数量", [46]="附件", [48]="币", [50]="类型", [71]="比较符",
            [78]="变量", [79]="收件人", [81]="收件人"
        };
        foreach (var (row,why) in expected)
        {
            string marker = $"RegressionGuide.txt｜第 {row} 行｜{source[row-1].Split(' ')[0]}｜";
            var hits = logs.Where(l => l.Contains(marker)).ToArray();
            Check.That(hits.Length == (row >= 71 ? 2 : 1) && hits.All(l => l.Split('｜')[^1].Contains(why)),
                $"{marker} 未正确报告 {why}，共 {hits.Length} 条");
        }
        Check.That(logs.Length == 24, $"合计 {logs.Length} 条，可能同一错误重复报告或误报了合法指令");
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token, version);
        using var second = await Join(2, port, false, token, version);
        Check.That(ids.SequenceEqual(await ReadBack(first, second)), "重启后邮件或附件编号改变");
        return "9 封普通、7 封 ET 错误草稿未投递，未读数错误不放行，查无此人不改旧值。正常中文名、英文名、唯一内部名三封邮件各有独立附件，重启核对金额、编号和收件人";

        async Task<ulong[]> ReadBack(Bot a, Bot b)
        {
            var own = (await a.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "QA-ET\nValid"))).Mail;
            var other = (await b.Expect<S.ReceiveMail>(token, p => p.Mail.Any(m => m.Message == "QA-OTHER"))).Mail;
            Check.That(own.Count == 2 && other.Count == 1,
                $"普通和 ET 邮件应只收 2/1，实收 {own.Count}/{other.Count}，非法草稿 {string.Join(',',own.Where(m=>!m.Message.StartsWith("QA-ET") && m.Message!="QA-SELF").Select(m=>$"{m.Message}={m.Items.Count}件/{m.Gold}金"))}");
            var self = own.Single(m => m.Message == "QA-SELF");
            var reward = own.Single(m => m.Message == "QA-ET\nValid");
            var toB = other.Single();
            Check.That(self.Gold == 29 && self.Credit == 0 && self.Items.Single().ItemIndex == Fixture.Sword &&
                reward.Credit == 5 && reward.Gold == 0 && reward.Items.Single().ItemIndex == 51 &&
                toB.Gold == 16 && toB.Credit == 0 && toB.Items.Single().ItemIndex == Fixture.Potion,
                "邮件物品、金币或元宝与草稿不符");
            var all = new[] { self, reward, toB };
            Check.That(all.All(m=>m.Items.Single().Count==1) && all.Select(m=>m.Items.Single().UniqueID).Distinct().Count()==3 &&
                all.Select(m=>m.MailID).Distinct().Count()==3 && a.Gold==Fixture.StartingGold && b.Gold==Fixture.StartingGold &&
                a.Credit==0 && b.Credit==0 && a.Bag.Count==2 && b.Bag.Count==2, "投递前后玩家资产或编号异常");
            return all.SelectMany(m=>new ulong[]{m.MailID,m.Items.Single().UniqueID}).ToArray();
        }
        async Task Page(Bot actor,string key,string message)
        {
            await Task.Delay(200,token);
            await actor.Select(await OpenGuide(actor, token), key, token);
            var row = await actor.Expect<S.Chat>(token, x=>x.Message.StartsWith("QA-POST:",StringComparison.Ordinal));
            Check.That(row.Message == "QA-POST:" + message, $"{key} 实收 {row.Message}");
        }
    }
}