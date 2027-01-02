// SPDX-License-Identifier: GPL-3.0-only
using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class EtSkillReferenceAliasTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        (string Name, Spell Skill)[] aliases = [("解毒术", Spell.Purification), ("擒龙手", Spell.Entrapment)];
        using (var engine = new Engine())
        {
            var et = new Rewriter(engine, [], etItemAttributes: true);
            var other = new Rewriter(engine, []);
            foreach (var (name, skill) in aliases)
            {
                string actual = string.Join("|", et.Line($"ADDSKILL {name} 1", false).Lines
                    .Concat(et.Line($"CHECKMAGIC {name}", true).Lines)
                    .Concat(et.Line($"DELSKILL {name}", false).Lines));
                check(name + " 学、查、删同一原生招",
                    actual == $"GIVESKILL {skill} 1|CHECKSKILL {skill}|REMOVESKILL {skill}", actual);
                check(name + " 其他模式不套别名", other.Line($"ADDSKILL {name}", false).Outcome == Outcome.No, "");
            }
        }

        string source = ImportSamples.Version(Path.Combine(work, "技能旧名源"),
            aliases.Select(alias => (alias.Name, 4)));
        string destination = ImportSamples.Server(Path.Combine(work, "技能旧名底板"));
        File.AppendAllText(Path.Combine(destination, "Localization", "Chinese", "Magics.txt"), "\nPurification\t解毒术\n");
        File.WriteAllText(Path.Combine(source, "Mud2", "DB", "Magic.csv"), """
            MagID,MagName,NeedL1,Spell,DefSpell
            34,解毒术,99,100,70
            71,擒龙手,98,96,65
            """, Samples.Gbk);
        var converted = Importer.Run(new()
        {
            Version = source, Server = destination, Output = Path.Combine(work, "技能旧名预转"),
            Trial = true, EtItemAttributes = true, UseGom = ["技能"],
        });
        foreach (var (name, skill) in aliases)
        {
            check(name + " 技能书指向原生招", converted.Items.Any(item => item.Name == name &&
                item.Type == ItemType.Book && item.Shape == (int)skill), "");
            check(name + " 只转引用名称，底板技能参数原样",
                !converted.Magics.Any(magic => magic.Spell == skill) &&
                converted.Remarks.Any(remark => remark.Name == name && remark.Text.Contains("沿用底板技能参数")), "");
        }
    }
}
