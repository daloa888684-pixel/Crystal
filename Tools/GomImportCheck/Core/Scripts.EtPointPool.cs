// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private static readonly Regex PointPoolValue = new(@"^<\$STR\((G[0-9]{1,4})\)>$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PointPoolGlobal = new(@"^G[0-9]{1,4}$", RegexOptions.CultureInvariant);
    private static readonly Regex PointPoolRecipient = new(@"^A[0-9]{1,4}$", RegexOptions.CultureInvariant);
    private static readonly Regex PointPoolScratch = new(@"\bN99[0-9]{2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private void ProtectEtPointPool(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies, string? server)
    {
        if (!_rewriter.UsesEtItemAttributes || server == null) return;

        long? maximum = null;
        string? scratch = null;
        foreach (var (doc, pages) in bodies)
        {
            if (doc.Converted || doc.Kind != ScriptKind.Npc) continue;
            var links = Links(doc);
            foreach (var (page, _, lines) in pages)
            {
                if (!links.Contains(Bare(page.Label)) || _stops.ContainsKey(Key(doc, page)) ||
                    lines.Any(line => First(line).Equals("CHECKGAMEPOINT", StringComparison.OrdinalIgnoreCase))) continue;
                for (int at = lines.Count - 5; at > 0; at--)
                {
                    if (!ReadSimplePointPool(lines, at, out int start, out string pool)) continue;
                    if (maximum == null)
                    {
                        if (!TryReadPointPoolMaximum(server, out long limit)) return;
                        maximum = limit;
                    }
                    scratch ??= FreeScratch(bodies);
                    if (scratch == null)
                    {
                        _result.Warnings.Add("没有空闲的临时整数，泡点奖池页需要手工核对入账空间。");
                        return;
                    }

                    string[] conditions = lines.GetRange(start + 1, at - start - 1).ToArray();
                    string max = maximum.Value.ToString(CultureInfo.InvariantCulture);
                    string capacity = $"CHECKGAMEPOINT > <$STR({scratch})>";
                    lines.InsertRange(start,
                    [
                        "#IF", ..conditions, $"NOT LARGE {pool} 0",
                        "#ACT", "LOCALMESSAGE \"本场暂时没有可领取的泡点。\" System", "BREAK",
                        "#IF", ..conditions, "#ACT", $"MOV {scratch} {max}", $"DEC {scratch} <$STR({pool})>",
                        "#IF", ..conditions, capacity,
                        "#ACT", "LOCALMESSAGE \"泡点余额空间不足，奖励保留在奖池。\" System", "BREAK"
                    ]);
                    _result.Changes.Add(new("", doc.Name, page.Line, page.Label, capacity,
                        "领取一次性泡点奖池前按目标配置核对整笔入账", false));
                    at = start;
                }
            }
        }
    }

    private bool TryReadPointPoolMaximum(string server, out long maximum)
    {
        string path = Path.Combine(server, "Configs", "Currencies.ini");
        try
        {
            maximum = File.Exists(path) ? CurrencySystem.ReadRules(new InIReader(path))[1].Maximum : int.MaxValue;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            maximum = 0;
            _result.Warnings.Add($"读取 Configs/Currencies.ini 的 Currency2.Maximum 失败，奖池需要手工核对：{error.Message}");
            return false;
        }
    }

    private static string? FreeScratch(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies)
    {
        var used = bodies.Values.SelectMany(value => value).SelectMany(p => p.Lines)
            .SelectMany(line => PointPoolScratch.Matches(line).Select(m => m.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Enumerable.Range(9900, 100).Select(i => "N" + i.ToString(CultureInfo.InvariantCulture))
            .FirstOrDefault(name => !used.Contains(name));
    }

    private static bool ReadSimplePointPool(List<string> lines, int at, out int start, out string pool)
    {
        start = -1;
        pool = "";
        static string[] Parts(string line) => TextFile.Columns(line.ToUpperInvariant());

        if (!lines[at].Equals("#ACT", StringComparison.OrdinalIgnoreCase) ||
            Parts(lines[at + 1]) is not ["MOV", var recipient, "<$USERNAME>"] ||
            !PointPoolRecipient.IsMatch(recipient) ||
            Parts(lines[at + 2]) is not ["MOV", var claim, "1"] || !PointPoolGlobal.IsMatch(claim) ||
            Parts(lines[at + 3]) is not ["GAMEPOINT", "+", var amount] ||
            PointPoolValue.Match(amount) is not { Success: true } input) return false;

        pool = input.Groups[1].Value;
        if (pool.Equals(claim, StringComparison.OrdinalIgnoreCase)) return false;
        start = at - 1;
        for (; start >= 0 && !lines[start].StartsWith('#'); start--) { }
        if (start < 0 || !lines[start].Equals("#IF", StringComparison.OrdinalIgnoreCase)) return false;
        var conditions = lines.GetRange(start + 1, at - start - 1).Select(Parts).ToArray();
        if (!conditions.Any(parts => parts is ["EQUAL", var name, "0"] && name == claim) ||
            conditions.Any(parts => parts.Length == 0 ||
                parts[0] is not ("EQUAL" or "CHKTIME" or "CHECKCALC" or "CHECKMAPHUMANCOUNT"))) return false;

        for (int row = at + 4; row + 1 < lines.Count; row++)
        {
            if (Parts(lines[row]) is ["MOV", var cleared, "0"] && cleared == pool)
                return lines[row + 1].Equals("BREAK", StringComparison.OrdinalIgnoreCase);
            if (First(lines[row]).ToUpperInvariant() is not
                ("LOCALMESSAGE" or "SENDCENTERMSG" or "SENDMOVEMSG" or "GUILDNOTICEMSG" or "MESSAGEBOX")) return false;
        }
        return false;
    }
}
