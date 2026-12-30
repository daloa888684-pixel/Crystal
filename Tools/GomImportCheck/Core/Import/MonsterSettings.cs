using System.Globalization;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private sealed record FixedAttack(string At, byte Range);

    // 规则按怪物名生效，不能拿这一只的配置去推同 Race 的其他怪。
    private Dictionary<string, FixedAttack> ReadFixedAttacks(IEnumerable<string> names)
    {
        var known = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rules = new Dictionary<string, FixedAttack>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, path) in _scan.Version.Files)
        {
            string ext = Path.GetExtension(file).ToUpperInvariant();
            if (ext is not (".INI" or ".TXT" or ".CFG")) continue;
            string stem = Path.GetFileNameWithoutExtension(file);
            string folder = (Path.GetDirectoryName(file) ?? "").Replace('\\', '/').Split('/').Last().ToUpperInvariant();
            bool Named(string value) => value.ToUpperInvariant() is "MONAI" or "MONSTERAI" or "MONCONFIG" or "MONSTERCONFIG"
                or "MONSETTING" or "MONSETTINGS" or "MONSTERSETTINGS" or "怪物配置" or "怪物行为";
            bool grouped = Named(stem);
            if (!grouped && !Named(folder) && (!known.Contains(stem) ||
                ext == ".TXT" && (!folder.StartsWith("MON") || folder == "MONITEMS"))) continue;

            if (Lines(path, file) is not { } lines) continue;
            var fields = new Dictionary<string, (string Value, int Line)>();
            string name = grouped ? "" : stem;
            int section = 1;
            bool invalid = false;

            void Reject(int line, string why)
            {
                Note("怪物单独配置", name, $"{file} 第 {line} 行，{why}，保留原行为", true);
                invalid = true;
            }

            static bool? Flag(string value) => value.ToUpperInvariant() switch
            {
                "1" or "TRUE" or "YES" or "ON" or "是" or "开" => true,
                "0" or "FALSE" or "NO" or "OFF" or "否" or "关" => false,
                _ => null
            };

            void Finish()
            {
                if (fields.Count == 0) return;
                if (!known.Contains(name)) { Reject(section, $"怪物表找不到“{name}”"); return; }
                if (_firstRows.ContainsKey(ReferenceKey("怪物", name))) { Reject(section, "怪物表有重名，不能确定对应关系"); return; }
                if (!sources.TryAdd(name, $"{file} 第 {section} 行"))
                {
                    rules.Remove(name);
                    Reject(section, $"与 {sources[name]} 重复配置");
                    return;
                }
                if (invalid) return;
                if (!fields.TryGetValue("固定", out var fixedAt) || !fields.TryGetValue("攻击", out var attack) ||
                    !fields.TryGetValue("范围", out var range))
                {
                    Reject(section, "须同时写明固定位置、是否攻击和攻击范围");
                    return;
                }
                bool? stationary = Flag(fixedAt.Value);
                bool? enabled = Flag(attack.Value);
                if (stationary == null) Reject(fixedAt.Line, "移动或固定开关应为 0 或 1");
                if (enabled == null) Reject(attack.Line, "攻击开关应为 0 或 1");
                if (!byte.TryParse(range.Value, NumberStyles.None, CultureInfo.InvariantCulture, out byte distance) ||
                    distance is < 1 or > Globals.DataRange)
                    Reject(range.Line, $"攻击范围应为 1 至 {Globals.DataRange} 的整数");
                if (invalid) return;
                if (enabled == false) { Reject(attack.Line, "关闭攻击不能套用定点攻击，请手工选择行为"); return; }
                if (stationary != true) { Reject(fixedAt.Line, "移动怪物不套用定点攻击，请核对攻击距离"); return; }
                rules.Add(name, new($"{file} 第 {range.Line} 行", distance));
            }

            for (int i = 0; i < lines.Length; ++i)
            {
                if (TextFile.Skip(lines[i])) continue;
                string text = TextFile.StripTight(lines[i]).Trim();
                if (text.StartsWith('[') && text.EndsWith(']'))
                {
                    if (grouped)
                    {
                        Finish();
                        fields.Clear();
                        invalid = false;
                        name = text[1..^1].Trim();
                        section = i + 1;
                    }
                    continue;
                }
                int split = text.IndexOf('=');
                if (split <= 0) continue;
                string key = text[..split].Trim().Replace("_", "").ToUpperInvariant();
                string value = text[(split + 1)..].Trim();
                string field = key switch
                {
                    "FIXED" or "FIXPOSITION" or "FIXEDPOSITION" or "NOMOVE" or "NOWALK" or "固定位置" or "禁止移动" or "不移动" => "固定",
                    "CANMOVE" or "CANWALK" or "允许移动" or "可以移动" => "移动",
                    "CANATTACK" or "ENABLEATTACK" or "ATTACKENABLE" or "允许攻击" or "开启攻击" or "可以攻击" => "攻击",
                    "ATTACKRANGE" or "ATTACKDISTANCE" or "ATTACKDIST" or "攻击范围" or "攻击距离" => "范围",
                    _ => ""
                };
                if (field == "") continue;
                if (field == "移动")
                {
                    field = "固定";
                    value = Flag(value) switch { true => "0", false => "1", null => value };
                }
                if (!fields.TryAdd(field, (value, i + 1)))
                    Reject(i + 1, $"“{key}”与第 {fields[field].Line} 行重复");
            }
            Finish();
        }
        return rules;
    }
}
