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
    /// <summary>写成「物品|@页面」的：中了几率以后，由脚本的这一页说掉不掉。</summary>
    public PageRule? Page { get; init; }
    public DropNode? Parent { get; init; }
    public GroupMode? Group { get; init; }
    public List<DropNode> Children { get; } = [];
    /// <summary>组写完整了没有。没写完整的组，引擎当成空的。</summary>
    public bool Closed { get; set; }
    /// <summary>组的最后一行（右花括号）。</summary>
    public int EndLine { get; set; }

    public string Kind => Item != null ? Names.Item(Item) + (Page != null ? "|" + Page.Page : "") : Gold > 0 ? $"金币 {Gold:N0}" : "组";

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

    /// <summary>说人话：实际多少只出一件，限量的、要问脚本的一起说。</summary>
    public string Say(double perKill) => DropTool.Odds.Plain(perKill) + (perKill > 0 ? Page?.Words : "");

    /// <summary>外面几层组的几率乘上自己的，“几分之一”的几。随机组还要再挑一件，所以实际只会更难，不会更容易。</summary>
    public double Overall => Math.Max(1, Chance) * (Parent?.Overall ?? 1);

    public IEnumerable<DropNode> Leaves => Group == null ? [this] : Children.SelectMany(c => c.Leaves);
    public DropNode Top => Parent?.Top ?? this;
}

