// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using Server.MirDatabase;

namespace DropTool;

public enum GroupMode { All, Random, First }

/// <summary>爆率里的一条：一件物品、一笔金币，或者一个组。File 和 Line 是它真正写在哪里（引用的文件也算）。</summary>
public sealed class DropNode
{
    public required string File { get; init; }
    /// <summary>从 0 数。</summary>
    public required int Line { get; init; }
    public required string Text { get; init; }
    public required int Chance { get; init; }
    public ItemInfo? Item { get; init; }
    public uint Gold { get; init; }
    public bool Quest { get; init; }
    /// <summary>火龙专用：第几级掉。</summary>
    public int Level { get; init; }
    public DropNode? Parent { get; init; }
    public GroupMode? Group { get; init; }
    public List<DropNode> Children { get; } = [];
    /// <summary>组写完整了没有。没写完整的组，引擎当成空的。</summary>
    public bool Closed { get; set; }
    /// <summary>组的最后一行（右花括号）。</summary>
    public int EndLine { get; set; }

    public string Kind => Item != null ? Names.Item(Item) : Gold > 0 ? $"金币 {Gold:N0}" : "组";

    /// <summary>几率的写法，组里的把外面几层也写出来。</summary>
    public string Odds
    {
        get
        {
            string own = $"1/{Chance}";
            for (var up = Parent; up != null; up = up.Parent)
                own = $"{(up.Group == GroupMode.Random ? "随机组" : up.Group == GroupMode.First ? "先到组" : "组")} 1/{up.Chance} → {own}";
            return own;
        }
    }

    public IEnumerable<DropNode> Leaves => Group == null ? [this] : Children.SelectMany(c => c.Leaves);
    public DropNode Top => Parent?.Top ?? this;
}

/// <summary>一行有问题的爆率。</summary>
public sealed record BadLine(string File, int Line, string Text, string Reason, bool Serious);

public enum TableKind { Monster, Special, Dragon, Script }

/// <summary>一个爆率文件连同它引用的文件，照引擎的规矩读出来。几只怪共用一个文件时只有一份。</summary>
public sealed class DropTable
{
    public required string File { get; init; }
    public required TableKind Kind { get; init; }
    /// <summary>不是怪物的表叫什么，比如“宝箱”。</summary>
    public string Label { get; init; } = "";
    public List<MonsterInfo> Monsters { get; } = [];
    public List<DropNode> Nodes { get; } = [];
    public List<BadLine> Bad { get; } = [];
    /// <summary>用到的全部文件，头一个是自己。</summary>
    public List<string> Files { get; } = [];
    /// <summary>文件末尾不能直接加行（有没写完的组）。</summary>
    public bool OpenGroup { get; private set; }

    public string Title => Kind == TableKind.Monster ? string.Join("、", Monsters.Take(3).Select(Names.Monster)) + (Monsters.Count > 3 ? $" 等 {Monsters.Count} 只" : "") : Label;
    public IEnumerable<DropNode> Leaves => Nodes.SelectMany(n => n.Leaves);
    public IEnumerable<DropNode> All => Nodes.SelectMany(Walk);
    private static IEnumerable<DropNode> Walk(DropNode node) => node.Children.SelectMany(Walk).Prepend(node);

    private readonly record struct Source(string File, int Line, string Text);
    private static readonly Regex Insert = new(@"#INSERT \[(.*?)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private const int MostLines = 200_000;

    /// <summary>和引擎的 DropInfo.Load 走同样的步骤，多记一个“这一条写在哪个文件哪一行”。</summary>
    public void Read(Func<string, TextFile?> open, LineReader reader)
    {
        var lines = new List<Source>();
        if (!Append(File)) return;
        for (int i = 0; i < lines.Count; i++)
        {
            var match = Insert.Match(lines[i].Text);
            if (!match.Success) continue;
            string? target = World.Normal(match.Groups[1].Value);
            if (target == null || !Append(target))
                Bad.Add(new(lines[i].File, lines[i].Line, lines[i].Text, "引用的文件不存在", true));
            else if (lines.Count > MostLines)
            {
                Bad.Add(new(lines[i].File, lines[i].Line, lines[i].Text, "引用绕成了圈，自己引用了自己", true));
                break;
            }
        }
        lines.RemoveAll(l => l.Text.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase));

        if (Kind == TableKind.Dragon) { ReadDragon(lines, reader); return; }
        for (int i = 0; i < lines.Count; i++)
        {
            if (Skip(lines[i].Text)) continue;
            if (ReadOne(lines, ref i, null, reader, lines[i].Text) is { } node) Nodes.Add(node);
        }

        bool Append(string name)
        {
            if (open(name) is not { } file) return false;
            if (!Files.Contains(name)) Files.Add(name);
            for (int i = 0; i < file.Lines.Length; i++) lines.Add(new(name, i, file.Lines[i]));
            return true;
        }
    }

    private static bool Skip(string text) => text.StartsWith(';') || string.IsNullOrWhiteSpace(text);

