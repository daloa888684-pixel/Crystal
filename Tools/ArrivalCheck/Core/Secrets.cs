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
        { "geem2", "v8m2", "lfm2", "gameofmir", "legend", "data", "resources", "client", "server", "config", "password", "mirserver", "market_def", "envir" };

    private const string Words = @"(?:解压|提取|压缩包|补丁)?(?:密码|口令)|提取码|解压码|访问码|passwords?|passwd|pass|pwd";
    /// <summary>“密码xxx”。前面是“免”“无”的是在说不用密码；后面跟着“文件”“表”的是在说这个文件是什么。</summary>
    private static readonly Regex After = new($@"(?:(?<![免无没])(?<tag>(?:解压|提取|压缩包|补丁)?(?:密码|口令)|提取码|解压码|访问码)|(?<![A-Za-z])(?<tag>passwords?|passwd|pass|pwd)(?![A-Za-z]))(?<sep>[\s:：=\-_是为]*)(?!(?:文件|表|清单|说明|本|在|见)(?:[.\\/\s]|$))(?<value>[^\\/\s.:：=\-_][^\\/\s]*?)(?<end>\.[A-Za-z0-9]{{1,4}})?(?=$|[\\/\s])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>“xxx是解压密码”。</summary>
    private static readonly Regex Before = new($@"(?<value>[^\\/\s]{{2,}}?)(?<tag>[\s_\-]*(?:是|为|就是)(?:{Words}))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public const string Mask = "＊＊＊";

    /// <summary>后面带着备注或者别的列的，每一截都记下。</summary>
    public void Saw(string password)
    {
        foreach (string part in Regex.Split(password, @"[|,;\t\s]+|//").Append(password))
        {
            string secret = Regex.Replace(part.Trim(), $@"^(?:{Words})[\s:：=]*", "", RegexOptions.IgnoreCase);
            if (secret.Length >= 4 && !Public.Contains(secret)) _seen.Add(secret);
        }
    }

    /// <summary>看到过的密码遮掉。纯数字的不在整句话里遮，不然个数、图号也跟着没了。</summary>
    public string Cover(string text) => Cover(text, false);

    private string Cover(string text, bool numbers)
    {
        foreach (string secret in _seen.OrderByDescending(s => s.Length))
            if ((numbers || !secret.All(char.IsAsciiDigit)) && text.Contains(secret, StringComparison.OrdinalIgnoreCase)) text = text.Replace(secret, Mask, StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>文件名、文件夹名：看到过的密码遮掉，名字里写着“密码xxx”的也遮掉。</summary>
    public string Hide(string name)
    {
        name = Before.Replace(Cover(name, true), m => Mask + m.Groups["tag"].Value);
        return After.Replace(name, m => m.Groups["tag"].Value + m.Groups["sep"].Value + Mask + m.Groups["end"].Value);
    }
}
