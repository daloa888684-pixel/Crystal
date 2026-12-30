// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    // 只带脚本明确读取的 ini 区段和键。动态文件、区段和键不能据此猜出原来的存档。
    private sealed record InitialField(string Section, string Key, string Value, int Line)
    {
        public bool Selected { get; set; }
    }

    private readonly Dictionary<string, Dictionary<string, InitialField>> _initialKeys = new(StringComparer.OrdinalIgnoreCase);

    private void WriteInitialValues()
    {
        foreach (var (file, fields) in _initialKeys)
        {
            // QuestDiary 下的 txt 可能已被当成名单收进来。初值文件只保留被读取的键。
            string path = "Envir/" + file;
            _lists.Remove(file);
            _result.Output.Remove(path);
            var selected = fields.Values.Where(f => f.Selected).ToArray();
            if (selected.Length == 0) continue;
            _result.Output[path] = Import.Ini.Set("",
                selected.Select(field => (field.Section, field.Key, field.Value)));
        }
    }

    private static string[] InitialArguments(string line) =>
        Regex.Matches(TextFile.StripComment(line), @"""[^""]*""|\S+").Select(m => m.Value.Trim('"')).ToArray();

    private static bool InitialFile(string file) => Path.GetExtension(file).ToLowerInvariant() is ".ini" or ".txt";
    private static bool DynamicField(string s) =>
        s.Contains('<') || s.Contains('$') || s.Contains('%') || ScriptVars.TryParseVar(s, out _);

    // 第一次领奖时才建立的键，允许原读写命令从零开始。动作可能写在另一个脚本里。
    private HashSet<string>? _writtenFields;
    private HashSet<string> WrittenFields()
    {
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in _docs.Values.SelectMany(d => d.Pages))
        foreach (string action in Acts(page))
        {
            if (!action.StartsWith("WRITECONFIGFILEITEM", StringComparison.OrdinalIgnoreCase)) continue;
            var args = InitialArguments(action);
            if (args.Length < 5 || !args[0].Equals("WRITECONFIGFILEITEM", StringComparison.OrdinalIgnoreCase) ||
                !InitialFile(args[1]) || args.Skip(1).Take(3).Any(DynamicField) ||
                !args.Skip(4).Any(v => !v.Equals("FAST", StringComparison.OrdinalIgnoreCase) && !v.Equals("OLDMODE", StringComparison.OrdinalIgnoreCase)) ||
                !GomTextFiles.TryResolve(args[1], out string file, out _)) continue;
            fields.Add(file + "\0" + args[2] + "\0" + args[3]);
        }
        return fields;
    }

    private string InitialValue(string command)
    {
        var args = InitialArguments(command);
        if (args.Length < 5 || !InitialFile(args[1]) || args.Skip(1).Take(3).Any(DynamicField)) return "";
        bool numeric = ScriptVars.TryParseTarget(args[4], out var target) && !target.IsString;
        return SelectValue(args[1], args[2], args[3], numeric, false);
    }

    // 从零开始的试搬服只能装入全局初值。后续 LOADVAR 不回滚脚本已经改过的数。
    private string InitialGlobal(string command, ref string note)
    {
        var args = InitialArguments(command);
        if (args.Length < 4 || !ScriptVars.TryParseScope(args[1], out var scope) || scope != ScriptVars.VarScope.Global) return "";
        if (args.Length != 4 || !Regex.IsMatch(args[2], @"^[\p{L}\p{N}_-]{1,64}$") || DynamicField(args[3]) || !InitialFile(args[3]))
            return "请核对全局变量名和初值文件，只能从固定的 ini 或 txt 读取";
        string trouble = SelectValue(args[3], "GLOBAL", args[2], true, true);
        if (trouble.Length == 0) note = "试搬新服时从 [GLOBAL] 装入一次整数，之后由引擎随存档保存";
        return trouble;
    }

    private string SelectValue(string path, string group, string key, bool numeric, bool global)
    {
        if (group.IndexOfAny(['[', ']']) >= 0 || key.Contains('=')) return "初值的区段或键名无效";
        if (!GomTextFiles.TryResolve(path, out string full, out string why)) return why;
        // LOADVAR 装入的是独立的全局变量，写 ini 不能代替它的初值。
        bool CreatedByScript() => !global && (_writtenFields ??= WrittenFields()).Contains(full + "\0" + group + "\0" + key);
        string name = GameVersion.Normalize(path);
        if (_version.RealName(name) is not { } file)
            return CreatedByScript() ? "" : $"找不到初值文件 {name}，请核对后再启用";
        if (_docs.ContainsKey(file)) return $"{file} 已作为脚本使用，不能再当初值文件";
        if (!_initialKeys.TryGetValue(file, out var keys))
        {
            if (ListFile(file) is not { State: FileState.Normal, BadCharacters: 0 } ini)
                return $"初值文件 {file} 读不出来或含有无法辨认的字";
            _initialKeys[file] = keys = new(StringComparer.OrdinalIgnoreCase);
            string section = "";
            var sections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ini.Lines.Length; i++)
            {
                string line = ini.Lines[i].Trim();
                if (GomTextFiles.IsComment(line)) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    section = line[1..^1].Trim();
                    if (!sections.Add(section))
                    {
                        _result.Warnings.Add($"{file} 第 {i + 1} 行，[{section}] 区段重复，引擎只读第一段");
                        section = "";
                    }
                    continue;
                }
                int at = line.IndexOf('=');
                if (at <= 0 || section.Length == 0) continue;
                string nameInFile = line[..at].Trim();
                var field = new InitialField(section, nameInFile, line[(at + 1)..].Trim(), i + 1);
                if (!keys.TryAdd(section + "\0" + nameInFile, field))
                    _result.Warnings.Add($"{file} 第 {i + 1} 行，[{section}] 下的 {nameInFile} 重复，沿用第一项");
            }
        }
        if (!keys.TryGetValue(group + "\0" + key, out var value))
            return CreatedByScript() ? "" : $"{file} 没有 [{group}] 下的 {key}，请核对初值";
        long number = 0;
        if (numeric && !long.TryParse(value.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
            return $"{file} 第 {value.Line} 行，[{value.Section}] 下的 {value.Key} 需要整数，请核对初值";

        if (global)
        {
            string id = ScriptVars.Named(null, ScriptVars.VarScope.Global, key, false).Key;
            if (_result.InitialGlobals.TryGetValue(id, out long previous) && previous != number)
                return $"{file} 第 {value.Line} 行，全局变量 {key} 有不同初值，请核对来源";
            _result.InitialGlobals[id] = number;
        }
        else value.Selected = true;
        return "";
    }
}
