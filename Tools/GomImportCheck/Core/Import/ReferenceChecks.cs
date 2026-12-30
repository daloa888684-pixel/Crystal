using Server.MirEnvir;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private readonly Dictionary<(string Kind, string Name), string> _firstRows = [];

    private static (string Kind, string Name) ReferenceKey(string kind, string name)
        => (kind, name.Replace(" ", "").ToUpperInvariant());

    // 只说明原文按名字查找的实际结果，不推断作者想使用哪一个原编号。
    private void CheckReferences()
    {
        var source = _scan.Sources;
        _result.Warnings.AddRange(source.BoxWarnings);
        if (_firstRows.Count == 0) return;
        foreach (var spawn in source.Spawns) source.References.Add(("怪物", spawn.Name, spawn.Table, spawn.Line));
        var keptBase = _result.SameNames.Where(s => !s.UseGom).Select(s => ReferenceKey(s.Kind, s.Name)).ToHashSet();
        var resolved = new Dictionary<(string Kind, string Name), (string Text, bool Missing)>();
        foreach (var (kind, name, file, line) in source.References)
        {
            var key = ReferenceKey(kind, name);
            if (!_firstRows.TryGetValue(key, out string? first)) continue;
            if (!resolved.TryGetValue(key, out var match))
            {
                int? index = kind == "物品" ? ItemNamed(name)?.Index : Envir.Main.GetMonsterInfo(name)?.Index;
                string text = index == null ? $"无法唯一确认，原表首条为 {first}"
                    : keptBase.Contains(key) ? $"保留底板的引擎编号 {index}，原表首条 {first} 未采用"
                    : $"按名指向 {first}，引擎编号 {index}";
                resolved[key] = match = (text, index == null);
            }
            string at = line == 0 ? file + "（爆率文件名）" : $"{file} 第 {line} 行";
            Note("重名引用", name, $"{at}，{kind}{match.Text}。请按原编号核对。", match.Missing);
        }
    }
}
