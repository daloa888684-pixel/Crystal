using System.Net.Sockets;
using Server.MirNetwork;

namespace Server.MirEnvir;

public partial class Envir
{
    private const long InvalidWindow = 10 * 60 * 1000;
    private const int InvalidLimit = 20;
    private const long RefusalWindow = 10 * 1000;
    private readonly Dictionary<string, Queue<long>> invalidByAddress = new();
    private readonly Dictionary<string, (long Due, long Count)> capacityRefusals = new();
    private long nextAddressCleanup;

    // 连接表和以下短时记录同锁。封禁到期时间仍供 M2 按服务器时间显示。
    private bool IsAddressRestricted(string address)
    {
        if (!IPBlocks.TryGetValue(address, out var until)) return false;
        if (until > Now) return true;
        IPBlocks.TryRemove(new KeyValuePair<string, DateTime>(address, until));
        return false;
    }

    public void ClearAddressRestrictions()
    {
        lock (Connections)
        {
            IPBlocks.Clear();
            invalidByAddress.Clear();
        }
    }

    internal bool RecordInvalidPacket(string address)
    {
        lock (Connections)
        {
            if (Connections.Any(c => c.IPAddress == address && c.Connected && !c.Disconnecting &&
                c.Stage == GameStage.Game && c.Player != null))
            {
                // 共用出口的玩家在图时不留延迟处罚。
                invalidByAddress.Remove(address);
                return false;
            }
            if (IsAddressRestricted(address)) return true;
            if (!invalidByAddress.TryGetValue(address, out var times))
                invalidByAddress.Add(address, times = new Queue<long>());

            long now = Time;
            while (times.TryPeek(out long first) && first <= now - InvalidWindow) times.Dequeue();
            times.Enqueue(now);
            if (times.Count < InvalidLimit) return false;
            invalidByAddress.Remove(address);
            UpdateIPBlock(address, TimeSpan.FromMilliseconds(InvalidWindow));
            return true;
        }
    }

    private static string CapacitySummary(string address, long count) =>
        $"连接名额汇总｜地址 {address}｜连接已满，10 秒内拒绝 {count} 次。";

    private string CountCapacityRefusal(string address)
    {
        long now = Time;
        if (capacityRefusals.TryGetValue(address, out var pending) && pending.Due > now)
        {
            capacityRefusals[address] = (pending.Due, pending.Count + 1);
            return null;
        }
        capacityRefusals[address] = (now + RefusalWindow, 1);
        return pending.Count == 0 ? null : CapacitySummary(address, pending.Count);
    }

    // 主循环每秒检查。一个地址即使不再接入，也能看到本轮总数。
    private void FlushAddressWindows(bool closing)
    {
        List<string> messages = null;
        lock (Connections)
        {
            long now = Time;
            foreach (var (address, pending) in capacityRefusals)
            {
                if (!closing && pending.Due > now) continue;
                (messages ??= new()).Add(CapacitySummary(address, pending.Count));
                capacityRefusals.Remove(address);
            }
            if (closing)
            {
                invalidByAddress.Clear();
                nextAddressCleanup = 0;
            }
            else if (now >= nextAddressCleanup)
            {
                nextAddressCleanup = now + Settings.Minute;
                foreach (var (address, times) in invalidByAddress)
                    if (times.Count == 0 || times.Last() <= now - InvalidWindow)
                        invalidByAddress.Remove(address);
                foreach (var entry in IPBlocks)
                    if (entry.Value <= Now) IPBlocks.TryRemove(entry);
            }
        }
        if (messages != null)
            foreach (string message in messages) MessageQueue.Enqueue(message);
    }

    // 名额满了以后还多接一个，只给管理员用。
    internal bool ServerFull => Connections.Count > Settings.EffectiveMaxConnections;
    internal bool ServerCrowded => Connections.Count >= Settings.EffectiveMaxConnections;

    private static void AnswerFull(TcpClient client)
    {
        try
        {
            client.SendTimeout = 1000;
            client.Client.Send(new ServerPackets.Disconnect { Reason = 5 }.GetPacketBytes().ToArray());
            client.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception error) when (error is SocketException or ObjectDisposedException) { }
    }

    private bool TryAttachConnection(TcpClient client)
    {
        string address = MirConnection.RemoteAddress(client);
        string summary;
        lock (Connections)
        {
            if (!Running || IsAddressRestricted(address)) return false;

            int count = Connections.Count(c => c.Connected && c.IPAddress == address);
            if (count < Settings.MaxIP && !ServerFull)
            {
                var connection = new MirConnection(++_sessionID, client) { ReservedSlot = ServerCrowded };
                if (!connection.Connected) return false;
                Connections.Add(connection);
                return true;
            }
            summary = CountCapacityRefusal(address);
        }
        AnswerFull(client);
        if (summary != null) MessageQueue.Enqueue(summary);
        return false;
    }
}
