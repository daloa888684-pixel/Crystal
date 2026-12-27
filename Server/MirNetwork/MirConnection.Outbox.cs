using System.Net.Sockets;

namespace Server.MirNetwork;

public partial class MirConnection
{
    // 发件箱：主循环把打好的字节抄进来就走，真正往网线上写由后台线程做。
    // 一个玩家同一时刻只有一个后台任务在发，先放先发，次序不会乱；上一批没发完时，新来的攒成一批一起发。
    // 平时两块内存来回换着用，不用每次发送都新建。对方收得慢攒多了，就一块一块排着，不来回搬大块内存。
    private const int OutboxBlock = 256 * 1024;
    private readonly object outboxGate = new();
    private byte[] outbox = new byte[4096], outboxSpare = new byte[4096];
    private readonly Queue<(byte[] Bytes, int Length)> outboxFull = new();
    private int outboxLength;
    private bool outboxBusy, outboxClosed;

    private void PostToOutbox(ReadOnlySpan<byte> data)
    {
        TcpClient client = _client;
        lock (outboxGate)
        {
            if (outboxClosed || client == null) return;
            if (outboxLength > 0 && outboxLength + data.Length > OutboxBlock)
            {
                outboxFull.Enqueue((outbox, outboxLength));
                outbox = new byte[Math.Max(4096, data.Length)];
                outboxLength = 0;
            }
            else if (outbox.Length - outboxLength < data.Length)
                Array.Resize(ref outbox, Math.Max(outbox.Length * 2, outboxLength + data.Length));
            data.CopyTo(outbox.AsSpan(outboxLength));
            outboxLength += data.Length;
            if (outboxBusy) return;
            outboxBusy = true;
        }
        ThreadPool.UnsafeQueueUserWorkItem(static job => _ = job.connection.DrainOutbox(job.client),
            (connection: this, client), preferLocal: false);
    }

    private async Task DrainOutbox(TcpClient client)
    {
        while (true)
        {
            byte[] batch;
            int length;
            lock (outboxGate)
            {
                if (outboxClosed || outboxLength == 0 && outboxFull.Count == 0)
                {
                    outboxBusy = false;
                    return;
                }
                if (outboxFull.Count > 0) (batch, length) = outboxFull.Dequeue();
                else
                {
                    (batch, length) = (outbox, outboxLength);
                    outbox = outboxSpare ?? new byte[4096];
                    outboxSpare = null;
                    outboxLength = 0;
                }
            }
            // 正常退出时仍按次序写出最后的通知；连接已经收尾就不再写。
            bool open = Connected && !transportClosed && client.Connected;
            try
            {
                if (open)
                {
                    await client.GetStream().WriteAsync(batch.AsMemory(0, length)).ConfigureAwait(false);
                    Interlocked.Add(ref sentBytes, length);
                }
            }
            catch (Exception error)
            {
                open = false;
                EndTransport("发送数据", error);
            }
            if (!open)
            {
                // 发送失败后停止后续写入，攒着的也不要了。
                lock (outboxGate)
                {
                    outboxClosed = true;
                    outboxFull.Clear();
                    outboxLength = 0;
                }
                continue;
            }
            if (batch.Length <= OutboxBlock)
                lock (outboxGate) outboxSpare ??= batch;
        }
    }
}
