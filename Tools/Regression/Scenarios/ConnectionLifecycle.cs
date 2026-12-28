using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Server;
using Server.MirEnvir;
using Server.MirNetwork;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(271, "共用出口连接与日志检查")]
    public static async Task<string> ConnectionLifecycle(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        var folder = Path.Combine(evidence, "接入核对");
        await using (var local = new Lab(root, folder))
            await local.Start(port, token, "storage-connection-limits");
        var rows = new List<string>(File.ReadAllLines(Path.Combine(folder, "本机.txt")));
        void Track(string title, bool ok) => rows.Add((ok ? "通过 " : "失败 ") + title);
        await using var lab = new Lab(root, folder);
        await lab.Start(port, token, "connection-limits");
        using var first = await Join(1, port, true, token);
        uint actor = first.ObjectId;
        var address = Lab.Address(port);
        Check.That(IPAddress.IsLoopback(address), "本项仅接受本机隔离区");

        using (var second = await Join(2, port, true, token))
        {
            for (int i = 0; i < 3; ++i) await ClosedSession(false);
            await Task.WhenAll(first.Ping(token), second.Ping(token));
            Track("原角色保持在线", actor != 0 && second.ObjectId != 0 && second.MapTitle == Fixture.Title);
            string file = Path.Combine(folder, $"server-{port}.log");
            string CurrentLog()
            {
                using var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(input);
                return reader.ReadToEnd();
            }
            var stop = System.Diagnostics.Stopwatch.StartNew();
            while (stop.Elapsed < TimeSpan.FromSeconds(15) &&
                !CurrentLog().Contains("连接名额汇总")) await Task.Delay(200, token);
            var messages = CurrentLog().Split('\n').Where(x => x.Contains("连接名额汇总")).ToArray();
            Track("没有后续接入时也会按时汇总", messages.Length == 1 && messages[0].Contains("拒绝 3 次"));
        }
        await lab.RequestConfiguration(port, "peer-left", "QA-PEER-LEFT", token);
        await ClosedSession(true);
        await first.Ping(token);
        Track("原会话正常应答", first.ObjectId == actor && first.MapTitle == Fixture.Title);
        try
        {
            using var returned = await Join(2, port, false, token);
            await Task.WhenAll(first.Ping(token), returned.Ping(token));
            Track("同一出口允许其他角色进图", returned.MapTitle == Fixture.Title && returned.ObjectId != 0);
        }
        catch (Exception e) when (e is IOException or SocketException)
        {
            Track("同一出口允许其他角色进图", false);
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "接入验收宿主未正常停止");
        var log = File.ReadAllText(Path.Combine(folder, $"server-{port}.log"));
        Track("接入记录", log.Contains("封包无效") && !log.Contains("运行异常｜接收数据"));
        File.WriteAllLines(Path.Combine(folder, "汇总.txt"), rows);
        int bad = rows.Count(s => !s.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Count == 20, $"接入核对 {rows.Count} 项中 {bad} 项失败，详见本机记录");
        return $"{rows.Count} 项通过，双角色进图、同地址重连、单会话隔离、时段限制和日志数量核对";

        async Task ClosedSession(bool checkReceive)
        {
            using var ct = CancellationTokenSource.CreateLinkedTokenSource(token);
            ct.CancelAfter(TimeSpan.FromSeconds(6));
            using var session = new TcpClient();
            await session.ConnectAsync(address, LabPorts.Current(port), ct.Token);
            var stream = session.GetStream();
            byte[] buffer = new byte[128];
            try
            {
                int n = await stream.ReadAsync(buffer, ct.Token);
                if (checkReceive)
                {
                    Check.That(n > 0, "未建立待核对的会话");
                    // 与离线帧检查相同的固定空样本，只在本场景启动的环回宿主使用一次。
                    await stream.WriteAsync(new byte[4], ct.Token);
                    while (await stream.ReadAsync(buffer, ct.Token) != 0) { }
                }
                else
                {
                    // 只会收到一条「人数已满」的断开提示，然后连接关闭
                    int total = n;
                    while (n != 0) total += n = await stream.ReadAsync(buffer, ct.Token);
                    Check.That(total <= new ServerPackets.Disconnect { Reason = 5 }.GetPacketBytes().Count(), "已满的连接组仍然接入");
                }
            }
            catch (IOException error) when (error.InnerException is SocketException
                { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted }) { }
        }
    }

    internal static void CheckConnectionLimits(Envir world, string report)
    {
        var rows = new List<string>();
        void CheckOne(string title, Action test) => RecordContinuity(rows, title, test);

        CheckOne("单会话退出", () => WithRuntimeConnection((connection, peer) =>
        {
            peer.GetStream().Write(new byte[4]);
            Check.That(SpinWait.SpinUntil(() => connection.Disconnecting, 3000), "会话未收尾");
            connection.Process();
            Check.That(!connection.Connected && !Envir.IPBlocks.ContainsKey(connection.IPAddress), "地址状态错误");
        }));
        Envir.IPBlocks.Clear();
        CheckOne("地址标识", () =>
        {
            if (!Socket.OSSupportsIPv6) return;
            using var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
            listener.Start();
            using var client = new TcpClient(AddressFamily.InterNetworkV6);
            client.Connect((IPEndPoint)listener.LocalEndpoint);
            using var socket = listener.AcceptTcpClient();
            var connection = new MirConnection(35, socket);
            try { Check.That(connection.IPAddress == IPAddress.IPv6Loopback.ToString(), "地址未完整保留"); }
            finally { connection.Disconnect(0); }
        });
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var reader = (InIReader)typeof(Settings).GetField("Reader", flags)!.GetValue(null)!;
        CheckOne("缺省旧键", () =>
        {
            Settings.ApplySetup(() => { });
            Check.That(reader.ReadExisting("Network", "IPBlockSeconds") == null, "无旧键时意外添加");
        });
        CheckOne("旧键回读", () =>
        {
            reader.Write("Network", "IPBlockSeconds", 17);
            typeof(Settings).GetMethod("LoadSetup", flags)!.Invoke(null, null);
            Check.That(Settings.IPBlockSeconds == 17, "未保留老参数");
            Settings.ApplySetup(() => Settings.IPBlockSeconds = 31);
            Check.That(new InIReader(Path.Combine(Settings.ConfigPath, "Setup.ini"))
                .ReadExisting("Network", "IPBlockSeconds") == "31", "旧键未保存");
        });
        // 用隔离宿主的逻辑时钟验分钟边界。重复计数只调用本机策略，不建立更多网络连接。
        const string ip = "127.0.0.1";
        const string other = "127.0.0.2";
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var record = typeof(Envir).GetMethod("RecordInvalidPacket", instance)!.CreateDelegate<Func<string, bool>>(world);
        var blocked = typeof(Envir).GetMethod("IsAddressRestricted", instance)!.CreateDelegate<Func<string, bool>>(world);
        var refusal = typeof(Envir).GetMethod("CountCapacityRefusal", instance)!.CreateDelegate<Func<string, string?>>(world);
        var flush = typeof(Envir).GetMethod("FlushAddressWindows", instance)!.CreateDelegate<Action<bool>>(world);
        void Time(long ms) => typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, ms);
        bool BelowLimit(string address = ip) => Enumerable.Range(1, 19).All(_ => !record(address));
        Time(1_000);
        world.ClearAddressRestrictions();
        CheckOne("窗口内两地址独立", () => Check.That(BelowLimit() && BelowLimit(other) &&
            !blocked(ip) && !blocked(other), "提前限制或地址混合"));
        CheckOne("达到上限", () => Check.That(record(ip) && blocked(ip) && !blocked(other) &&
            Envir.IPBlocks[ip] == world.Now.AddMinutes(10), "限制条件或到期时刻不符"));
        Time(600_999);
        CheckOne("限制期内", () => Check.That(blocked(ip) && record(ip) && Envir.IPBlocks[ip] == world.Now.AddMilliseconds(1),
            "限制期限意外变化"));
        Time(601_000);
        CheckOne("整十分钟解开", () => Check.That(!blocked(ip) && !Envir.IPBlocks.ContainsKey(ip) &&
            !record(ip) && !record(other), "限制或旧计数未到期"));
        world.ClearAddressRestrictions();
        Time(700_000);
        record(ip);
        Time(701_000);
        for (int n = 0; n < 18; n++) record(ip);
        Time(1_300_000);
        CheckOne("滑动时段", () => Check.That(!record(ip) && record(ip), "未仅清除到期的那一笔"));
        CheckOne("手动清除", () =>
        {
            BelowLimit(other);
            world.ClearAddressRestrictions();
            Check.That(!blocked(ip) && !record(other), "手动清理留有旧次数");
        });
        CheckOne("进图期间", () => WithRuntimeConnection((connection, _) =>
        {
            world.ClearAddressRestrictions();
            world.Connections.Add(connection);
            connection.Stage = GameStage.Game;
            connection.Player = new Server.MirObjects.PlayerObject();
            try
            {
                Check.That(BelowLimit(connection.IPAddress) && !record(connection.IPAddress) && !blocked(connection.IPAddress),
                    "同地址已有游戏角色时错误限制");
                connection.Stage = GameStage.Select;
                Check.That(BelowLimit(connection.IPAddress) && record(connection.IPAddress), "选角或旧次数判断不符");
            }
            finally { connection.Player = null!; }
        }));
        CheckOne("并发记录", () =>
        {
            world.ClearAddressRestrictions();
            int limited = 0;
            Parallel.For(0, 20, _ => { if (record(ip)) Interlocked.Increment(ref limited); });
            Check.That(limited == 1 && blocked(ip), "并发丢失或提前累计");
        });
        CheckOne("定期回收", () =>
        {
            record(other);
            Time(1_900_000);
            flush(false);
            var active = (System.Collections.IDictionary)typeof(Envir).GetField("invalidByAddress", instance)!.GetValue(world)!;
            Check.That(active.Count == 0 && Envir.IPBlocks.IsEmpty, "过期地址仍滞留");
        });
        CheckOne("逐地址定时汇总", () =>
        {
            var q = MessageQueue.Instance.MessageLog;
            q.Clear();
            Check.That(refusal(ip) == null && refusal(other) == null, "首条应先累计");
            Time(1_909_999);
            Check.That(refusal(ip) == null, "未满窗口提前汇总");
            flush(false);
            Check.That(q.IsEmpty, "未满十秒有输出");
            Time(1_910_000);
            flush(false);
            flush(false);
            Check.That(q.Count == 2 && q.Single(x => x.Contains(ip)).Contains("拒绝 2 次") &&
                q.Single(x => x.Contains(other)).Contains("拒绝 1 次"), "计数合并或重复输出");
        });
        CheckOne("换窗与停服", () =>
        {
            var q = MessageQueue.Instance.MessageLog;
            q.Clear();
            refusal(ip);
            Time(1_920_000);
            Check.That(refusal(ip)?.Contains("拒绝 1 次") == true, "接入先于定时检查时丢失上一批次数");
            refusal(ip);
            record(ip);
            flush(true);
            flush(true);
            Check.That(q.Count == 1 && q.Single().Contains("拒绝 2 次") && BelowLimit(), "停服漏记、重复或旧轮残留");
        });
        File.WriteAllLines(Path.Combine(report, "本机.txt"), rows);
    }
}
