using System.Security.Cryptography;
using System.Text;

namespace Server;

public sealed class ServerInstallLease : IDisposable
{
    private readonly Mutex mutex;

    private ServerInstallLease(Mutex mutex) => this.mutex = mutex;

    public static ServerInstallLease Acquire(string root)
    {
        string absolute = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();
        string identifier = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(absolute)));
        var mutex = new Mutex(false, @"Local\XiongGeServer-" + identifier);
        try
        {
            try
            {
                if (!mutex.WaitOne(0)) throw new InvalidOperationException("该服务端目录已由雄哥引擎 M2 或控制台打开。");
            }
            catch (AbandonedMutexException)
            {
                // The preceding host exited before releasing the lease.
            }
            return new ServerInstallLease(mutex);
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
