// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

/// <param name="Example">编码转换时举的例子：引擎现在读成什么，转完是什么。不算一处改动。</param>
public sealed record Change(string File, int Line, string Before, string After, bool Example = false);

/// <summary>
/// 改格式毛病：只动空格、大小写和文件编码这几样改了一定对的，命令和数字一律不碰。
/// 编码认不准的文件整个不动。改以前先备份，备份和写完的都读回来核对，对不上就全部还原。
/// </summary>
public static class Fixer
{
    /// <summary>这一处能不能自动改。</summary>
    public static bool Can(Finding finding) => !finding.Untouchable && (finding.Id is "104" or "107" or "108" || finding.Id == "101" && finding.Fix == Loader.EncodingFix || finding.Fix.StartsWith(Rules.SpaceFix));

    /// <summary>先看会改哪些，不写文件。</summary>
    public static List<Change> Preview(ScanResult result) => Plan(result).SelectMany(p => p.Changes).ToList();

    /// <returns>备份放在哪个文件夹；没有要改的返回空。</returns>
    public static string Apply(ScanResult result)
    {
        var plan = Plan(result);
        if (plan.Count == 0) return "";
        string backup = Path.Combine(result.Server, $"脚本备份_{DateTime.Now:yyyyMMdd_HHmmss}");
        if (Directory.Exists(backup)) throw new UserException("刚刚才备份过，等一秒再点。");
        string Copy(PlannedFile file) => Path.Combine(backup, "Envir", Path.GetRelativePath(result.Envir, file.Path));
        var touched = new List<PlannedFile>();
        try
        {
            // 全部备份好、核对过了才开始改
            foreach (var file in plan)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Copy(file))!);
                File.WriteAllBytes(Copy(file), file.Original);
                Same(Copy(file), file.Original);
            }
            foreach (var file in plan)
            {
                string pending = file.Path + ".改.tmp";
                Same(file.Path, file.Original);
                try
                {
                    File.WriteAllBytes(pending, file.Result);
                    Same(pending, file.Result);
                    touched.Add(file);
                    File.Move(pending, file.Path, true);
                }
                finally { File.Delete(pending); }
                Same(file.Path, file.Result);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            var left = touched.Where(f => !Restore(f)).Select(f => Path.GetFileName(f.Path)).ToList();
            string why = error is FileMismatch ? error.Message : "有文件写不进去，可能正被别的程序占着，或者没有权限";
            throw new UserException($"没有改：{why}。" + (left.Count == 0 ? "脚本都还是原来的样子。" : $"这几个没能还原，从备份里拷回来：{string.Join("、", left)}") + $"\n备份在 {backup}");
        }
        return backup;
    }

    private sealed class FileMismatch(string message) : IOException(message);

    private static void Same(string path, byte[] expected)
    {
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected)) throw new FileMismatch($"{Path.GetFileName(path)} 和刚才看到的不一样，可能别的程序正在改它");
    }

    private static bool Restore(PlannedFile file)
    {
        try { if (File.ReadAllBytes(file.Path).AsSpan().SequenceEqual(file.Result)) File.WriteAllBytes(file.Path, file.Original); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private sealed record PlannedFile(string Path, byte[] Original, byte[] Result, List<Change> Changes);

    private static List<PlannedFile> Plan(ScanResult result)
    {
        var plans = new List<PlannedFile>();
        foreach (var group in result.Findings.Where(Can).GroupBy(f => f.File, StringComparer.OrdinalIgnoreCase))
        {
            string path = Path.Combine(result.Envir, group.Key["Envir\\".Length..].Replace('\\', Path.DirectorySeparatorChar));
            if (!File.Exists(path) || TextFile.Bytes(path) is not { } bytes || bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) continue;
            var read = TextFile.Read(bytes);
            bool old = group.Any(f => f.Id == "101");
            // 认不准的不动；扫完以后文件又变过的也不动
            if (read.Coding != (old ? Coding.Old : Coding.Fine)) continue;
            byte[] back = old ? TextFile.Gbk.GetBytes(read.Text) : [.. read.Bom ? Encoding.UTF8.Preamble : [], .. TextFile.StrictUtf8.GetBytes(read.Text)];
            if (!back.AsSpan().SequenceEqual(bytes)) continue;

            // 单数的是换行符，原样放回去
            string[] parts = Regex.Split(read.Text, "(\r\n|\r|\n)");
            var changes = new List<Change>();
            if (old) changes.AddRange(Examples(group.Key, bytes, parts));
            foreach (var finding in group.Where(f => f.Id != "101").OrderBy(f => f.Line))
            {
                int at = (finding.Line - 1) * 2;
                if (at < 0 || at >= parts.Length) continue;
                string before = parts[at], after = Repair(before, finding);
                // 和扫的时候不一样了就不动
                if (Gaps(before) != Gaps(finding.Text) && Gaps(before.Replace('\\', Path.DirectorySeparatorChar)) != Gaps(finding.Text) || after == before) continue;
                parts[at] = after;
                changes.Add(new Change(finding.File, finding.Line, before, after));
            }
            string text = string.Concat(parts);
            // 除了空白和 #IF 的大小写，一个字都不能多、不能少
            if (changes.Count == 0 || Bare(text) != Bare(read.Text)) continue;
            plans.Add(new PlannedFile(path, bytes, [.. read.Bom ? Encoding.UTF8.Preamble : [], .. TextFile.StrictUtf8.GetBytes(text)], changes));
        }
        return plans;
    }

    /// <summary>转编码只有人看得出对不对，挑几行中文把现在的和转完的摆在一起。</summary>
    private static IEnumerable<Change> Examples(string file, byte[] bytes, string[] parts)
    {
        yield return new Change(file, 0, "ANSI / GBK 编码", "UTF-8 编码");
        string[] seen = Regex.Split(Encoding.UTF8.GetString(bytes), "\r\n|\r|\n");
        var rows = Enumerable.Range(0, (parts.Length + 1) / 2).Where(i => i < seen.Length && parts[i * 2].Any(c => c >= 0x4E00)).ToList();
        foreach (int i in rows.OrderByDescending(i => parts[i * 2].Count(c => c >= 0x4E00)).Take(4).Order()) yield return new Change(file, i + 1, seen[i].Trim(), parts[i * 2].Trim(), true);
    }

    /// <summary>引擎读进来会把 Tab 换成空格，比的时候当成一样。</summary>
    private static string Gaps(string text) => Regex.Replace(text, "[ \t]+", " ").Trim();

    private static string Bare(string text) => Regex.Replace(text, "[ \t\u3000]+", "").Replace("#if", "#IF", StringComparison.OrdinalIgnoreCase);

    private static string Repair(string line, Finding finding) => finding.Id switch
    {
        "104" => line.TrimEnd(' ', '\t', '\u3000'),
        "107" => line.TrimStart(' ', '\t', '\u3000'),
        "108" => "#IF" + line[3..],
        // 双引号里的是要给玩家看的话，不动
        _ => Regex.Replace(line, "\"[^\"]*\"|[\t\u3000]+", m => m.Value[0] == '"' ? m.Value : " ").TrimEnd(),
    };
}
