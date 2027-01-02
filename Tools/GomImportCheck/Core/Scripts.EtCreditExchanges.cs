// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private void ProtectEtCreditExchanges(Dictionary<ScriptDoc, List<(ScriptPage Page, string Label, List<string> Lines)>> bodies)
    {
        if (!_rewriter.UsesEtItemAttributes) return;

        foreach (var (doc, pages) in bodies)
        {
            if (doc.Converted || doc.Kind is not (ScriptKind.Npc or ScriptKind.Diary)) continue;

            foreach (var (page, _, lines) in pages)
            {
                if (_stops.ContainsKey(Key(doc, page)) ||
                    lines.Any(line => First(line).Equals("CHECKCREDIT", StringComparison.OrdinalIgnoreCase))) continue;

                for (int index = lines.Count - 6; index >= 0; index--)
                {
                    if (!TryFixedCreditExchange(lines, index, out uint grant)) continue;

                    string limit = (uint.MaxValue - grant).ToString(CultureInfo.InvariantCulture);
                    string check = $"CHECKCREDIT > {limit}";
                    lines.InsertRange(index,
                    [
                        "#IF",
                        lines[index + 1],
                        check,
                        "#ACT",
                        "MESSAGEBOX 元宝余额接近上限，无法足额到账，本次未扣泡点。",
                        "BREAK"
                    ]);
                    _result.Changes.Add(new("", doc.Name, page.Line, page.Label, check,
                        "足额兑换前检查元宝还有完整的入账空间", false));
                }
            }
        }
    }

    private static bool TryFixedCreditExchange(List<string> lines, int index, out uint grant)
    {
        grant = 0;
        if (!lines[index].Equals("#IF", StringComparison.OrdinalIgnoreCase) ||
            !lines[index + 2].Equals("#ACT", StringComparison.OrdinalIgnoreCase) ||
            TextFile.Columns(lines[index + 1].ToUpperInvariant()) is not ["CHECKGAMEPOINT", (">" or ">=") and var compare, var minimum] ||
            TextFile.Columns(lines[index + 3].ToUpperInvariant()) is not ["GAMEPOINT", "-", var charge] ||
            TextFile.Columns(lines[index + 4].ToUpperInvariant()) is not ["GIVECREDIT", var credit] ||
            !uint.TryParse(minimum, NumberStyles.None, CultureInfo.InvariantCulture, out uint required) ||
            !uint.TryParse(charge, NumberStyles.None, CultureInfo.InvariantCulture, out uint fee) ||
            !uint.TryParse(credit, NumberStyles.None, CultureInfo.InvariantCulture, out grant) ||
            fee == 0 || grant == 0 || (compare == ">" ? (ulong)required + 1 : required) != fee) return false;

        // 原动作只有扣泡点、发元宝、可选提示、结束时，拒绝路径才可以提前结束。
        for (int after = index + 5; after < lines.Count; after++)
        {
            string action = First(lines[after]).ToUpperInvariant();
            if (action == "BREAK") return true;
            if (action is not ("MESSAGEBOX" or "LOCALMESSAGE")) return false;
        }

        return false;
    }
}
