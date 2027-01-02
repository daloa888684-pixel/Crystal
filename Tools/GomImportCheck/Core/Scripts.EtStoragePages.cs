// SPDX-License-Identifier: GPL-3.0-only

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private Rewrite? FreeEtThirdStoragePage(ScriptDoc doc, ScriptPage page, int number, string line)
    {
        if (!_rewriter.UsesEtItemAttributes || doc.Converted ||
            !IsEtOpenStorageLine(line, "3") || HasStakes(page)) return null;

        string[] prior = page.Lines.TakeWhile(row => row.Line < number)
            .Select(row => TextFile.StripComment(row.Text).Trim())
            .Where(text => !TextFile.Skip(text)).TakeLast(2).ToArray();
        if (prior is not [var action, var second] || !action.Equals("#ACT", StringComparison.OrdinalIgnoreCase) ||
            !IsEtOpenStorageLine(second, "2")) return null;

        const string command = "SETSTORAGEOPEN 3 1";
        return _engine.Probe(command, false).Verdict == Verdict.Ok
            ? new(Outcome.Auto, "SETSTORAGEOPEN", [command], "同一免费动作先永久开启第二页，再开启第三页")
            : null;
    }

    private static bool IsEtOpenStorageLine(string line, string page)
    {
        string[] words = TextFile.Columns(TextFile.StripComment(line));
        return words.Length > 0 && words[0].Equals("SETSTORAGEOPEN", StringComparison.OrdinalIgnoreCase) &&
            Rewriter.IsEtPermanentStorageOpen(words[1..], page);
    }
}
