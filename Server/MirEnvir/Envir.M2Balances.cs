using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public sealed record M2BalanceRow(PlayerObject Session, int Role, int Slot, string Title, long Amount, long Limit);
public sealed record M2BalanceEdit(M2BalanceRow Before, long Amount);

/// <summary>资料页打开时框里的字。没改过的框不提交，改过的框先和现在的值比对。</summary>
public sealed record M2BasicText(string Name, string Level, string Pk, string Gold, string Credit)
{
    public static M2BasicText Read(CharacterInfo info) => new(info.Name, info.Level.ToString(), info.PKPoints.ToString(),
        info.AccountInfo.Gold.ToString("N0"), info.AccountInfo.Credit.ToString("N0"));
}

/// <summary>资料页全部输入校验通过后再一次写入，避免某个数字不合法时其他资料已被改写。</summary>
public static class M2BasicProfile
{
    public static void Apply(CharacterInfo info, M2BasicText before, M2BasicText after)
    {
        if (info?.AccountInfo == null || info.Deleted)
            throw new InvalidOperationException("角色或账号已失效。");
        var now = M2BasicText.Read(info);
        string Pick(string title, string old, string edited, string current)
        {
            if (edited == old) return current;
            return current == old ? edited : throw new InvalidOperationException($"{title}已经从 {old} 变成 {current}，请重新打开再改。");
        }
        Apply(info, Pick("角色名", before.Name, after.Name, now.Name), Pick("等级", before.Level, after.Level, now.Level),
            Pick("PK 点数", before.Pk, after.Pk, now.Pk), Pick("金币", before.Gold, after.Gold, now.Gold),
            Pick("元宝", before.Credit, after.Credit, now.Credit));
    }

    public static void Apply(CharacterInfo info, string name, string levelText, string pkText, string goldText, string creditText)
    {
        if (info?.AccountInfo == null || info.Deleted)
            throw new InvalidOperationException("角色或账号已失效。");
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("请填写角色名。");
        int max = Math.Min(ushort.MaxValue, Settings.ExperienceList.Count);
        if (!ushort.TryParse(levelText, out ushort level) || level == 0 || level > max && level != info.Level)
            throw new InvalidOperationException($"请填写本服升级表范围内的等级（1 至 {max}）。");
        if (!int.TryParse(pkText, out int pk))
            throw new InvalidOperationException("PK 点数请填写 32 位整数。");
        if (!Amount(goldText, out uint gold) || !Amount(creditText, out uint credit))
            throw new InvalidOperationException("金币和元宝请填写 0 到 4294967295 之间的整数。");
        info.Name = name;
        info.Level = level;
        info.PKPoints = pk;
        info.AccountInfo.Gold = gold;
        info.AccountInfo.Credit = credit;
    }

    private static bool Amount(string text, out uint amount)
    {
        text = text?.Trim() ?? "";
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        if (uint.TryParse(text, System.Globalization.NumberStyles.None, culture, out amount)) return true;
        return uint.TryParse(text, System.Globalization.NumberStyles.AllowThousands, culture, out amount) &&
               text == amount.ToString("N0", culture);
    }
}

public static class M2BalanceSettings
{
    private static readonly object Gate = new();
    private static readonly string[] Keys = ["Reputation", "Points", "Tokens", "Diamonds", "Honour"];
    private static readonly bool[] Allowed = new bool[CurrencySystem.Count];
    private static string FileName => Path.Combine(Settings.ConfigPath, "CharacterPanel.ini");

    public static bool[] Read()
    {
        lock (Gate) return Allowed.ToArray();
    }

    internal static void Load()
    {
        lock (Gate)
        {
            Array.Clear(Allowed);
            if (!File.Exists(FileName)) return;
            var ini = new InIReader(FileName);
            for (int i = 0; i < Keys.Length; i++)
                Allowed[i] = ini.ReadBoolean("BalanceEditing", Keys[i], false, false);
        }
    }

