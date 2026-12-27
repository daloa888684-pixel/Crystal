using System.Reflection;
using Server.MirEnvir;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1406, "人数已满和空闲连接")]
    public static async Task<string> ConnectionGuard(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "人数已满");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-connection-guard");
        var rows = File.ReadAllLines(Path.Combine(path, "空闲.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));

        await using var lab = new Lab(root, path);
        await lab.Start(port, token, "connection-full");
        using (await Join(3, port, true, token)) { }
        await Task.Delay(500, token);
        using var one = await Join(1, port, true, token);
        using var idle = new Bot();
        await idle.Open(port, token);

        // 名额已满，多出来的一个位置普通玩家用不了
        using (var extra = new Bot())
        {
            await extra.Open(port, token);
            await extra.Send(new C.Login { AccountID = "QaAccount003", Password = Lab.Password }, token);
            try { await extra.Expect<S.LoginSuccess>(token); }
            catch (EndOfStreamException) { }
            Check.That(extra.ClosedReason == 5, "多出来的位置给了普通玩家");
        }
        await Task.Delay(1000, token);
        // 管理员进得来
        using var admin = await Join(2, port, false, token);
        await admin.Ping(token);
        // 再来的人马上收到人数已满
        using (var late = new Bot())
        {
            try { await late.Open(port, token); }
            catch (EndOfStreamException) { }
            Check.That(late.ClosedReason == 5, "没有收到人数已满");
        }
        await one.Ping(token);
        // 有人离开以后，正常玩家又能进
        admin.Dispose();
        idle.Dispose();
        await Task.Delay(1000, token);
        using var again = await Join(3, port, false, token);
        await again.Ping(token);
        await one.Ping(token);
        return $"满员时普通玩家收到提示、管理员能进、有空位后恢复；{rows.Length} 组空闲和积压检查通过";
    }

    internal static void CheckConnectionGuard(Envir world, string report)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string label, Action<MirConnection> run) =>
            RecordContinuity(rows, label, () => WithRuntimeConnection(connection => run(connection)));
        void Set(MirConnection connection, string name, long value) => typeof(MirConnection).GetField(name, hidden)!.SetValue(connection, value);
        void Idle(string label, GameStage stage, long idle, bool stays) => Run(label, connection =>
        {
            connection.Stage = stage;
            Set(connection, "loginActivity", world.Time - idle);
            connection.Process();
            Check.That(connection.Connected == stays, "去留不符");
        });
        Idle("刚连上", GameStage.None, 20_000, true);
        Idle("一直没有握手", GameStage.None, 31_000, false);
        Idle("登录界面五分钟", GameStage.Login, 300_000, true);
        Idle("登录界面太久", GameStage.Login, 601_000, false);
        Idle("选人界面", GameStage.Select, 3_600_000, true);
        void Backlog(string label, long bytes, long seconds, bool stays) => Run(label, connection =>
        {
            connection.Stage = GameStage.Select;
            Set(connection, "queuedBytes", bytes);
            if (seconds > 0) Set(connection, "congestedSince", world.Time - seconds * 1000);
            connection.Process();
            Check.That(connection.Connected == stays, "去留不符");
        });
        Backlog("少量积压", 1_000_000, 60, true);
        Backlog("一时积压", 3_000_000, 5, true);
        Backlog("一直积压", 3_000_000, 11, false);
        Backlog("积压太多", 17_000_000, 0, false);
        File.WriteAllLines(Path.Combine(report, "空闲.txt"), rows);
    }
}
