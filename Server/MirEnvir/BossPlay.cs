using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirDatabase;

namespace Server.MirEnvir;

// 编号只在本区的怪物库里查，不按显示名合并，也不改变刷新和倒计时名单。
internal static class BossPlay
{
    internal sealed record Rule(byte[] Tenths, string KillNotice, bool ZeroGuard);
    private static volatile Dictionary<int, Rule> _rules = new();

    internal static Rule For(MonsterInfo info) => info == null ? null : _rules.GetValueOrDefault(info.Index);

    internal static void Load(Envir world)
    {
        string file = Path.Combine(Settings.ConfigPath, "首领玩法.ini");
        var result = new Dictionary<int, Rule>();
        var seen = new HashSet<int>();
        var values = new Dictionary<string, (int Line, string Text)>();
        int line = 0, id = 0;
        bool active = false, waiting = true;
        void Bad(int at, string reason) =>
            MessageQueue.Instance.Enqueue($"配置报错｜{file}｜第 {Math.Max(at, 1)} 行｜{reason}");

        try
        {
            if (File.Exists(file))
            {
                if (new FileInfo(file).Length > 128 * 1024) Bad(1, "首领玩法文件超过 128 KB，整份停用");
                else
                {
                    foreach (string row in File.ReadLines(file, new UTF8Encoding(false, true)))
                    {
                        line++;
                        string text = row.Trim();
                        if (text.Length == 0 || text[0] is '#' or ';') continue;
                        if (text[0] == '[')
                        {
                            Complete();
                            values.Clear();
                            waiting = active = false;
                            if (!text.EndsWith(']') ||
                                !int.TryParse(text.AsSpan(1, text.Length - 2).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                                id <= 0 || world.GetMonsterInfo(id) == null)
                                Bad(line, $"段名要填本区已有的怪物编号，找不到「{text}」，跳过这段");
                            else if (!seen.Add(id)) Bad(line, $"怪物编号 {id} 重复，保留第一段");
                            else active = true;
                            continue;
                        }
                        if (waiting) { Bad(line, "请先写 [怪物编号]"); continue; }
                        if (!active) continue;
                        int at = text.IndexOf('=');
                        if (at <= 0) { Bad(line, "请写 项目=内容"); continue; }
                        string key = text[..at].Trim();
                        if (key is not ("鞭尸次数" or "鞭尸折扣" or "击杀喊话" or "零经验护卫"))
                        {
                            Bad(line, $"没有「{key}」这一项");
                            continue;
                        }
                        if (!values.TryAdd(key, (line, text[(at + 1)..].Trim()))) Bad(line, $"{key} 重复，保留第一项");
                    }
                    Complete();
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            result.Clear();
            Bad(line, "文件读不出或不是 UTF-8，整份停用");
        }
        _rules = result;

        void Complete()
        {
            if (!active) return;
            var count = values.GetValueOrDefault("鞭尸次数");
            var rate = values.GetValueOrDefault("鞭尸折扣");
            byte[] tenths = null;
            if (!string.IsNullOrEmpty(count.Text) || !string.IsNullOrEmpty(rate.Text))
            {
                if (!byte.TryParse(count.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte n) || n is < 1 or > 5)
                    Bad(count.Line > 0 ? count.Line : rate.Line, "鞭尸次数和折扣要一起填，次数为 1 至 5，未开追加掉落");
                else
                {
                    string[] parts = (rate.Text ?? "").Split([',', '，'], StringSplitOptions.TrimEntries);
                    var chances = new byte[n];
                    bool valid = parts.Length == 1 || parts.Length == n;
                    for (int i = 0; valid && i < n; i++)
                        valid = byte.TryParse(parts[parts.Length == 1 ? 0 : i], NumberStyles.None, CultureInfo.InvariantCulture, out chances[i])
                                && chances[i] <= 10;
                    if (valid) tenths = chances;
                    else Bad(rate.Line > 0 ? rate.Line : count.Line, $"鞭尸折扣要填一个或 {n} 个 0 至 10 的整数，用逗号隔开，未开追加掉落");
                }
            }

            var shout = values.GetValueOrDefault("击杀喊话");
            string message = string.IsNullOrEmpty(shout.Text) ? null : shout.Text;
            if (message != null && (message.Length > 120 || message.Any(char.IsControl) ||
                Regex.Replace(message, @"\{(boss|killer|where|map|x|y)\}", "").IndexOfAny(['{', '}']) >= 0))
            {
                Bad(shout.Line, "击杀喊话最多 120 字，只支持 {boss}、{killer}、{where}、{map}、{x}、{y}，沿用原公告");
                message = null;
            }
            var guard = values.GetValueOrDefault("零经验护卫");
            if (guard.Text is not (null or "" or "开" or "关")) Bad(guard.Line, "零经验护卫只填开或关，沿用原经验");
            if (tenths != null || message != null || guard.Text == "开")
                result.Add(id, new Rule(tenths, message, guard.Text == "开"));
        }
    }
}
