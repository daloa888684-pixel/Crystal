namespace Server.MirNetwork;

public readonly record struct NetworkTraffic(long ReceivedBytes, long SentBytes, int ReceiveQueue, int SendQueue);

public partial class MirConnection
{
    private long receivedBytes;
    private long sentBytes;

    public NetworkTraffic GetNetworkTraffic() => new(
        Interlocked.Read(ref receivedBytes), Interlocked.Read(ref sentBytes),
        _receiveList?.Count ?? 0, _sendList?.Count ?? 0);
}
