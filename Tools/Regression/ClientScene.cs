// 只替换图形界面和配置，直接编译客户端的 Network.cs。
#nullable disable
namespace Client
{
    internal static class CMain
    {
        internal static long Time => Environment.TickCount64;
        internal static long BytesReceived, BytesSent;
        internal static readonly List<string> Errors = new();
        internal static void SaveError(string text) => Errors.Add(text);
        internal static void SetResolution(int width, int height) => throw new NotSupportedException();
    }

    internal static class Settings
    {
        internal const string IPAddress = "127.0.0.1";
        internal static ushort Port;
        internal const int TimeOut = 30000;
        internal static int Resolution => 1024;
    }

    internal static class Program
    {
        internal static Window Form => throw new NotSupportedException();
        internal sealed class Window { internal void Close() => throw new NotSupportedException(); }
    }
}

namespace Client.MirControls
{
    internal class MirScene : IDisposable
    {
        internal static MirScene ActiveScene;
        internal Action<Packet> ProcessPacket;
        public void Dispose() { }
    }

    internal enum MirMessageBoxButtons { Cancel }

    internal sealed class MirMessageBox
    {
        internal static int Shown;
        internal MirMessageBox(string message, MirMessageBoxButtons buttons) { }
        internal MirMessageBox CancelButton => this;
        internal EventHandler Click;
        internal MirMessageBox Label => this;
        internal string Text { get; set; }
        internal static void Show(string text, bool modal = false) => Shown++;
        internal void Show() => Shown++;
    }
}

namespace Client.MirScenes
{
    internal sealed class LoginScene : MirControls.MirScene { }
    internal static class GameScene { internal static object User; internal static void ClearServerData() { } }
}
