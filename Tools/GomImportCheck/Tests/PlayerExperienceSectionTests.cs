// SPDX-License-Identifier: GPL-3.0-only

using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class PlayerExperienceSectionTests
{
    internal static void Run(string work, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(work, "人物经验样例"));
        string engine = ImportSamples.Server(Path.Combine(work, "人物经验底板"));
        string path = Path.Combine(root, "Mir200", "Exps.ini");
        const string mixed = """
            [eXp] ; 人物经验
            Level1=11
            Level7=坏数值
            Level120=4200000123
            [HeroExp]
            Level1=99
            Level120=321
            [MedicineExp]
            Level120=654
            Level145=987
            [WineExp]
            Level1=543
            """;

        var (exp, result) = Read("混合栏目", mixed);
        check("独立经验文件的人物栏优先于内置人物栏", Ini.Get(exp, "Exp", "Level1") == "11", "");
        check("其他经验栏不能覆盖人物经验", Ini.Get(exp, "Exp", "Level120") == "4200000123", "");
        check("别栏独有级别不混入人物表",
            Ini.Get(exp, "Exp", "Level145") == "4200000123" && Ini.Get(exp, "Exp", "Level500") == "4200000123", "");
        check("非法人物经验记下实际文件行号",
            result.Remarks.Any(line => line.Kind == "升级经验" && line.Text.Contains("Exps.ini 第 3 行", StringComparison.Ordinal)), "");

        var (legacy, _) = Read("旧无分栏", "Level1=19\nLevel2=41\n[MedicineExp]\nLevel1=88\nLevel2=90\n");
        check("无分栏的旧独立经验文件仍可读", Ini.Get(legacy, "Exp", "Level1") == "19" &&
            Ini.Get(legacy, "Exp", "Level2") == "41", "");

        var (setup, fallback) = Read("回退人物表", "[WineExp]\nLevel1=777\n");
        check("独立表没有人物经验时保留内置人物栏及来源",
            Ini.Get(setup, "Exp", "Level1") == "5" && fallback.Features.Any(f => f.Name == "升级经验" && f.Source == "!Setup.txt"), "");

        (string Exp, ImportResult Result) Read(string label, string contents)
        {
            File.WriteAllText(path, contents, Samples.Gbk);
            ImportResult import = Importer.Run(new() { Version = root, Server = engine, Output = Path.Combine(work, label), Trial = true });
            string data = import.Edits.Where(edit => edit.Path == "Configs/ExpList.ini")
                .Aggregate("", (previous, edit) => edit.Change(previous));
            return (data, import);
        }
    }
}