/// <summary>一行有问题的爆率。</summary>
public sealed record BadLine(string File, int Line, string Text, string Reason, bool Serious)
{
    /// <summary>引擎读到这一行会出错停下，不光是这一行不掉。</summary>
    public bool Fatal { get; init; }
}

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
    /// <summary>宝箱、黑铁盒、觉醒：引擎不问脚本，带页面的行直接不用。</summary>
    public bool NoPages { get; init; }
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
        // 开服时要读的表，读的时候出错服就开不起来；脚本用的表要跑到那一句才读
        string stop = Kind switch { TableKind.Script => "脚本跑到用它的那一句会出错", TableKind.Dragon => "开着火龙的话，有这一行服开不起来", _ => "有这一行服开不起来" };
        const string Twice = "这个文件引用了两次，里面的东西会掉两份";
        HashSet<string> asked = new(StringComparer.OrdinalIgnoreCase) { File }, twice = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            void Say(string reason, bool fatal = false) => Bad.Add(new(line.File, line.Line, line.Text, reason, true) { Fatal = fatal });
            string text = line.Text;
            bool starts = text.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase);
            // 火龙的文件引擎不认引用
            var match = Kind == TableKind.Dragon ? System.Text.RegularExpressions.Match.Empty : Insert.Match(text);
            if (!match.Success)
            {
                if (starts) Say(Kind == TableKind.Dragon ? "火龙的文件里不能用引用" : "引用写错了，引擎整行不理。要写成「#INSERT [文件名.txt]」，中间空一格，方括号不能少");
                continue;
            }
            if (!starts) Say(text.TrimStart().StartsWith(';') ? "引用前面加分号不起作用，引擎照样把那个文件接进来。不想要就把这一行删掉" : "引用要单独占一行，从行首写起");
            if (Insert.Matches(text).Count > 1) Say("一行只能引用一个文件，后面的引擎不看");
            string? target = World.Normal(match.Groups[1].Value);
            if (target == null) Say("引用指到 Drops 文件夹外面去了，工具看不到那里");
            else if (!Append(target)) Say($"引用的文件不存在，{stop}", true);
            else if (lines.Count > MostLines) { Bad.RemoveAll(b => b.Reason == Twice); Say($"引用绕成了圈，自己引用了自己，{stop}", true); break; }
            else if (!asked.Add(target) && twice.Add(target)) Say(Twice);
        }
        lines.RemoveAll(l => l.Text.StartsWith("#INSERT", StringComparison.OrdinalIgnoreCase));

        if (Kind == TableKind.Dragon) { ReadDragon(lines, stop); return; }
        for (int i = 0; i < lines.Count; i++)
        {
            if (Skip(lines[i].Text)) continue;
            if (ReadOne(lines, ref i, null, reader, lines[i].Text, stop) is { } node) Nodes.Add(node);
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

    private DropNode? ReadOne(List<Source> lines, ref int at, DropNode? parent, LineReader reader, string text, string stop)
    {
        var source = lines[at];
        var info = reader.Read(text);
        if (info == null)
        {
            if (Insert.IsMatch(source.Text)) return null; // 上面说过了
            bool fatal = Breaks(text);
            Bad.Add(new(source.File, source.Line, source.Text, fatal ? $"开头要写「1/几」，{stop}。标题和说明前面要加英文分号" : reader.Why(text), true) { Fatal = fatal });
            return null;
        }
        if (info.Page != null && NoPages)
        {
            Bad.Add(new(source.File, source.Line, source.Text, $"{Label}的爆率不能带页面，引擎不用这一行。不要限量就把「|{info.Page}」去掉，要限量就换到怪物身上爆", true));
            return null;
        }
        var node = new DropNode
        {
            Page = info.Page == null ? null : reader.PageRule(info.Page),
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
            if (ReadOne(lines, ref at, node, reader, line, stop) is { } child) node.Children.Add(child);
        }
        node.Closed = start && finish;
        if (!finish) OpenGroup = true;
        if (node.Closed)
        {
            if (LineReader.GroupTrouble(text) is { Length: > 0 } wrong) Bad.Add(new(node.File, node.Line, node.Text, wrong, true));
            return node;
        }
        string item = reader.GroupLookalike(text);
        Bad.Add(new(node.File, node.Line, node.Text, item.Length > 0
            ? $"物品名「{item}」以 GROUP 开头，引擎当成了一个组，这一行和后面的都不会掉。要给物品改名"
            : finish ? "组少了左花括号。左花括号要单独占一行，这个组现在不掉东西" : "组没有写完，少了花括号，从这里往后的都不会掉", true));
        node.Children.Clear();
        return node;
    }

    /// <summary>引擎取第三个字往后的当几率，头一段不到两个字就会出错。</summary>
    private static bool Breaks(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [{ Length: < 2 }, _, ..];

    private void ReadDragon(List<Source> lines, string stop)
    {
        foreach (var source in lines)
        {
            if (Skip(source.Text)) continue;
            DragonInfo.DropInfo? info;
            try { info = DragonInfo.DropInfo.FromLine(source.Text); }
            catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
            {
                Bad.Add(new(source.File, source.Line, source.Text, $"火龙的写法是「1/几 物品 级数」，{stop}", true) { Fatal = true });
                continue;
            }
            if (info == null || info.level is 0 || info.level > Globals.MaxDragonLevel)
            {
                Bad.Add(new(source.File, source.Line, source.Text, info == null ? (source.Text.Contains("|@") ? "火龙的爆率不能带页面，这一行引擎读不了" : "火龙的写法是「1/几 物品 级数」，这一行引擎读不了") : $"级数要在 1 到 {Globals.MaxDragonLevel} 之间，这一行后面的引擎都不读了", true));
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

    public PageRule PageRule(string page) => world.Pages.Rule(page);

    /// <summary>「物品|@页面」拆成两半，后一半带着竖线。没有页面的后一半是空的。</summary>
    public static (string Name, string Page) SplitPage(string word) => word.IndexOf("|@", StringComparison.Ordinal) is > 0 and var at ? (word[..at], word[at..]) : (word, "");

    private static string[] Parts(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public string GroupLookalike(string text) =>
        Parts(text) is [_, var name, ..] && !name.Equals("GROUP", StringComparison.OrdinalIgnoreCase) && !name.Equals("GROUP*", StringComparison.OrdinalIgnoreCase)
        && !name.Equals("GROUP^", StringComparison.OrdinalIgnoreCase) && world.HasItem(SplitPage(name).Name) ? SplitPage(name).Name : "";

    /// <summary>引擎当成了组、可是多半不是写的人想要的那种。</summary>
    public static string GroupTrouble(string text)
    {
        if (Parts(text) is not [_, var word, .. var rest] || !word.StartsWith("GROUP", StringComparison.OrdinalIgnoreCase)) return "";
        if (IsGroup(word)) return rest is ["*" or "^", ..] ? $"「{rest[0]}」要紧挨着 GROUP 写，中间不能空格。现在引擎当成整组里的东西各抽各的" : "";
        return $"「{word}」引擎当成整组里的东西各抽各的。只能写 GROUP、GROUP* 或者 GROUP^，说明前面要空一格";
    }

    public static bool IsGroup(string word) => word.ToUpperInvariant() is "GROUP" or "GROUP*" or "GROUP^";

    /// <summary>
    /// 这个文件里哪些行不许自动改：在 GOM 的组、圆括号、写得不规矩的组里面的。
    /// 这些行现在因为读不了所以不掉；单独改好一行，它就脱开组的几率，变成自己单独掉。
    /// </summary>
    public static HashSet<int> Unsure(string[] lines)
    {
        var unsure = new HashSet<int>();
        var open = new Stack<(int Line, bool Good)>();
        (int Line, bool Good)? head = null; // 刚看到组的开头，等着左括号
        for (int i = 0; i < lines.Length; i++)
        {
            string text = lines[i].Trim();
            if (text.Length == 0 || text[0] is ';' or '；') continue;
            bool inside = open.Any(o => !o.Good);
            if (inside) unsure.Add(i);
            if (text is "{" or "(")
            {
                open.Push((head?.Line ?? i, !inside && text == "{" && head is { Good: true }));
                if (!open.Peek().Good) unsure.Add(i);
                head = null;
                continue;
            }
            if (head != null) { Rest(head.Value.Line); return unsure; } // 组的开头下面没有左括号，引擎会一直吃到底
            if (text is "}" or ")")
            {
                if (open.Count == 0) for (int j = 0; j <= i; j++) unsure.Add(j); // 多出来的右括号，不知道组从哪里开始
                else open.Pop();
                continue;
            }
            var words = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (words[0] is "{" or "(") { Rest(i); return unsure; } // 括号后面还有东西
            if (words[^1] is "}" or ")")
            {
                for (int j = open.Count == 0 ? 0 : open.Pop().Line; j <= i; j++) unsure.Add(j);
                continue;
            }
            bool child = text.StartsWith("#CHILD", StringComparison.OrdinalIgnoreCase);
            if (!child && !(words.Length > 1 && words[1].StartsWith("GROUP", StringComparison.OrdinalIgnoreCase))) continue;
            // 规矩的写法：引擎认得出，而且就是「1/几 GROUP」三种之一
            bool good = !child && !text.Contains('\t') && IsGroup(words[1]) && GroupTrouble(text).Length == 0 && EngineHost.ReadLine(text) is { GroupedDrop: not null };
            if (!good) unsure.Add(i);
            if (words[^1] is "(" or "{") open.Push((i, false)); else head = (i, good);
        }
        if (head != null) Rest(head.Value.Line);
        foreach (var (line, _) in open) Rest(line); // 没有写完的组
        return unsure;

        void Rest(int from) { for (int j = from; j < lines.Length; j++) unsure.Add(j); }
    }

    public string Why(string text)
    {
        var parts = Parts(text);
        string first = parts.Length > 0 ? parts[0] : "";
        if (first.StartsWith("#CHILD", StringComparison.OrdinalIgnoreCase)) return "这是 GOM 的组，引擎的写法是「1/几 GROUP」加花括号";
        if (first is "(" or ")" or "{" or "}") return "多出来的括号。组要写成「1/几 GROUP」，下一行单独写花括号";
        if (parts.Length < 2) return text.Contains('\t') ? "中间是 Tab，引擎只认空格" : "少了东西，写法是「1/几 物品名」。标题和说明前面要加英文分号";
        if (first.Length < 3 || !int.TryParse(first[2..], out _)) return text.StartsWith('\t') ? "行首有 Tab，引擎读不了，要换成空格或者删掉" : "几率写错了，要写成「1/几」，斜杠后面是整数。标题和说明前面要加英文分号";
        if (parts[1].Equals("Gold", StringComparison.OrdinalIgnoreCase)) return "金币的写法是「1/几 Gold 数量」，数量要大于 0";
        var (item, page) = SplitPage(parts[1]);
        if (page.Length > 0 && item.Equals("Gold", StringComparison.OrdinalIgnoreCase)) return "金币不能带页面。要让脚本管金币，就在页面里写命令给";
        if (page.Length == 0 && parts[1].IndexOfAny(['|', '｜']) is > 0 and var bar && world.HasItem(parts[1][..bar])) return $"页面写错了，要写成「{parts[1][..bar]}|@页名」，竖线是英文的，后面紧跟着 @";
        return $"物品库里没有「{item}」" + world.Suggest(item);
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
        var (name, page) = SplitPage(parts[1]); // 后面的 |@页面 一个字都不动
        string fixedName = name;
        int comment = name.IndexOf(';');
        if (comment > 0) fixedName = name[..comment];
        if (comment > 0 && page.Length > 0) return null;
        if (world.InnerName(fixedName) is { } inner) fixedName = inner;
        int at = tidy.IndexOf(name, tidy.IndexOf(parts[0], StringComparison.Ordinal) + parts[0].Length, StringComparison.Ordinal);
        string result = tidy[..at] + fixedName + (comment > 0 ? " " + name[comment..] : "") + tidy[(at + name.Length)..];
        return Good(result) ? result : null;

        bool Good(string line) => Read(line) is { GroupedDrop: null };
    }
}