    public static void Save(bool[] permissions, bool[] previous)
    {
        lock (Gate)
        {
            if (permissions.Length != Keys.Length || !Allowed.SequenceEqual(previous))
                throw new InvalidOperationException("权限已经变化，请重读后再改。");
            var ini = new InIReader(FileName);
            ini.WriteBatch(() =>
            {
                ini.Write("BalanceEditing", "Tuning", "默认值待调");
                for (int i = 0; i < Keys.Length; i++)
                    ini.Write("BalanceEditing", Keys[i], permissions[i]);
            });
            permissions.CopyTo(Allowed, 0);
        }
    }

    internal static M2BalanceRow[] Apply(CharacterInfo info, M2BalanceEdit[] edits)
    {
        PlayerObject player = info?.Player;
        if (player?.Connection?.Connected != true || player.Info != info || info.Deleted || player.Node == null ||
            CrossSiege.IsCenter || !CrossSiege.OriginCanPlay(info))
            throw new InvalidOperationException("只允许在原区读取或操作当前在线的人物。");

        lock (Gate)
        {
            var rules = CurrencySystem.Rules;
            HashSet<int> seen = [];
            foreach (var edit in edits)
            {
                var before = edit.Before;
                if (before.Session != player || before.Role != info.Index || before.Slot is < 0 or >= CurrencySystem.Count ||
                    !seen.Add(before.Slot))
                    throw new InvalidOperationException("人物已重登、选择了其他人物或重复修改同一项。");
                if (!Allowed[before.Slot])
                    throw new InvalidOperationException("未开启该项后台编辑权限。");
                var rule = rules[before.Slot];
                if (CurrencySystem.Balance(player, before.Slot) != before.Amount || before.Title != rule.Name || before.Limit != rule.Maximum)
                    throw new InvalidOperationException("余额或规则已经变化，请重读核实。");
                if (edit.Amount < 0 || edit.Amount > rule.Maximum)
                    throw new InvalidOperationException($"{rule.Name} 允许的数值是 0 至 {rule.Maximum}。");
            }
            if (edits.Length != 0)
            {
                long[] changes = new long[CurrencySystem.Count];
                foreach (var edit in edits)
                    changes[edit.Before.Slot] = checked(edit.Amount - edit.Before.Amount);
                CurrencySystem.CommitBalanceDeltas(player, changes);
            }
            foreach (var edit in edits)
            {
                var before = edit.Before;
                MessageQueue.Instance.Enqueue($"M2 在线角色详情 · 人物 {info.Index} {before.Title} {before.Amount} → {edit.Amount}");
            }
            return rules.Select((rule, i) => new M2BalanceRow(player, info.Index, i, rule.Name,
                CurrencySystem.Balance(player, i), rule.Maximum)).ToArray();
        }
    }
}

public partial class Envir
{
    private sealed record PendingBalances(CharacterInfo Role, M2BalanceEdit[] Changes, TaskCompletionSource<M2BalanceRow[]> Result);
    private readonly System.Collections.Concurrent.ConcurrentQueue<PendingBalances> pendingBalances = new();

    public Task<M2BalanceRow[]> RequestM2Balances(CharacterInfo role, params M2BalanceEdit[] changes)
    {
        var result = new TaskCompletionSource<M2BalanceRow[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (pendingBalances)
        {
            if (!NetworkListening) throw new InvalidOperationException("请先启动服务端。");
            if (pendingBalances.Count >= 32) throw new InvalidOperationException("请求繁忙，请稍后再试。");
            pendingBalances.Enqueue(new(role, changes.ToArray(), result));
        }
        return result.Task;
    }

    private void ProcessM2Balances()
    {
        if (!pendingBalances.TryDequeue(out var request)) return;
        try { request.Result.SetResult(M2BalanceSettings.Apply(request.Role, request.Changes)); }
        catch (Exception error) { request.Result.SetException(error); }
    }

    private void CancelM2Balances()
    {
        lock (pendingBalances)
        {
            while (pendingBalances.TryDequeue(out var request))
                request.Result.SetException(new InvalidOperationException("服务端已停止。"));
        }
    }
}
