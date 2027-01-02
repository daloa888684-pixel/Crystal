// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using GomImportCheck.Import;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private void ProtectEtPointRecycling(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies, string? server)
    {
        if (!_rewriter.UsesEtItemAttributes || server == null) return;

        // GAMEPOINT 对应第二项自定义货币。缺省值跟服务端货币配置相同。
        string path = Path.Combine(server, "Configs", "Currencies.ini");
        string? configured = File.Exists(path) ? Ini.Get(File.ReadAllText(path), "Currency2", "Maximum") : null;
        if (!long.TryParse(configured ?? int.MaxValue.ToString(CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out long maximum))
        {
            _result.Warnings.Add("Configs/Currencies.ini 的 Currency2.Maximum 无法读取为非负整数，未自动为回收页补泡点空间判断。");
            return;
        }

        foreach (var (doc, pages) in bodies)
        {
            if (doc.Converted || doc.Kind != ScriptKind.Npc) continue;
            var links = Links(doc);

            foreach (var (page, _, lines) in pages)
            {
                if (!links.Contains(Bare(page.Label)) || _stops.ContainsKey(Key(doc, page)) ||
                    lines.Any(line => First(line).Equals("CHECKGAMEPOINT", StringComparison.OrdinalIgnoreCase))) continue;

                for (int index = lines.Count - 6; index >= 0; index--)
                {
                    if (!TryFixedPointRecycling(lines, index, out long reward)) continue;

                    string check = reward > maximum
                        ? "CHECKGAMEPOINT >= 0"
                        : $"CHECKGAMEPOINT > {(maximum - reward).ToString(CultureInfo.InvariantCulture)}";
                    lines.InsertRange(index,
                    [
                        "#IF",
                        lines[index + 1],
                        check,
                        "#ACT",
                        "MESSAGEBOX 泡点余额没有足够空间，无法完整入账，原件未回收。",
                        "BREAK"
                    ]);
                    _result.Changes.Add(new("", doc.Name, page.Line, page.Label, check,
                        "回收前按目标配置检查泡点入账空间", false));
                }
            }
        }
    }

    private static bool TryFixedPointRecycling(List<string> lines, int index, out long reward)
    {
        reward = 0;
        if (!lines[index].Equals("#IF", StringComparison.OrdinalIgnoreCase) ||
            !lines[index + 2].Equals("#ACT", StringComparison.OrdinalIgnoreCase) ||
            TextFile.Columns(lines[index + 1].ToUpperInvariant()) is not ["CHECKITEM", var checkedName, var checkedCount] ||
            TextFile.Columns(lines[index + 3].ToUpperInvariant()) is not ["TAKE", var takenName, var takenCount] ||
            takenName != checkedName || takenName.Contains('<') || takenCount != checkedCount ||
            !ushort.TryParse(takenCount, NumberStyles.None, CultureInfo.InvariantCulture, out ushort count) || count == 0 ||
            TextFile.Columns(lines[index + 4].ToUpperInvariant()) is not ["GAMEPOINT", "+", var points] ||
            !long.TryParse(points, NumberStyles.None, CultureInfo.InvariantCulture, out reward) || reward == 0) return false;

        for (int after = index + 5; after < lines.Count; after++)
        {
            string action = First(lines[after]).ToUpperInvariant();
            if (action == "BREAK") return true;
            if (action is not ("MESSAGEBOX" or "LOCALMESSAGE" or "SENDMOVEMSG" or "GUILDNOTICEMSG" or "SENDCENTERMSG")) return false;
        }

        return false;
    }
}