    private DropNode? ReadOne(List<Source> lines, ref int at, DropNode? parent, LineReader reader, string text)
    {
        var source = lines[at];
        var info = reader.Read(text);
        if (info == null)
        {
            var (reason, serious) = reader.Why(text);
            Bad.Add(new(source.File, source.Line, source.Text, reason, serious));
            return null;
        }
        var node = new DropNode
        {
            File = source.File, Line = source.Line, Text = source.Text, Chance = info.Chance, Item = info.Item, Gold = info.Gold,
            Quest = info.QuestRequired, Parent = parent, EndLine = source.Line,
            Group = info.GroupedDrop == null ? null : info.GroupedDrop.Random ? GroupMode.Random : info.GroupedDrop.First ? GroupMode.First : GroupMode.All,
        };
        if (node.Group == null) return node;

        // 引擎从下一行起找花括号，找不到就一直吃到文件末尾
        bool start = false, finish = false;
        for (at++; at < lines.Count; at++)
        {
            string line = lines[at].Text.Trim();
            if (line == "{") { start = true; continue; }
            if (line == "}") { finish = true; if (lines[at].File == node.File) node.EndLine = lines[at].Line; break; }
            if (Skip(line)) continue;
            if (ReadOne(lines, ref at, node, reader, line) is { } child) node.Children.Add(child);
        }
        node.Closed = start && finish;
        if (!finish) OpenGroup = true;
        if (node.Closed) return node;
        string item = reader.GroupLookalike(text);
        Bad.Add(new(node.File, node.Line, node.Text, item.Length > 0
            ? $"物品名「{item}」以 GROUP 开头，引擎当成了一个组，这一行和后面的都不会掉。要给物品改名"
            : finish ? "组少了左花括号。左花括号要单独占一行，这个组现在不掉东西" : "组没有写完，少了花括号，从这里往后的都不会掉", true));
        node.Children.Clear();
        return node;
    }

    private void ReadDragon(List<Source> lines, LineReader reader)
    {
        foreach (var source in lines)
        {
            if (Skip(source.Text)) continue;
            DragonInfo.DropInfo? info;
            try { info = DragonInfo.DropInfo.FromLine(source.Text); }
            catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException) { info = null; }
            if (info == null || info.level is 0 || info.level > Globals.MaxDragonLevel)
            {
                Bad.Add(new(source.File, source.Line, source.Text, info == null ? "火龙的写法是「1/几 物品 级数」，这一行引擎读不了" : $"级数要在 1 到 {Globals.MaxDragonLevel} 之间，这一行后面的引擎都不读了", true));
                if (info != null) return;
                continue;
            }
            Nodes.Add(new DropNode { File = source.File, Line = source.Line, Text = source.Text, Chance = info.Chance, Item = info.Item, Gold = info.Gold, Level = info.level, EndLine = source.Line });
        }
    }
}

/// <summary>让引擎读一行，读过的记住（同样的行在几百个文件里反复出现）。引擎不收时说出原因。</summary>
public sealed class LineReader(World world)
{
    private readonly Dictionary<string, DropInfo?> _read = [];

    public DropInfo? Read(string text)
    {
        if (_read.TryGetValue(text, out var info)) return info;
        return _read[text] = EngineHost.ReadLine(text);
    }

    private static string[] Parts(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public string GroupLookalike(string text) =>
        Parts(text) is [_, var name, ..] && !name.Equals("GROUP", StringComparison.OrdinalIgnoreCase) && !name.Equals("GROUP*", StringComparison.OrdinalIgnoreCase)
        && !name.Equals("GROUP^", StringComparison.OrdinalIgnoreCase) && world.HasItem(name) ? name : "";

    public (string Reason, bool Serious) Why(string text)
    {
        var parts = Parts(text);
        string first = parts.Length > 0 ? parts[0] : "";
        if (first.StartsWith("#CHILD", StringComparison.OrdinalIgnoreCase)) return ("这是 GOM 的组，引擎的写法是「1/几 GROUP」加花括号", true);
        if (first is "(" or ")" or "{" or "}") return ("多出来的括号。组要写成「1/几 GROUP」，下一行单独写花括号", true);
        if (parts.Length < 2) return (text.Contains('\t') ? "中间是 Tab，引擎只认空格" : "少了东西，写法是「1/几 物品名」。标题和说明前面要加英文分号", true);
        if (first.Length < 3 || !int.TryParse(first[2..], out _)) return ("几率写错了，要写成「1/几」，斜杠后面是整数。标题和说明前面要加英文分号", true);
        if (parts[1].Equals("Gold", StringComparison.OrdinalIgnoreCase)) return ("金币的写法是「1/几 Gold 数量」，数量要大于 0", true);
        return ($"物品库里没有「{parts[1]}」" + world.Suggest(parts[1]), true);
    }

    /// <summary>
    /// 意思很清楚的几种写错，给出改好的样子：Tab 换成空格、显示名换成内部名、注释前面补空格、标题前面补分号。
    /// 改完要引擎读得了才算；拿不准的返回 null，留给人看。
    /// </summary>
    public string? Fix(string text)
    {
        string tidy = text.Replace('\t', ' ').Replace('；', ';').TrimStart();
        var parts = Parts(tidy);
        if (parts.Length == 0) return null;
        if (parts.Length == 1 && !parts[0].Contains('/') && parts[0][0] is not ('#' or '(' or ')' or '{' or '}')) return ";" + text;
        if (Good(tidy)) return tidy;
        if (parts.Length < 2) return null;
        string name = parts[1], fixedName = name;
        int comment = name.IndexOf(';');
        if (comment > 0) fixedName = name[..comment];
        if (world.InnerName(fixedName) is { } inner) fixedName = inner;
        int at = tidy.IndexOf(name, tidy.IndexOf(parts[0], StringComparison.Ordinal) + parts[0].Length, StringComparison.Ordinal);
        string result = tidy[..at] + fixedName + (comment > 0 ? " " + name[comment..] : "") + tidy[(at + name.Length)..];
        return Good(result) ? result : null;

        bool Good(string line) => Read(line) is { GroupedDrop: null };
    }
}
