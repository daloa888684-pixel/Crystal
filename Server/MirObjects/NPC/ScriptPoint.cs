namespace Server.MirObjects;

/// <summary>位置在读取文件时取得。不能从展开后的脚本行号倒推。</summary>
internal readonly record struct ScriptPoint(string File, int Number, string Command = "", ScriptParent Parent = null)
{
    internal string Role { get; init; }
    internal string Page { get; init; }
    [ThreadStatic] private static ScriptPoint _current;
    [ThreadStatic] private static bool _rejected;
    [ThreadStatic] private static bool _costFailed;
    public static bool CostFailed => _costFailed;
    [ThreadStatic] private static bool _numberFailed;
    public static string StopTip => _numberFailed ? "这个数目算不出来，请换一个再试。本段操作已停止。" : "收取失败，请核对可用物品和余额。本段操作已停止。";
    public static ScriptPoint Current => _current;
    public static bool Rejected => _rejected;

    public Scope Enter(string text = null) => new(text == null ? this :
        this with { Command = text.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "" });

    // 脚本按调用栈同步执行。子页返回、提前中断或异常时都恢复外层位置。
    public readonly struct Scope : IDisposable
    {
        private readonly ScriptPoint _previous;
        private readonly bool _previousRejected, _previousCostFailed;
        internal Scope(ScriptPoint point)
        {
            _previous = _current;
            _previousRejected = _rejected;
            _previousCostFailed = _costFailed;
            _costFailed = false;
            _current = point;
            _rejected = false;
        }

        public void Dispose()
        {
            _current = _previous;
            _rejected = _previousRejected;
            _costFailed = _previousCostFailed;
        }
    }

    public static bool Reject(string reason)
    {
        if (!_rejected || _current.Number <= 0)
        {
            if (ScriptRun.InMonsterPage) ScriptRun.Write(_current, reason); //怪物页跑得勤，同一处同一种错一分钟记一次
            else _current.Report(reason);
        }
        _rejected = true;
        return false;
    }

    public static void TellMoveWall(MirEnvir.Map map, int x, int y) =>
        TellWall(map, x, y, "没有传过去", "传送坐标站不了人");

    /// <summary>坐标是墙时写一行日志，后面的动作照旧往下走。</summary>
    public static void TellWall(MirEnvir.Map map, int x, int y, string result, string category = null)
    {
        if (map.ValidPoint(new System.Drawing.Point(x, y))) return;
        string reason = $"{map.Info.FileName} 的 {x},{y} 站不了人，{result}";
        if (category != null || ScriptRun.InMonsterPage) ScriptRun.Write(_current, reason, category);
        else _current.Report(reason);
    }

    public static void RejectCost(string reason)
    {
        _costFailed = true;
        _numberFailed = false;
        Reject(reason);
    }

    /// <summary>算不出结果时和收取失败一样停下本段，免得后面拿旧数去收钱。</summary>
    public static void RejectNumber(string reason)
    {
        RejectCost(reason);
        _numberFailed = true;
    }

    /// <summary>按规矩没有执行，不算脚本写错。</summary>
    public void Skip(string reason) => MessageQueue.Instance.Enqueue($"脚本跳过｜{File}｜{Command}｜{reason}");

    public void Report(string reason)
    {
        string message = $"脚本报错｜{File}｜第 {Number} 行｜{Command}｜{reason}";
        if (Role != null) message += $"（角色 {Role}，页面 {Page}）";
        MessageQueue.Instance.Enqueue(message.ReplaceLineEndings(" "));
    }
}

internal sealed record ScriptParent(string File, ScriptParent Parent);

internal sealed class ScriptLines : List<string>
{
    private readonly List<ScriptPoint> _origins = new();
    public ScriptPoint Origin(int index) => _origins[index];

    public ScriptLines() { }

    public ScriptLines(string path, IEnumerable<string> lines, ScriptParent parent = null)
    {
        string file = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(path));
        foreach (string text in lines) Append(ScriptLayout.Head(text), new ScriptPoint(file, Count + 1, Parent: parent));
    }

    public ScriptLines Reference(int index, string path, bool strict)
    {
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, Path.GetFullPath(path));
        var parent = new ScriptParent(Origin(index).File, Origin(index).Parent);
        for (var item = parent; item != null; item = item.Parent)
        {
            if (!string.Equals(item.File, relative, StringComparison.OrdinalIgnoreCase)) continue;
            ScriptPoint.Reject($"检测到循环引用「{relative}」");
            if (strict) throw new InvalidDataException($"循环引用：{relative}");
            return null;
        }
        return new ScriptLines(path, File.ReadLines(path), parent);
    }

    public void Append(string line, ScriptPoint source)
    {
        Add(line);
        _origins.Add(source);
    }

    public void InsertRows(int index, ScriptLines other)
    {
        InsertRange(index, other);
        _origins.InsertRange(index, other._origins);
    }

    public void Exclude(Predicate<string> remove)
    {
        int keep = 0;
        for (int i = 0; i < Count; i++)
        {
            if (remove(this[i])) continue;
            this[keep] = this[i];
            _origins[keep++] = _origins[i];
        }
        _origins.RemoveRange(keep, Count - keep);
        RemoveRange(keep, Count - keep);
    }

    public void ClearRows()
    {
        Clear();
        _origins.Clear();
    }

    public static ScriptLines PageLines(IList<string> source, string path)
    {
        var located = source as ScriptLines ?? new ScriptLines(path, source);
        var result = new ScriptLines();
        for (int i = 0; i < located.Count; i++)
            if (!string.IsNullOrEmpty(located[i])) result.Append(located[i], located.Origin(i));
        return result;
    }
}