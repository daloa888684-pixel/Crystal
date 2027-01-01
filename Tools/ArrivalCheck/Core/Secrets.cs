using System.Text.RegularExpressions;

namespace ArrivalCheck;

/// <summary>
/// 看到的密码只在内存里比对，不写进报告、明细和日志。凡是写出去的字都从这里过一遍：
/// 从版本里抄出来的名字用 Hide，我们自己写的整句话用 Cover。
/// </summary>
public sealed class Secrets
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    /// <summary>这些是引擎和图库的公开名字，恰好也有人拿来当密码，遮了反而看不懂。</summary>
    private static readonly HashSet<string> Public = new(StringComparer.OrdinalIgnoreCase)
        { "geem2", "v8m2", "lfm2", "gameofmir", "legend", "data", "resources", "client", "server", "config", "password", "mirserver" };
    private static readonly Regex Named = new(@"(?<tag>密码|口令|passwords?|passwd|pwd)(?<sep>[\s:：=\-_是为]*)(?<value>[^\\/\s]+?)(?<end>\.[A-Za-z0-9]{1,4})?(?=$|[\\/\s])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public const string Mask = "＊＊＊";

    public void Saw(string password)
    {
        password = password.Trim();
        if (password.Length >= 4 && !Public.Contains(password)) _seen.Add(password);
    }

    /// <summary>看到过的密码遮掉。</summary>
    public string Cover(string text)
    {
        foreach (string secret in _seen.OrderByDescending(s => s.Length))
            if (text.Contains(secret, StringComparison.OrdinalIgnoreCase)) text = text.Replace(secret, Mask, StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>文件名、文件夹名：看到过的密码遮掉，名字里写着“密码xxx”的也遮掉。</summary>
    public string Hide(string name)
    {
        return Named.Replace(Cover(name), m => m.Groups["value"].Value is "本" or "文件" or "表" or "清单" or "说明" ? m.Value : m.Groups["tag"].Value + m.Groups["sep"].Value + Mask + m.Groups["end"].Value);
    }
}
