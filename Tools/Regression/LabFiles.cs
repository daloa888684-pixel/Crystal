namespace Regression;

internal static class LabFiles
{
    // 只等共享冲突和文件锁，正常读取不延时，最后一次保留原始异常。
    internal static T Read<T>(Func<T> read, CancellationToken token = default)
    {
        for (int retry = 0; ; retry++)
        {
            token.ThrowIfCancellationRequested();
            try { return read(); }
            catch (IOException error) when (retry < 20 && Busy(error))
            {
                Thread.Sleep(25);
            }
        }
    }

    private static bool Busy(IOException error) => OperatingSystem.IsWindows()
        ? (error.HResult & 0xffff) is 32 or 33
        : error.HResult == 11; // Linux EAGAIN

    // 文件先写完再改名发布，Windows 完成改名的句柄有时还没有退掉。
    public static string Published(string path, CancellationToken token = default) => Read(() =>
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadToEnd();
    }, token);
}
