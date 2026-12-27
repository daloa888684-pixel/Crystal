using System.Globalization;
using System.Text;

namespace Server.MirEnvir;

/// <summary>PLAYMUSIC 用的对照表 Configs\GomSounds.txt：老版本的声音文件名对应客户端 Sound 文件夹里的几号声音（claude/gom-cmd5-common）。</summary>
internal static class ClassicGomSounds
{
    private static readonly Dictionary<string, int> Sounds = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _read;
    private static long _nextLook;

    internal static bool TryFind(string file, out int sound)
    {
        Refresh();
        return Sounds.TryGetValue(Path.GetFileName(file.Trim('"').Replace('\\', '/')), out sound);
    }

    private static void Refresh()
    {
        if (Environment.TickCount64 < _nextLook) return;
        _nextLook = Environment.TickCount64 + 5000;
        string path = Path.Combine(Settings.ConfigPath, "GomSounds.txt");
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Settings.ConfigPath);
                File.WriteAllLines(path,
                [
                    "; 脚本里 PLAYMUSIC 100.mp3 放的是几号声音。一行一个：文件名 空格 编号。改完几秒内生效。",
                    "; 编号就是客户端 Sound 文件夹里的文件：编号 12345 对应 1234-5.wav 或 1234-5.mp3（个位前面加横杠）。",
                    "; 把版本自带的声音改成这样的名字放进客户端 Sound 文件夹，挑没人用的号，比如 1900-0 就写 19000。",
                    ";100.mp3 19000",
                ], new UTF8Encoding(true));
            }
            DateTime time = File.GetLastWriteTimeUtc(path);
            if (time == _read) return;
            var lines = GomTextFiles.ReadLines(path, out string error);
            if (lines == null) { MessageQueue.Instance.Enqueue("GomSounds.txt：" + error); return; }
            _read = time;
            Sounds.Clear();
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0 || GomTextFiles.IsComment(line)) continue;
                string[] words = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 2 && int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number is > 0 and <= 20_000) Sounds[words[0]] = number;
                else MessageQueue.Instance.Enqueue($"GomSounds.txt 这一行没用上，要写 文件名 编号（1 到 20000）：{line}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue("GomSounds.txt 读取失败 " + ex.Message);
        }
    }
}
