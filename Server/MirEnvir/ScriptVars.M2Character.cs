using System.Globalization;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptVars
{
    public readonly record struct M2CharacterVariable(PlayerObject Session, int CharacterId, string Key, string Value);
    public readonly record struct M2CharacterEdit(M2CharacterVariable Before, string Value);

    public static bool M2PlayerIntEditing { get; private set; }
    public static int M2LastCharacterVariable => Math.Min(MaxIndex, 999999);

    public static void SaveM2PlayerIntEditing(bool enabled)
    {
        lock (Lock)
        {
            var ini = new InIReader(ConfigFile);
            ini.WriteBatch(() => ini.Write("Vars", "M2PlayerIntEditing", enabled));
            M2PlayerIntEditing = enabled;
        }
    }

    private static void RequireOnlineCharacter(CharacterInfo character)
    {
        if (character == null || character.Player == null || character.Player.Info != character || character.Deleted)
            throw new InvalidOperationException("该角色不在线，请重新打开在线角色详情。");
        if (!Enabled || !TryParseVar($"{PlayerIntLetter}0", out var parsed) ||
            parsed.Scope != VarScope.Player || parsed.IsString)
            throw new InvalidOperationException("角色持久数字变量未启用，请核对 ScriptVars.ini。");
    }

    private static string NumberValue(VarBag bag, string key) =>
        bag != null && bag.Int.TryGetValue(key, out long value) ? value.ToString(CultureInfo.InvariantCulture) : "0";

    public static M2CharacterVariable[] ReadM2PlayerNumbers(CharacterInfo character, int first, int count)
    {
        lock (Lock)
        {
            RequireOnlineCharacter(character);
            if (first < 0 || first > M2LastCharacterVariable || count is < 1 or > 100)
                throw new InvalidOperationException("起始编号越界或读取行数不在 1 到 100 之间。");
            _data.Players.TryGetValue(character.Index, out VarBag current);
            var rows = new M2CharacterVariable[Math.Min(count, M2LastCharacterVariable - first + 1)];
            for (int i = 0; i < rows.Length; i++)
            {
                string key = PlayerIntLetter + (first + i).ToString(CultureInfo.InvariantCulture);
                rows[i] = new(character.Player, character.Index, key, NumberValue(current, key));
            }
            return rows;
        }
    }

    public static void SaveM2PlayerNumbers(CharacterInfo character, IReadOnlyList<M2CharacterEdit> changes)
    {
        lock (Lock)
        {
            RequireOnlineCharacter(character);
            if (!M2PlayerIntEditing) throw new InvalidOperationException("后台编辑默认关闭，请先保存编辑权限。");
            if (changes.Count == 0) return;
            _data.Players.TryGetValue(character.Index, out VarBag current);
            current ??= new VarBag();
            var updated = new VarBag
            {
                Int = new(current.Int, StringComparer.OrdinalIgnoreCase),
                Str = new(current.Str, StringComparer.OrdinalIgnoreCase)
            };
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var edit in changes)
            {
                var before = edit.Before;
                if (before.Session != character.Player || before.CharacterId != character.Index ||
                    !TryParseVar(before.Key, out var parsed) || parsed.Scope != VarScope.Player ||
                    parsed.IsString || parsed.Key != before.Key || !before.Key.StartsWith(PlayerIntLetter) ||
                    !visited.Add(before.Key))
                    throw new InvalidOperationException("角色会话、变量编号已变化或存在重复行，请重新读取。");
                if (NumberValue(current, before.Key) != before.Value)
                    throw new InvalidOperationException($"{before.Key} 已变化，本批未写入，请重新读取。");
                if (!long.TryParse(edit.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
                    throw new InvalidOperationException($"{before.Key} 需要有效的 64 位有符号整数。");
                if (number == 0) updated.Int.Remove(before.Key);
                else updated.Int[before.Key] = number;
            }
            // Never expose partially applied edits to the live scripts, even if disk I/O fails.
            var all = new Dictionary<int, VarBag>(_data.Players);
            if (updated.IsEmpty) all.Remove(character.Index);
            else all[character.Index] = updated;
            RequireOnlineCharacter(character);
            if (character.Player != changes[0].Before.Session)
                throw new InvalidOperationException("在线角色已经重新登录，请重新读取。");
            SaveSnapshot(_data.Global, all);
            _data.Players = all;
        }
    }
}
