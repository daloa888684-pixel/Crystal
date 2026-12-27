// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.RegularExpressions;

namespace ScriptCheckup;

public sealed record Change(string File, int Line, string Before, string After);

/// <summary>改格式毛病：只动空格、大小写和文件编码这几样改了一定对的，命令和数字一律不碰。改以前先备份。</summary>
public static class Fixer
{
    /// <summary>这一处能不能自动改。</summary>
    public static bool Can(Finding finding) => finding.Id is "101" or "104" or "107" or "108" || finding.Fix == Rules.SpaceFix;

    /// <summary>先看会改哪些，不写文件。</summary>
    public static List<Change> Preview(ScanResult result) => Plan(result).SelectMany(p => p.Changes).ToList();

    /// <returns>备份放在哪个文件夹；没有要改的返回空。</returns>
    public static string Apply(ScanResult result)
    {
        var plan = Plan(result);
        if (plan.Count == 0) return "";
        string backup = Path.Combine(result.Server, $"脚本备份_{DateTime.Now:yyyyMMdd_HHmmss}");
        if (Directory.Exists(backup)) throw new UserException("刚刚才备份过，等一秒再点。");
        try
        {
            // 全部备份好了才开始改，中途出错也找得回来
            foreach (var file in plan)
            {
                string copy = Path.Combine(backup, "Envir", Path.GetRelativePath(result.Envir, file.Path));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file.Path, copy);
            }
            foreach (var file in plan)
            {
                string pending = file.Path + ".改.tmp";
                File.WriteAllText(pending, file.Text, new UTF8Encoding(file.Bom));
                File.Move(pending, file.Path, true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new UserException($"没有改完：{error.Message}\n原来的文件都在 {backup}"); }
        return backup;
    }

    private sealed record Plan1(string Path, string Text, bool Bom, List<Change> Changes);

    private static List<Plan1> Plan(ScanResult result)
    {
        var plans = new List<Plan1>();
        foreach (var group in result.Findings.Where(Can).GroupBy(f => f.File, StringComparer.OrdinalIgnoreCase))
        {
            string path = Path.Combine(result.Envir, group.Key["Envir\\".Length..].Replace('\\', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) continue;
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) continue;
            bool bom = bytes is [0xEF, 0xBB, 0xBF, ..], old = group.Any(f => f.Id == "101");
            string text = Loader.Decode(bytes, out bool gbk);
            if (gbk != old) continue; // 扫完以后文件又变过

            // 单数的是换行符，原样放回去
            string[] parts = Regex.Split(text, "(\r\n|\r|\n)");
            var changes = new List<Change>();
            foreach (var finding in group.Where(f => f.Id != "101").OrderBy(f => f.Line))
            {
                int at = (finding.Line - 1) * 2;
                if (at < 0 || at >= parts.Length) continue;
                string before = parts[at], after = Repair(before, finding);
                // 和扫的时候不一样了就不动
                if (before.Trim() != finding.Text && before.Trim().Replace('\\', Path.DirectorySeparatorChar) != finding.Text || after == before) continue;
                parts[at] = after;
                changes.Add(new Change(finding.File, finding.Line, before, after));
            }
            if (old) changes.Insert(0, new Change(group.Key, 0, "ANSI / GBK 编码", "UTF-8 编码"));
            if (changes.Count > 0) plans.Add(new Plan1(path, string.Concat(parts), bom, changes));
        }
        return plans;
    }

    private static string Repair(string line, Finding finding) => finding.Id switch
    {
        "104" => line.TrimEnd(' ', '\t', '\u3000'),
        "107" => line.TrimStart(' ', '\t', '\u3000'),
        "108" => "#IF" + line[3..],
        // 双引号里的是要给玩家看的话，不动
        _ => Regex.Replace(line, "\"[^\"]*\"|[\t\u3000]+", m => m.Value[0] == '"' ? m.Value : " ").TrimEnd(),
    };
}
