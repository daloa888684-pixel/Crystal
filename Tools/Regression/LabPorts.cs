using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;

namespace Regression;

// 场景、目录和快照一直用三个节点号。每路一个进程，在启动或重开时为该节点选择实际监听端口。
internal static partial class LabPorts
{
    private const string Variable = "ENGINE_REGRESSION_NODE_PORTS";
    private const int Step = 100;
    private const int Groups = 32;

    public static int Node(int port) => port is >= Lab.FirstPort and <= Lab.LastPort ? port : FromListener(port);

    public static int Select(int node)
    {
        for (int group = 0; ; group++)
        {
            int port = node + group * Step;
            using var probe = new TcpListener(Lab.Address(node), port) { ExclusiveAddressUse = true };
            try
            {
                probe.Start();
                ports[node - Lab.FirstPort] = port;
                return port;
            }
            catch (SocketException e) when (group + 1 < Groups &&
                e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                // 跳过占用端口或系统保留段。最后一次仍失败时把原异常交给场景。
            }
        }
    }

    public static void PassTo(ProcessStartInfo child) =>
        child.Environment[Variable] = string.Join(',', ports);

    public static void ReadFromParent()
    {
        string[] values = (Environment.GetEnvironmentVariable(Variable) ?? "").Split(',');
        if (values.Length != ports.Length) throw new InvalidOperationException("隔离节点端口数量不符。");
        for (int i = 0; i < ports.Length; i++)
        {
            int port = int.Parse(values[i], NumberStyles.None, CultureInfo.InvariantCulture);
            int offset = port - Lab.FirstPort - i;
            if (offset < 0 || offset >= Step * Groups || offset % Step != 0)
                throw new InvalidOperationException("端口超出本节点的隔离范围。");
            ports[i] = port;
        }
    }
}
