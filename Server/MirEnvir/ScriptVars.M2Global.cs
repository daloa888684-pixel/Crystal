using System.Globalization;

namespace Server.MirEnvir;

public static partial class ScriptVars
{
    public readonly record struct M2GlobalVariable(string Key, bool IsString, string Value);
    public readonly record struct M2GlobalEdit(M2GlobalVariable Before, string Value);

    public static bool M2GlobalEditing { get; private set; }

    public static void SaveM2GlobalEditing(bool enabled)
    {
        lock (Lock)
        {
            var ini = new InIReader(ConfigFile);
            ini.WriteBatch(() => ini.Write("Vars", "M2GlobalEditing", enabled));
            M2GlobalEditing = enabled;
        }
    }

    public static M2GlobalVariable[] ReadM2GlobalVariables()
    {
        lock (Lock)
        {
            return _data.Global.Int.Select(pair => new M2GlobalVariable(pair.Key, false, pair.Value.ToString(CultureInfo.InvariantCulture)))
                .Concat(_data.Global.Str.Select(pair => new M2GlobalVariable(pair.Key, true, pair.Value ?? string.Empty)))
                .OrderBy(row => row.Key, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.IsString).ToArray();
        }
    }

    public static void SaveM2GlobalVariables(IReadOnlyList<M2GlobalEdit> edits) => Envir.EditSidecar(() =>
    {
        lock (Lock)
        {
            if (!Enabled || !M2GlobalEditing)
                throw new InvalidOperationException("全局变量当前为只读，请启用编辑后再保存。");

            var updated = new VarBag
            {
                Int = new Dictionary<string, long>(_data.Global.Int, StringComparer.OrdinalIgnoreCase),
                Str = new Dictionary<string, string>(_data.Global.Str, StringComparer.OrdinalIgnoreCase)
            };
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var edit in edits)
            {
                var row = edit.Before;
                string value = edit.Value ?? string.Empty;
                if (string.IsNullOrEmpty(row.Key))
                    throw new InvalidOperationException("变量名为空。");
                if (!visited.Add((row.IsString ? "T:" : "I:") + row.Key))
                    throw new InvalidOperationException($"变量 {row.Key} 重复提交。");

                if (row.IsString)
                {
                    if (!updated.Str.TryGetValue(row.Key, out string current) || (current ?? string.Empty) != row.Value)
                        throw new InvalidOperationException($"变量 {row.Key} 已变化，请重新读取后编辑。");
                    if (value.Length == 0 && !row.Key.StartsWith('@')) updated.Str.Remove(row.Key);
                    else updated.Str[row.Key] = value;
                    continue;
                }

                if (!updated.Int.TryGetValue(row.Key, out long currentNumber) ||
                    currentNumber.ToString(CultureInfo.InvariantCulture) != row.Value)
                    throw new InvalidOperationException($"变量 {row.Key} 已变化，请重新读取后编辑。");
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
                    throw new InvalidOperationException($"变量 {row.Key} 需要有效的 64 位有符号整数。");
                if (number == 0) updated.Int.Remove(row.Key);
                else updated.Int[row.Key] = number;
            }

            if (edits.Count == 0) return;
            SaveSnapshot(updated);
            _data.Global = updated;
        }
    });
}
