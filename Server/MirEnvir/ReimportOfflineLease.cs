#nullable enable

namespace Server.MirEnvir;

/// <summary>Only applies to the isolated output of the version import tool.</summary>
public static class ReimportOfflineLease
{
    public const string Marker = ".gom-reimport-lease";
    public const string Pending = ".gom-reimport-pending";

    public static FileStream Open(string directory)
    {
        try { return new FileStream(Path.Combine(directory, Marker), FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) { throw new IOException("无法确认搬入目录已停服。请关掉该目录的服务端并等待存档完成。", error); }
    }

    internal static FileStream? ForServer(string directory)
    {
        if (!File.Exists(Path.Combine(directory, Marker))) return null;
        var lease = Open(directory);
        if (!File.Exists(Path.Combine(directory, Pending))) return lease;
        lease.Dispose();
        throw new IOException("上次再搬或撤回还没收尾。请先在导入工具里打开该任务恢复。");
    }
}