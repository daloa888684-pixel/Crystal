using System.Net.Sockets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1565, "隔离文件读取和超时核对")]
    public static Task<string> LabFileReads(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "隔离回执.txt");
        File.WriteAllText(path, "完整回执");
        int attempts = 0;
        using (var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            string result = LabFiles.Read(() =>
            {
                if (++attempts == 2) holder.Dispose();
                return File.ReadAllText(path);
            }, token);
            Check.That(attempts == 2 && result == "完整回执", "解锁后没有读到完整原文");
        }
        attempts = 0;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try
            {
                LabFiles.Read(() => { attempts++; return File.ReadAllText(path); }, token);
                throw new InvalidOperationException("一直独占的文件被当成读取成功");
            }
            catch (IOException)
            {
                Check.That(attempts == 21, $"独占超时的读取次数不符：{attempts}");
            }
        }
        attempts = 0;
        try
        {
            LabFiles.Read(() => { attempts++; return File.ReadAllText(path + ".missing"); }, token);
            throw new InvalidOperationException("缺失的文件被当成读取成功");
        }
        catch (FileNotFoundException)
        {
            Check.That(attempts == 1, "文件不存在时不应等待重试");
        }
        return Task.FromResult("短时占用读回原文，持续占用按时失败，文件不存在直接失败");
    }

    [Scenario(1564, "隔离节点端口分配和重开验证")]
    public static async Task<string> LabStartup(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "隔离启动"));
        using var reserved = new TcpListener(Lab.Address(port), port) { ExclusiveAddressUse = true };
        try { reserved.Start(); }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
        {
            // 系统已保留或其他程序正占用时，不碰该端口。
        }
        await lab.Start(port, token);
        Check.That(LabPorts.Current(port) != port, "首选端口不可用时没有换端口");
        using (var first = await Join(1, port, true, token))
            Check.That(first.MapTitle == Fixture.Title, "新建角色没有进入隔离地图");
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "隔离节点没有正常退出");
        await lab.Start(port, token, "resume-node");
        Check.That(LabPorts.Current(port) != port, "重开使用了被占的端口");
        using var again = await Join(1, port, false, token);
        Check.That(again.MapTitle == Fixture.Title, "重开后没有回到隔离地图");
        return "原节点建角、停服和重新登录通过";
    }
}
