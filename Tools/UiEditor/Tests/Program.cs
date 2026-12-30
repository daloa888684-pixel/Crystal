// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text;
using PatchConverter;
using UiEditor;

// 用法：dotnet run -c Release                     跑全部测试
//       dotnet run -c Release -- 脚本文件夹        另外把这个文件夹里的脚本都读一遍、核对一遍
int passed = 0, failed = 0;
string root = Path.Combine(Path.GetTempPath(), "ui-editor-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
string? extra = args.Length > 0 ? Path.GetFullPath(args[0]) : null;
string repository = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(repository, "Legend of Mir.sln"))) repository = Path.GetDirectoryName(repository) ?? throw new Exception("要在仓库里跑");

void Test(string name, Action body)
{
    try { body(); passed++; Console.WriteLine($"通过  {name}"); }
    catch (Exception error) { failed++; Console.WriteLine($"失败  {name}\n      {error.Message}\n{error.StackTrace}"); }
}
static void Check(bool ok, string what) { if (!ok) throw new Exception("不对：" + what); }
static void Same<T>(T expected, T actual, string what) => Check(Equals(expected, actual), $"{what}，应该是 {expected}，实际是 {actual}");
static Analysis Read(ScriptDocument document, bool? defaultNpc = null) => Analyzer.Run(document.Lines, defaultNpc ?? Analyzer.GuessDefault(document.Lines, document.Path));
static ScriptDocument Page(params string[] lines) => ScriptDocument.FromText("[@MAIN]\r\n#ACT\r\n" + string.Join("\r\n", lines) + "\r\n\r\n[@去]\r\n#ACT\r\nUICLOSE 1\r\n");
static Analysis Window(params string[] lines) => Read(Page(["UIWINDOW 1 400 300 CENTER 0 0 \"测试\"", .. lines, "UISHOW 1"]));
static void Says(Analysis analysis, params string[] words)
{
    string all = string.Join(" / ", analysis.Problems);
    foreach (string word in words) Check(all.Contains(word), $"提示里没有「{word}」：{all}");
}
static void Clean(Analysis analysis) => Check(!analysis.Problems.Any(p => p.Level != Level.Info), "不该有提示：" + string.Join(" / ", analysis.Problems));

// ---------------- NPC 对话框 ----------------
BuiltInTests.Run(root, Test);

Test("NPC 对话框：只换那一个属性，同一行别的字不动", () =>
{
    var document = ScriptDocument.FromText("[@Main]\r\n#IF\r\n#SAY\r\n  前面 <Text|x=1| Y =2|text=a=b <$USERNAME>|link=@去> 后面 <Img|img=Prguse/1|x=5>\r\n; <Text|text=注释>\r\n普通一行\r\n#ELSESAY\r\n<返回/@Main>\r\n\r\n[@去]\r\n#SAY\r\n到了\r\n");
    var says = NpcPage.Says(document.Lines);
    Same("@Main,@Main（条件不满足时）,@去", string.Join(',', says), "找到的说话内容");
    var elements = NpcPage.Elements(document.Lines, says[0]);
    Same(2, elements.Count, "标签个数（注释不算）");
    NpcPage.Change(document, elements[0], ("y", "30"), ("tips", "第一行\n第二|行<b>"), ("link", ""));
    Same("  前面 <Text|x=1| Y =30|text=a=b <$USERNAME>|tips=第一行^第二｜行＜b＞> 后面 <Img|img=Prguse/1|x=5>", document.Lines[3], "改完的一行");
    Same("前面  后面|普通一行", string.Join('|', NpcPage.PlainLines(document.Lines, says[0]).Select(l => l.Trim())), "剩下的普通文字");
    NpcPage.Replace(document, NpcPage.Elements(document.Lines, says[0])[1], "");
    Check(document.Lines[3].EndsWith(" 后面 "), "删掉一个标签");
    bool refused = false;
    try { NpcPage.Change(document, elements[1], ("x", "9")); } catch (UserException) { refused = true; }
    Check(refused, "脚本变过以后不能照旧位置改");
});

Test("NPC 对话框：自己画的窗口不写 NPC 名字，老对话框和找不到底图的照旧", () =>
{
    static bool own(string line)
    {
        var document = ScriptDocument.FromText("[@Main]\r\n#SAY\r\n" + line + "\r\n");
        return NpcPage.OwnWindow(NpcPage.Elements(document.Lines, NpcPage.Says(document.Lines)[0]), name => name == "有.png" ? new Size(300, 200) : Size.Empty) != null;
    }
    Check(own("<Panel|width=400|height=300>") && own("<Img|bg=1|img=有.png>"), "自己画的窗口没认出来");
    Check(!own("普通字<Text|x=1|y=1|text=字>") && !own("<Img|bg=1|img=没有.png>"), "老对话框认成自己画的了");
});
Test("NPC 对话框：能放的每一样、模板都没有写错的地方，乱写的会提醒", () =>
{
    foreach (var (name, tag) in NpcPage.Palette)
    {
        var document = ScriptDocument.FromText("[@Main]\r\n#SAY\r\n");
        int line = NpcPage.Add(document, NpcPage.Says(document.Lines)[0], tag);
        var say = NpcPage.Says(document.Lines)[0];
        var element = NpcPage.Elements(document.Lines, say).Single();
        Same(line, element.Line, name + " 加在哪一行");
        Same("", string.Join('；', NpcPage.Problems(document.Lines, say, _ => true)), name);
        Check(NpcPage.Properties(element).Length > 3 && NpcPage.NameOf(element).Length > 0, name + " 没有属性");
    }
    string template = Workspace.TemplateNames.Single(n => n.StartsWith('7'));
    var page = ScriptDocument.FromText(Workspace.Template(template));
    foreach (var say in NpcPage.Says(page.Lines)) Same("", string.Join('；', NpcPage.Problems(page.Lines, say, _ => true)), "模板 " + say);
    var wrong = ScriptDocument.FromText("[@Main]\r\n#SAY\r\n<Panel|pos=左边|close=0><Img|img=abc|grid=1,2|max=5><Text|in=没有|text=a><Layout|list=a><Layout|list=A>\r\n");
    string all = string.Join('；', NpcPage.Problems(wrong.Lines, NpcPage.Says(wrong.Lines)[0], _ => true));
    foreach (string word in new[] { "认不出", "没有关闭按钮", "写法不对", "九宫格", "没写 value", "没有叫「没有」", "名字重复" }) Check(all.Contains(word), $"没有提醒「{word}」：{all}");
});

// ---------------- 和引擎对得上 ----------------
Test("命令表：和引擎登记的界面命令、段数一致", () =>
{
    var engine = EngineHost.Instance.UiCommands;
    Same(string.Join(' ', engine.Keys.Order()), string.Join(' ', UiSchema.Commands.Keys.Order()), "命令");
    foreach (var (command, parameters) in UiSchema.Commands) Same((parameters.Length + 1, parameters.Length + 1), engine[command], command + " 的段数");
});

Test("保底值：每条命令用保底值引擎都收", () =>
{
    var window = Window("UITEXT 1 1 10 40 50 20 \"a\"").Windows[0];
    var hud = Read(Page("UIHUD 1 200 100 TR 0 0", "UISHOW 1"), true).Windows[0];
    foreach (string command in UiSchema.Commands.Keys.Where(c => !UiSchema.IsUpdate(c)))
    {
        bool own = UiSchema.IsWindow(command);
        var tokens = LimitFinder.Safe([command, .. new string[UiSchema.Commands[command].Length]], own ? null : window);
        if (command is not ("UIBUTTON" or "UIICON")) Check(LimitFinder.Accepts(tokens, own ? null : window, true), command);
        if (UiSchema.IsControl(command) && command is not ("UIBUTTON" or "UIICON")) Check(LimitFinder.Accepts(LimitFinder.Safe(tokens, hud), hud, true), "常驻 " + command);
    }
});

Test("范围：问出来的上下限和引擎源码写的一样", () =>
{
    var analysis = Window("UITEXT 1 1 100 60 50 20 \"a\"");
    var (window, control) = (analysis.Windows[0], analysis.Windows[0].Controls[0]);
    Same((120, 1280), LimitFinder.Range(window.Tokens, 2, null, false), "窗口宽");
    Same((96, 960), LimitFinder.Range(window.Tokens, 3, null, false), "窗口高");
    Same((0, 350), LimitFinder.Range(control.Tokens, 3, window, false), "左");
    Same((30, 280), LimitFinder.Range(control.Tokens, 4, window, false), "上");
    Same((1, 300), LimitFinder.Range(control.Tokens, 5, window, false), "宽");
    Same((1, 240), LimitFinder.Range(control.Tokens, 6, window, false), "高");
    Same(256, LimitFinder.MaxText(control.Tokens, 7, window, false), "文字长度");
    Same(80, LimitFinder.MaxText(window.Tokens, 7, null, false), "标题长度");
});

Test("图库名：从客户端源码读出来", () =>
{
    foreach (string name in new[] { "Title", "Prguse", "Prguse2", "Prguse3", "UI_32bit", "Items", "MiniMap", "MMap" }) Check(ImageStore.ClientNames.ContainsKey(name), name);
    Same("MMap", ImageStore.ClientNames["MiniMap"], "MiniMap 的文件");
});

// ---------------- 读仓库里现成的脚本 ----------------
foreach (string file in Directory.GetFiles(Path.Combine(repository, "docs", "示例", "脚本界面"), "*.txt")
    .Concat(Directory.GetFiles(Path.Combine(repository, "ConfigExamples", "Envir", "NPCs"), "*.txt").Where(f => File.ReadAllText(f).Contains("UIWINDOW")))
    .Concat(extra == null ? [] : Directory.GetFiles(extra, "*.txt", SearchOption.AllDirectories)))
    Test("读回：" + Path.GetFileName(file), () =>
    {
        var document = ScriptDocument.Open(file);
        Check(!document.IsDirty, "打开就算改过了");
        var analysis = Read(document);
        Check(!analysis.HasErrors, string.Join(" / ", analysis.Problems));
        Check(extra != null && file.StartsWith(extra) || analysis.Windows.Count > 0, "没读到窗口");
        Same(document.Lines.Count(l => ScriptDocument.Tokens(l).FirstOrDefault() is { } first && UiSchema.IsControl(first.ToUpperInvariant())), analysis.Windows.Sum(w => w.Controls.Count), "控件数量");
        foreach (var control in analysis.Windows.SelectMany(w => w.Controls)) Check(control.Refused == null && control.Editable, $"第 {control.Line + 1} 行");

        string copy = Path.Combine(root, Path.GetFileName(file));
        document.Save(copy, Path.Combine(root, "备份"));
        Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(copy)), "没改东西，存出来却和原来不一样");

        // 把每个能动的控件挪一格再挪回来，也要一个字不差
        foreach (var control in analysis.Windows.SelectMany(w => w.Controls).Where(c => c.Movable))
        {
            var box = control.Bounds;
            Workspace.SetBounds(document, control, new Rectangle(0, control.Window.Top, 1, 1));
            Workspace.SetBounds(document, control, box);
        }
        document.Save(copy, Path.Combine(root, "备份"));
        Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(copy)), "挪开再挪回来，内容变了");
    });

foreach (string name in Workspace.TemplateNames.Where(n => !n.StartsWith('7')))
    Test("模板：" + name, () =>
    {
        var analysis = Read(ScriptDocument.FromText(Workspace.Template(name)));
        Check(analysis.Windows.Count > 0, "没有窗口");
        Clean(analysis);
        Same(name.Contains("00Default"), analysis.DefaultNpc, "放在哪里");
        foreach (var control in analysis.Windows.SelectMany(w => w.Controls)) Check(!control.Shown.Contains("<$"), "变量没有换成值：" + control.Shown);
    });

// ---------------- 引擎不收的，要说得清楚 ----------------
Test("报错：位置和大小超出，说出能填多少", () =>
{
    Says(Window("UITEXT 1 1 380 60 50 20 \"a\""), "「宽」是 50，这里只能填 1 到 20", "出窗口右边");
    Says(Window("UITEXT 1 1 10 10 50 20 \"a\""), "「上」是 10，这里只能填 30 到 299", "标题栏");
    Says(Read(Page("UIWINDOW 1 90 300 CENTER 0 0 \"a\"", "UISHOW 1")), "「宽」是 90，这里只能填 120 到 1280");
    Says(Read(Page("UIWINDOW 1 400 300 MIDDLE 0 0 \"a\"", "UISHOW 1")), "不认识 MIDDLE");
});
Test("报错：图片写法、页名、文字太长、段数不对", () =>
{
    Says(Window("UIIMAGE 1 1 10 40 50 20 Title5000"), "图片「Title5000」写法不对");
    Says(Window("UIBUTTON 1 1 10 40 50 20 \"a\" 去"), "不能当页名");
    Says(Window($"UITEXT 1 1 10 40 50 20 \"{new string('长', 300)}\""), "太长了，现在 300 个字，最多 256 个");
    Says(Window("UITEXT 1 1 10 40 50 20 你好 世界"), "UITEXT 要写 8 段，这一行是 9 段");
    Says(Window("UIINPUT 1 1 10 40 50 20 90 \"a\""), "只能填 1 到 80");
});
Test("报错：控件号重复、超过 48 个、表单超过 12 个", () =>
{
    Says(Window("UITEXT 1 1 10 40 50 20 \"a\"", "UITEXT 1 1 10 70 50 20 \"b\""), "控件号 1 重复了，前面第 4 行");
    var many = Window(Enumerable.Range(1, 49).Select(i => $"UITEXT 1 {i} 10 40 50 20 \"a\"").ToArray());
    Same(1, many.Windows[0].Controls.Count(c => c.Refused != null), "放不下的个数");
    Says(many, "最多放 48 个控件");
    Says(Window(Enumerable.Range(1, 13).Select(i => $"UICHECK 1 {i} 10 40 50 20 0 \"a\"").ToArray()), "加起来最多 12 个");
});
Test("报错：窗口开太多、常驻放错地方、忘了 UISHOW、写在后面", () =>
{
    Says(Read(Page(Enumerable.Range(1, 5).SelectMany(i => new[] { $"UIWINDOW {i} 200 100 CENTER 0 0 \"a\"", $"UISHOW {i}" }).ToArray())), "最多同时开 4 个普通窗口");
    Says(Read(Page("UIHUD 1 200 100 TR 0 0", "UISHOW 1"), false), "只能写在 00Default 里");
    Clean(Read(Page("UIHUD 1 200 100 TR 0 0", "UISHOW 1"), true));
    Says(Read(Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"")), "没有 UISHOW");
    Says(Read(Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UISHOW 1", "UITEXT 1 1 10 40 50 20 \"a\"")), "写在 UISHOW 后面");
    Says(Read(ScriptDocument.FromText("[@MAIN]\n#SAY\nUIWINDOW 1 400 300 CENTER 0 0 \"a\"\n")), "没有写在 #ACT 下面");
});
Test("报错：同名的页、找不到的页、改不到的控件", () =>
{
    Says(Read(ScriptDocument.FromText("[@MAIN]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"a\"\nUISHOW 1\n\n[@MAIN]\n#ACT\nUICLOSE 1\n")), "写了两遍");
    Says(Window("UIBUTTON 1 1 10 40 50 20 \"a\" @没有这页"), "@没有这页，这个文件里没有这一页");
    var known = Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UIBUTTON 1 1 10 40 50 20 \"a\" @别处", "UISHOW 1");
    Clean(Analyzer.Run(known.Lines, false, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "[@别处]" }));
    static Analysis After(string line) => Read(Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UITEXT 1 1 10 40 50 20 \"a\"", "UISHOW 1", line));
    Says(After("UISETTEXT 1 9 \"b\""), "窗口里没有这个号");
    Says(After("UISETIMAGE 1 1 Title/1"), "改不了 1 号文字");
    Says(After("UISHOW 1"), "已经 UISHOW 过");
    Clean(After("UISETTEXT 1 1 \"b\""));
});
Test("条件：两个条件里用同一个控件号不算重复，各自核对", () =>
{
    var analysis = Read(ScriptDocument.FromText(string.Join('\n', "[@MAIN]", "#ACT", "UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "#IF", "LEVEL > 10", "#ACT", "UITEXT 1 5 10 40 50 20 \"高\"",
        "#ELSEACT", "UITEXT 1 5 380 40 50 20 \"低\"", "#IF", "#ACT", "UISHOW 1")));
    Same(2, analysis.Windows[0].Controls.Count(c => c.Conditional), "有条件的控件");
    Same(1, analysis.Windows[0].Controls.Count(c => c.Refused != null), "引擎不收的");
    Says(analysis, "第 9 行：「宽」是 50");
});
Test("变量：预览显示引擎算出来的值，写成变量的坐标不给拖", () =>
{
    var analysis = Read(Page("MOV N1 77", "UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UITEXT 1 1 <$STR(N1)> 40 50 20 \"<$USERNAME>有<$STR(N1)>\"", "UISHOW 1"));
    Clean(analysis);
    var control = analysis.Windows[0].Controls[0];
    Same("玩家名字有77", control.Shown, "文字");
    Same(77, control.Bounds.X, "左");
    Check(!control.Movable, "写成变量的坐标不该能拖");
    foreach (string token in new[] { "<$USERNAME>", "<$LEVEL>", "<$GAMEGOLD>", "<$TIME(HH:mm)>", "<$STR(N1)>", "<$STR(S1)>" })
        Check(!Read(Page("MOV N1 77", "MOV S1 好", "UIWINDOW 1 400 300 CENTER 0 0 \"a\"", $"UITEXT 1 1 10 40 50 20 \"{token}\"", "UISHOW 1")).Windows[0].Controls[0].Shown.Contains("<$"), "「插入变量」里的 " + token);
});

// ---------------- 编辑 ----------------
Test("编辑：只动那一段，空格、注释、别的行原样", () =>
{
    var document = ScriptDocument.FromText("; 开头\n[@MAIN]\n#ACT\nGIVEGOLD  5\n  UIWINDOW 1 400 300 CENTER 0 0 \"a\"\n\tUITEXT   1 1   10 40 50 20   \"有 空 格\"\nUISHOW 1");
    var before = document.Text;
    var control = Read(document).Windows[0].Controls;
    // 引擎按空格取命令名，前面是制表符的行它不认
    Same(0, control.Count, "制表符开头的行");
    document = ScriptDocument.FromText(before.Replace("\tUITEXT", "  UITEXT"));
    Workspace.SetBounds(document, Read(document).Windows[0].Controls[0], new Rectangle(33, 44, 55, 66));
    Same(before.Replace("\tUITEXT   1 1   10 40 50 20", "  UITEXT   1 1   33 44 55 66"), document.Text, "改完的脚本");
});
Test("编辑：九种控件都放得进去，引擎全收", () =>
{
    var document = ScriptDocument.FromText(Workspace.Template(Workspace.TemplateNames[0]));
    foreach (string command in UiSchema.Names.Keys)
    {
        string page = command is "UIBUTTON" or "UIICON" ? Workspace.AddPage(document, "按钮", "UICLOSE 1") : "";
        int line = Workspace.AddControl(document, Read(document).Windows[0], command, new Point(9999, -50), page);
        Same(command, ScriptDocument.Tokens(document.Lines[line])[0], "新行");
    }
    var analysis = Read(document);
    Clean(analysis);
    Same(9, analysis.Windows[0].Controls.Count, "控件数");
    Same("1 2 3 4 5 6 7 8 9", string.Join(' ', analysis.Windows[0].Controls.Select(c => c.Id)), "编号");
    Check(document.Lines.Contains("[@按钮2]"), "第二个按钮页要换名字");
});
Test("编辑：常驻窗口的控件可以贴顶，选项行会补上", () =>
{
    var document = ScriptDocument.FromText("[@A]\n#ACT\nUIHUD 3 100 50 TR 0 0\nUISHOW 3\n\n[@B]\n#ACT\nUIWINDOW 4 200 100 TL 0 0 \"b\"\nUISHOW 4\n");
    Workspace.AddControl(document, Read(document).Windows[0], "UITEXT", new Point(0, 0), "");
    Workspace.SetStyle(document, Read(document).Windows[1], "UIOPTIONS", 3, "1");
    Workspace.SetStyle(document, Read(document).Windows[1], "UIPERSIST", 2, "1");
    Workspace.SetStyle(document, Read(document).Windows[1], "UIOPTIONS", 2, "5");
    Clean(Read(document));
    Check(document.Lines.Contains("UIOPTIONS 4 5 1 0") && document.Lines.Contains("UIPERSIST 4 1") && document.Lines.Contains("UITEXT 3 1 0 0 100 20 \"文字\""), document.Text);
});
Test("编辑：复制、换前后层、删除、撤销", () =>
{
    var document = Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UITEXT 1 1 10 40 50 20 \"一\"", "UITEXT 1 2 10 70 50 20 \"二\"", "UITEXT 1 3 10 100 50 20 \"三\"", "UISHOW 1");
    string before = document.Text;
    document.Checkpoint();
    var window = Read(document).Windows[0];
    Same("5 6", string.Join(' ', Workspace.Duplicate(document, window, window.Controls.Take(2).Select(c => c.Tokens), new Point(390, 10)).Select(l => l - 0 - 1)), "复制出来的行");
    window = Read(document).Windows[0];
    Same("350,50 350,80", string.Join(' ', window.Controls.Skip(3).Select(c => $"{c.Bounds.X},{c.Bounds.Y}")), "复制出来的位置收在窗口里");
    Same("4 5", string.Join(' ', window.Controls.Skip(3).Select(c => c.Id)), "复制出来的编号");
    document.Checkpoint();
    Workspace.Reorder(document, window.Controls[0], 1, true);
    window = Read(document).Windows[0];
    Same("2 3 4 5 1", string.Join(' ', window.Controls.Select(c => c.Id)), "放到最前面");
    document.Checkpoint();
    Workspace.Delete(document, window.Controls.Where(c => c.Id is "2" or "1").Select(c => c.Line));
    Same("3 4 5", string.Join(' ', Read(document).Windows[0].Controls.Select(c => c.Id)), "删除以后");
    document.Undo(); document.Undo(); document.Undo();
    Same(before, document.Text, "撤销三次");
    Check(!document.CanUndo && document.CanRedo, "撤销到底");
    document.Redo(); document.Redo(); document.Redo();
    Same("3 4 5", string.Join(' ', Read(document).Windows[0].Controls.Select(c => c.Id)), "重做三次");
});
Test("编辑：带条件的控件不会换出自己的条件", () =>
{
    var document = ScriptDocument.FromText("[@MAIN]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"a\"\nUITEXT 1 1 10 40 50 20 \"一\"\n#IF\nLEVEL > 10\n#ACT\nUITEXT 1 2 10 40 50 20 \"二\"\n#IF\n#ACT\nUISHOW 1\n");
    string before = document.Text;
    var window = Read(document).Windows[0];
    Same(-1, Workspace.Reorder(document, window.Controls[1], -1, false), "往后一层");
    Same(before, document.Text, "脚本");
    Same(4, Workspace.AddControl(document, window, "UITEXT", new Point(10, 90), ""), "新控件写在条件外面");
});
Test("文字：引号和换行换成能写的，读回来一样", () =>
{
    Same("\"他说“好” 走\"", ScriptDocument.Quote("他说\"好\"\r\n走"), "带引号");
    var document = Page("UIWINDOW 1 400 300 CENTER 0 0 \"a\"", "UITEXT 1 1 10 40 50 20 \"旧\"", "UISHOW 1");
    foreach (string text in new[] { "带 空 格", "", " 前后空格 ", "50%", "[方括号]", "; 分号", "@页名", "a|b", "他说\"好\"", "＜＞" })
    {
        document.SetToken(3, 7, ScriptDocument.Quote(text));
        var analysis = Read(document);
        Clean(analysis);
        Same(text == "他说\"好\"" ? "他说“好”" : text, analysis.Windows[0].Controls[0].Shown, "引擎收到的文字");
    }
});

// ---------------- 文件 ----------------
Test("文件：编码、换行、备份、被别人改过", () =>
{
    string body = "[@MAIN]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"中文\"\nUISHOW 1", path = Path.Combine(root, "编码.txt"), backups = Path.Combine(root, "备份2");
    foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true) })
    {
        File.WriteAllText(path, body, encoding);
        byte[] bytes = File.ReadAllBytes(path);
        var same = ScriptDocument.Open(path);
        same.Save(path, backups);
        Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "原样存回");
    }
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    File.WriteAllText(path, body, Encoding.GetEncoding(936));
    var old = ScriptDocument.Open(path);
    Check(old.WasGbk && old.IsDirty, "老编码要认出来");
    Same("中文", Read(old).Windows[0].Title, "标题");
    int count = Directory.GetFiles(backups).Length;
    old.Save(path, backups);
    Same(count + 1, Directory.GetFiles(backups).Length, "备份");
    Same("中文", Read(ScriptDocument.FromText(string.Join('\n', File.ReadLines(path)))).Windows[0].Title, "转成 UTF-8 以后");
    Check(!old.ChangedOnDisk && !old.IsDirty, "刚存完");
    File.AppendAllText(path, "\n; 别人加的");
    Check(old.ChangedOnDisk, "被别人改过");
});
Test("文件：按 00Default 的引用找别的文件里的页", () =>
{
    string npcs = Path.Combine(root, "Envir", "NPCs", "面板");
    Directory.CreateDirectory(npcs);
    File.WriteAllText(Path.Combine(npcs, "..", "00Default.txt"), "[@_Login]\n#ACT\n#INSERT [NPCs\\面板\\甲.txt]\n#INSERT [NPCs\\面板\\乙.txt]\n");
    File.WriteAllText(Path.Combine(npcs, "甲.txt"), "[@甲]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"a\"\nUIBUTTON 1 1 10 40 50 20 \"a\" @乙\nUISHOW 1\n");
    File.WriteAllText(Path.Combine(npcs, "乙.txt"), "[@乙]\n#ACT\nUICLOSE 1\n");
    File.WriteAllText(Path.Combine(npcs, "丙.txt"), "[@丙]\n");
    string first = Path.Combine(npcs, "甲.txt");
    Check(Workspace.OtherPages(first).Contains("[@乙]"), "应该找到 @乙");
    Clean(Analyzer.Run(ScriptDocument.Open(first).Lines, false, Workspace.OtherPages(first)));
    Same(0, Workspace.OtherPages(Path.Combine(npcs, "丙.txt")).Count, "没被引用的文件不算");
});
Test("图：.Lib 和图片文件夹都能取，图片文件夹优先", () =>
{
    string data = Path.Combine(root, "客户端", "Data"), pictures = Path.Combine(root, "图");
    Directory.CreateDirectory(data);
    static Image32 Solid(int width, int height, byte value) => new() { Width = width, Height = height, Pixels = Enumerable.Repeat(value, width * height * 4).ToArray() };
    using (var writer = new LibWriter(Path.Combine(data, "Title.Lib"), 3))
    {
        writer.Add(LibWriter.Pack(Solid(4, 3, 10), 0, 0));
        writer.Add(LibWriter.EmptyEntry);
        writer.Add(LibWriter.Pack(Solid(5, 6, 20), 0, 0));
        writer.Finish(new byte[4]);
    }
    using var store = new ImageStore();
    store.UseData(Path.Combine(root, "客户端"));
    Same("0 2", string.Join(' ', store.Numbers("title")), "有图的编号");
    Same((5, 6), (store.Get("Title/2")!.Width, store.Get("Title/2")!.Height), "大小");
    Same(3, store.NextNumber("Title"), "下一个编号");
    Same("图库 Title 里没有 1 号图", store.Missing("Title/1"), "空号");
    Check(store.Missing("Title/2") == null && store.Missing("Prguse/5") == null, "找得到或没法查");
    Check(store.Missing("没有的库/1")!.Contains("客户端没有叫"), "不认识的库");
    string png = Path.Combine(repository, "Tools", "PatchConverter", "说明_界面.png");
    Same("Title/2", store.AddPicture(png, pictures, "Title", 2), "放新图");
    Check(store.Get("Title/2")!.Width > 100 && File.Exists(Path.Combine(pictures, "Title", "000002.png")), "图片文件夹优先");
    try { store.AddPicture(png, pictures, "Title", 2); Check(false, "同一个编号不能盖掉"); } catch (IOException) { }
});

Test("分支：#ACT 和 #ELSEACT 各开一个同号窗口，名字和控件各归各", () =>
{
    var analysis = Read(ScriptDocument.FromText("""
        [@MAIN]
        #IF
        LEVEL > 30
        #ACT
        UIWINDOW 1 400 300 CENTER 0 0 "够等级"
        UITEXT 1 1 10 40 200 20 "你好 <$USERNAME>"
        UISHOW 1
        #ELSEACT
        UIWINDOW 1 300 200 CENTER 0 0 "不够等级"
        UITEXT 1 1 20 50 200 20 "升级再来"
        UISHOW 1
        """));
    Clean(analysis);
    Same("够等级", analysis.Windows[0].Title, "上半段标题");
    Same("不够等级", analysis.Windows[1].Title, "下半段标题");
    Same(400, analysis.Windows[0].Width, "上半段宽");
    Same(20, analysis.Windows[1].Controls[0].Bounds.X, "下半段控件");
});

Test("分支：下半段的窗口不行，上半段照样读得全", () =>
{
    var analysis = Read(ScriptDocument.FromText("""
        [@MAIN]
        #IF
        LEVEL > 30
        #ACT
        UIWINDOW 1 400 300 CENTER 0 0 "测试窗口"
        UIBUTTON 1 3 10 100 90 24 "按钮" @MAIN
        UISHOW 1
        #ELSEACT
        UIWINDOW 1 5000 300 CENTER 0 0 "太宽"
        UISHOW 1
        """));
    Same("测试窗口", analysis.Windows[0].Title, "上半段标题");
    Same(1, analysis.Problems.Count(p => p.Level == Level.Error), "错误个数");
});

Test("一行写错，后面的照样核对得准", () =>
{
    var analysis = Read(ScriptDocument.FromText("""
        [@MAIN]
        #ACT
        UIWINDOW 1 400 300 CENTER 0 0 "标题在"
        UITEXT 1 1 10 40 200 20 "第一个"
        UIBUTTON 1 2 380 100 90 24 "出窗口" @MAIN
        UITEXT 1 1 10 70 200 20 "号和第一个重了"
        UITEXT 1 3 10 90 200 20 "好的"
        UISHOW 1
        """));
    Same("标题在", analysis.Windows[0].Title, "标题");
    Same("5,6", string.Join(",", analysis.Problems.Where(p => p.Level == Level.Error).Select(p => p.Line + 1)), "错的行");
    Same("第一个", analysis.Windows[0].Controls[0].Shown, "第一个控件");
});

Test("写动作：取出一页、放回去，别的行不动", () =>
{
    var document = ScriptDocument.FromText("[@A]\r\n#ACT\r\nGIVEGOLD 1\r\n\r\n[@B]\r\n#ACT\r\nBREAK\r\n");
    Same((1, 2), PageActions.Find(document.Lines, "@a")!.Value, "位置");
    PageActions.Replace(document, "@A", ["#ACT", "GIVEGOLD 2", "BREAK"]);
    Same("[@A]\r\n#ACT\r\nGIVEGOLD 2\r\nBREAK\r\n\r\n[@B]\r\n#ACT\r\nBREAK\r\n", document.Text, "结果");
    Check(PageActions.Find(document.Lines, "@C") == null, "没有的页");
});

Snippet Pick(string name) => PageActions.Snippets.Single(s => s.Name == name) is var s ? s with { Line = Ready(s.Line), Check = Ready(s.Check) } : null!;
string? Ready(string? text) => text?.Replace("{物品}", "工具占位物品").Replace("{窗口}", "1");
List<string> Build(IEnumerable<string> start, params string[] names)
{
    var (lines, row) = (start.ToList(), 1);
    foreach (string name in names) (lines, row) = PageGuard.Insert(lines, row, Pick(name), "@按钮1");
    return lines;
}
string[] fresh = ["; 在这里写点了以后做什么", "#ACT", "LOCALMESSAGE \"点到了\" System"];

Test("写动作：菜单每一项放进新按钮，引擎每一行都认", () =>
{
    foreach (var item in PageActions.Snippets)
        Same("", string.Join(" / ", PageActions.Check(Build(fresh, item.Name), ["@页名"]).Where(p => p.Level != Level.Info && !(p.Leak && item.Name is "给金币" or "给元宝" or "给经验" or "给一件物品"))), item.Name);
    Same("", string.Join(" / ", PageActions.Check(Build(["#ACT"], PageActions.BuyExample), []).Where(p => p.Level != Level.Info)), "买东西");
});

Test("写动作：不管先点哪个，都是先查、先扣、再给，不够就停", () =>
{
    foreach (string[] order in new[] { new[] { "给一件物品", "扣金币", "扣元宝" }, ["扣元宝", "给一件物品", "扣金币"], ["扣金币", "扣元宝", "给一件物品"] })
    {
        var page = Build(fresh, order);
        Same("", string.Join(" / ", PageActions.Check(page, []).Where(p => p.Level != Level.Info)), "提醒");
        int Row(string word) => page.FindIndex(l => l.StartsWith(word));
        Check(Row("TAKEGOLD") < Row("GIVEITEM") && Row("TAKECREDIT") < Row("GIVEITEM"), "要先扣后给：\n" + string.Join("\n", page));
        Same((0u, 0u, 1), EngineHost.Instance.Rehearse(page, 10000, 100), "刚好够");
        Same((9999u, 100u, 0), EngineHost.Instance.Rehearse(page, 9999, 100), "金币差一个");
        Same((10000u, 99u, 0), EngineHost.Instance.Rehearse(page, 10000, 99), "元宝差一个");
        Same((10000u, 100u, 0), EngineHost.Instance.Rehearse(page, 10000, 100, full: true), "背包满了");
        Same((5000u, 50u, 2), EngineHost.Instance.Rehearse(page, 25000, 250, times: 5), "连点五次");
    }
});

Test("写动作：同一样扣两次，要查的数跟着加；收物品也一样", () =>
{
    var page = Build(fresh, "扣金币", "扣金币", "给元宝");
    Same("", string.Join(" / ", PageActions.Check(page, []).Where(p => p.Level != Level.Info)), "提醒");
    Same((15000u, 0u, 0), EngineHost.Instance.Rehearse(page, 15000, 0), "只够一次");
    Same((0u, 100u, 0), EngineHost.Instance.Rehearse(page, 20000, 0), "够两次");
    page = Build(fresh, "给金币", "收一件物品", "收一件物品");
    Same("", string.Join(" / ", PageActions.Check(page, []).Where(p => p.Level != Level.Info)), "提醒");
    Same((0u, 0u, 1), EngineHost.Instance.Rehearse(page, 0, 0, items: 1), "只有一件");
    Same((10000u, 0u, 1), EngineHost.Instance.Rehearse(page, 0, 0, items: 3), "有三件");
});

Test("写动作：钱不够的人点完，下一个人点照样有反应", () =>
{
    foreach (string[] names in new[] { new[] { "扣金币", "给元宝" }, ["给元宝", "扣金币"] })
        Same("5,5000", string.Join(",", EngineHost.Instance.Clicks(Build(fresh, names), 5, 15000)), string.Join("、", names));
    Same("5,15000", string.Join(",", EngineHost.Instance.Clicks(["#IF", "CHECKGOLD >= 10000", "#ACT", "TAKEGOLD 10000", "#ELSEACT", "BREAK"], 5, 15000)), "引擎把停下的记号留给下一个人");
    Check(PageGuard.Check(["#IF", "CHECKGOLD >= 10000", "#ACT", "TAKEGOLD 10000", "#ELSEACT", "BREAK"]).Any(p => p.Line == 5 && p.Text.Contains("最后一段")), "手写的要提醒");
    Same(0, PageGuard.Check([]).Count + PageGuard.Check([""]).Count + PageGuard.Tidy([]).Count, "清空了的页");
    Same(0, PageGuard.Check(["#IF", "CHECKGOLD >= 10000", "#ACT", "TAKEGOLD 10000", "#ELSEACT", "BREAK", "#IF", "#ACT", "GIVEGOLD 5"]).Count, "后面还有段的不提醒");
});

Test("安全：查脚本的时候，不在用户的硬盘上建任何文件", () =>
{
    string outside = Path.Combine(Path.GetTempPath(), "界面编辑器外面_" + Guid.NewGuid().ToString("N"));
    string up = string.Concat(Enumerable.Repeat("../", 30)) + outside.TrimStart('/');
    string[] lines = [$"ADDNAMELIST {outside}/一.txt", $"ADDNAMELIST \"{outside}/二.txt\"", $"ADDNAMELIST {up}/三.txt", $"LOADVALUE A1 \"{outside}/四.txt\" a b", $"SAVEVALUE \"{outside}/五.txt\" a b 1"];
    foreach (string line in lines) EngineHost.Instance.Understand(line, true);
    EngineHost.Instance.Understand($"CHECKNAMELIST {outside}/六.txt", false);
    Analyzer.Read(ScriptDocument.FromText("[@A]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"窗口\"\nUIBUTTON 1 1 10 40 90 24 \"按钮\" @B\n" + string.Join("\n", lines) + "\nUISHOW 1\n\n[@B]\n#ACT\n" + string.Join("\n", lines) + "\n"));
    Check(!Directory.Exists(outside), "建到外面去了");
    Same("ADDNAMELIST 工具占位.txt", EngineHost.StayInside("ADDNAMELIST D:\\服务端\\Envir\\a.txt"), "盘符");
    Same("ADDNAMELIST 领奖\\名单.txt", EngineHost.StayInside("ADDNAMELIST 领奖\\名单.txt"), "正常的不动");
});

Test("写动作：每人只领一次，连点也只给一次", () =>
{
    var page = Build(fresh, "给金币", "每人只领一次");
    Same("", string.Join(" / ", PageActions.Check(page, []).Where(p => p.Level != Level.Info)), "提醒");
    Same((10000u, 0u, 0), EngineHost.Instance.Rehearse(page, 0, 0, times: 4), "点四次");
});

Test("写动作：不够的时候停下，后面别的段也不会跑", () =>
{
    var page = Build(fresh, "扣金币", "给一件物品").Concat(["#IF", "#ACT", "GIVEGOLD 5"]).ToList();
    page = PageGuard.Tidy(page);
    Same((3u, 0u, 0), EngineHost.Instance.Rehearse(page, 3, 0), "金币不够");
});

Test("写动作：开头是 NPC 说的话，加条件不会把话弄成条件；满足几条就行的段不给加", () =>
{
    var page = Build(["你好，勇士", "<买/@买>"], "扣金币");
    Same("#IF|CHECKGOLD >= 10000|#SAY|你好，勇士|<买/@买>|#ACT|TAKEGOLD 10000", string.Join("|", page.Take(7)), "结果");
    bool stopped = false;
    try { Build(["#OR", "LEVEL > 1", "LEVEL > 2", "#ACT", "BREAK"], "扣金币"); } catch (PatchConverter.UserException) { stopped = true; }
    Check(stopped, "#OR 段要拦下");
});

Test("收取不足时说明聊天栏的提示", () =>
{
    void Tip(params string[] lines)
    {
        var warnings = PageGuard.Check(lines);
        Check(warnings.Any(p => p.Text.Contains("只在聊天栏看到一句收取失败")), "没有说明收取失败的提示在哪");
        Check(!warnings.Any(p => p.Text.Contains("看不到提示")), "还有旧提示");
    }
    Tip("#ACT", "TAKEPEARLS 1", "GIVEGOLD 5");
    Tip("#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Tip("#IF", "CHECKGOLD >= 10", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
});

Test("写动作：会白送的写法都提醒", () =>
{
    void Bad(string what, params string[] page)
    {
        Check(PageGuard.Check(page).Any(p => p.Leak), what + "，没有提醒");
    }
    Bad("没查就扣", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    string[] unchecked_ = ["#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1", "#IF", "#ACT", "GIVECREDIT 5"];
    Check(PageGuard.Check(unchecked_).Any(p => p.Text.Contains("会停在这一行") && p.Text.Contains("后面别的段照样执行")), "没说清楚不够时会怎样");
    var poor = EngineHost.Instance.Rehearse(unchecked_, 40, 0);
    Check(poor is { Gold: 40, Credit: 5, Items: 0 }, $"引擎和提示说的不一样：{poor}");
    Bad("查少了", "#IF", "CHECKGOLD >= 10", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("扣两次只查一次", "#IF", "CHECKGOLD >= 100", "#ACT", "TAKEGOLD 100", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("条件写反", "#IF", "CHECKGOLD < 100", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("不够反而扣", "#IF", "CHECKGOLD >= 100", "#ACT", "BREAK", "#ELSEACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("查的是另一样", "#IF", "CHECKITEM 铁剑", "#ACT", "TAKEITEM 木剑 1", "GIVEGOLD 5");
    Bad("数量查少了", "#IF", "CHECKITEM 木剑", "#ACT", "TAKEITEM 木剑 2", "GIVEGOLD 5");
    Bad("满足一条就行", "#OR", "CHECKGOLD >= 100", "LEVEL > 30", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("只给不扣", "#IF", "LEVEL > 30", "#ACT", "GIVEGOLD 100");
    Bad("给完就传送", "#ACT", "GIVEGOLD 100", "MOVE 0 330 330");
    Bad("给完就跳走", "#ACT", "GIVEGOLD 100", "GOTO @B");
    Bad("给经验加宝宝", "#ACT", "GIVEPET 鹿 1");
    Bad("先扣后给在两段，不够没停", "#IF", "CHECKGOLD >= 100", "#ACT", "TAKEGOLD 100", "#ELSEACT", "LOCALMESSAGE \"不够\" System", "#IF", "#ACT", "GIVEITEM 木剑 1");
    Bad("给在前一段", "#ACT", "GIVEGOLD 100", "#IF", "CHECKGOLD >= 100", "#ACT", "TAKEGOLD 50", "#ELSEACT", "BREAK");
    Bad("查在后面", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1", "#IF", "CHECKGOLD >= 100", "#ACT", "BREAK");
    Bad("GOTO 停不住", "#IF", "CHECKGOLD < 100", "#ACT", "GOTO @不够", "#IF", "#ACT", "TAKEGOLD 100", "GIVEITEM 木剑 1");
    Bad("扣一给万", "#IF", "CHECKGOLD >= 1", "#ACT", "TAKEGOLD 1", "GIVEGOLD 10000");
    Bad("记在临时变量", "#IF", "CHKVAR N1 == 0", "#ACT", "MOV N1 1", "GIVEGOLD 100");
    Bad("记了没查", "#ACT", "CALCVAR HUMAN 领过 = 1", "GIVEGOLD 100");
    Bad("TAKE 也要查", "#ACT", "TAKE 木剑 1", "MOVE 0 330 330");
    Bad("珍珠查不了", "#ACT", "TAKEPEARLS 5", "MOVE 0 330 330");
    void Good(string what, params string[] page) => Same("", string.Join(" / ", PageGuard.Check(page).Where(p => p.Level != Level.Info)), what);
    Good("先查再停", "#IF", "CHECKGOLD < 100", "#ACT", "BREAK", "#IF", "#ACT", "TAKEGOLD 100", "MOVE 0 330 330");
    Good("反着写", "#IF", "CHECKGOLD < 100", "#ACT", "LOCALMESSAGE \"不够\" System", "#ELSEACT", "TAKEGOLD 100", "MOVE 0 330 330");
    Good("用变量", "#IF", "CHECKGOLD >= <$STR(N1)>", "#ACT", "TAKEGOLD <$STR(N1)>", "MOVE 0 330 330");
});

Test("写动作：光标停在哪一行都一样，注释和空行也不会把动作挤到条件外面", () =>
{
    string[][] starts = [fresh, ["; 说明"], ["", "; 说明", "", "#ACT", "", "LOCALMESSAGE \"好\" System", ""], ["#ACT"], [""], ["; 上", "#IF", "LEVEL >= 1", "#ACT", "; 中", "#ELSEACT", "LOCALMESSAGE \"级别不够\" System", "; 下"]];
    string[][] orders = [["每人只领一次", "给金币"], ["给金币", "每人只领一次"], ["扣元宝", "给金币"], ["给金币", "扣元宝"], ["等级够", "给金币", "每人只领一次"]];
    int tried = 0;
    foreach (var start in starts)
        foreach (var order in orders)
            for (int where = 0; where < 81; where++)
            {
                var lines = start.ToList();
                int left = where;
                foreach (string name in order) { lines = PageGuard.Insert(lines, left % Math.Max(1, lines.Count), Pick(name), "@甲", new DateTime(2026, 1, 1).AddSeconds(++tried)).Lines; left /= 3; }
                string page = string.Join("\n", lines);
                Check(!PageGuard.Check(lines).Any(p => p.Leak), "插出来的页有漏洞：\n" + page);
                bool once = order.Contains("每人只领一次");
                var end = EngineHost.Instance.Rehearse(lines, 0, once ? 0u : 100, times: 3);
                Check(end.Gold == 10000 && end.Credit == 0, $"点三次拿到 {end.Gold}：\n{page}");
            }
});

Test("写动作：随手插、删、换行序，凡是假玩家真能白拿的页，都要提醒", () =>
{
    var random = new Random(int.TryParse(Environment.GetEnvironmentVariable("SEED"), out int seed) ? seed : 11);
    int rounds = int.TryParse(Environment.GetEnvironmentVariable("ROUNDS"), out int asked) ? asked : 1500, free = 0, warned = 0;
    string[] names = ["给一件物品", "给金币", "给元宝", "收一件物品", "扣金币", "扣元宝", "每人只领一次", "等级够", "金币够（只查不扣）", "背包有空格", "屏幕提示"];
    string[] loose = ["#IF", "#ACT", "#ELSEACT", "BREAK", "TAKEGOLD 10000", "TAKECREDIT 100", "GIVEGOLD 10000", "GIVEITEM 工具占位物品 1", "CHECKGOLD < 10000", "CHECKGOLD >= 5000", "#OR", "TAKEITEM 工具占位物品 1", "", "; 注释"];
    for (int n = 0; n < rounds; n++)
    {
        var lines = fresh.ToList();
        for (int step = random.Next(1, 7); step > 0; step--)
        {
            int at = random.Next(lines.Count);
            switch (random.Next(6))
            {
                case 0: lines.Insert(at, loose[random.Next(loose.Length)]); break;
                case 1 when lines.Count > 2: lines.RemoveAt(at); break;
                case 2: int other = random.Next(lines.Count); (lines[at], lines[other]) = (lines[other], lines[at]); break;
                default:
                    try { lines = PageGuard.Insert(lines, at, Pick(names[random.Next(names.Length)]), "@乱", new DateTime(2027, 1, 1).AddSeconds(n)).Lines; } catch (PatchConverter.UserException) { }
                    break;
            }
        }
        bool gain = false;
        for (int w = 0; w < 10 && !gain; w++)
        {
            uint gold = new uint[] { 0, 1, 4999, 5000, 9999, 10000, 15000, 100000 }[random.Next(8)], credit = new uint[] { 0, 1, 99, 100, 5000 }[random.Next(5)];
            int items = random.Next(4);
            var first = EngineHost.Instance.Rehearse(lines, gold, credit, items);
            var last = EngineHost.Instance.Rehearse(lines, 0, 0, resume: true, times: 2);
            // 第一次可能是正当领的，看后面两次还赚不赚
            gain = last.Gold >= first.Gold && last.Credit >= first.Credit && last.Items >= first.Items && last != first;
        }
        bool told = PageGuard.Check(lines).Any(p => p.Leak);
        if (gain) free++;
        if (told) warned++;
        Check(!gain || told, "真能白拿，却没提醒：\n" + string.Join("\n", lines));
    }
    Console.WriteLine($"      试了 {rounds} 页，真能白拿的 {free} 页全提醒了，一共提醒 {warned} 页");
});

Test("写动作：不够时先停下，再做别的，传送的地图名写错也停得住", () =>
{
    var lines = PageGuard.Insert(["#IF", "LEVEL >= 1", "#ACT", "#ELSEACT", "MOVE 没有这张图 1 1", "#IF", "#ACT", "GIVEGOLD 10000"], 1, Pick("扣元宝"), "@甲").Lines;
    Same("BREAK", lines[lines.IndexOf("#ELSEACT") + 1], "先停下");
    Same(0u, EngineHost.Instance.Rehearse(lines, 0, 0).Gold, "没扣元宝不能给");
});

Test("写动作：自己起名的变量记「领过了」也认，刚写进去就查的不算", () =>
{
    void Told(bool leak, string what, params string[] page) => Same(leak, PageGuard.Check(page, p => p switch
    {
        "@换天" => ["#IF", "NOT EQUAL N$日子 N$今天", "#ACT", "MOV N$日子 N$今天", "MOV N$领过 0"],
        "@清零" => ["#ACT", "MOV N$领过 0"],
        _ => null
    }).Any(p => p.Leak), what);
    string[] once = ["#IF", "CHKVAR N$领过 >= 1", "#ACT", "BREAK", "#IF", "#ACT", "MOV N$领过 1", "GIVEGOLD 5"];
    Told(false, "先查后记", once);
    Told(false, "过一天才清", ["#ACT", "CALLEX @换天", .. once]);
    Told(true, "每次都清", ["#ACT", "MOV N$领过 0", .. once]);
    Told(true, "别的页里每次都清", ["#ACT", "CALLEX @清零", .. once]);
    Told(true, "没记", "#IF", "CHKVAR N$领过 >= 1", "#ACT", "BREAK", "#IF", "#ACT", "GIVEGOLD 5");
    Told(true, "随机数", "#ACT", "RANDOMNUM N$点 1 100", "#IF", "CHKVAR N$点 > 50", "#ACT", "GIVEGOLD 5", "MOV N$点 0");
    Told(false, "扣积分", "#IF", "CHKVAR N$积分 < 100", "#ACT", "BREAK", "#IF", "#ACT", "DEC N$积分 100", "GIVEGOLD 5");
});

Test("写动作：一百段的回收页，马上查完，也不乱报", () =>
{
    string[] parts = [.. Enumerable.Range(1, 100).SelectMany(n => new[] { "#IF", $"CHECKITEM 装备{n} 1", "#ACT", $"TAKEITEM 装备{n} 1", $"GIVEGOLD {n * 100}" })];
    PageGuard.Check(parts); // 第一次要问引擎认不认识每一行，不算
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Same("", string.Join(" / ", PageGuard.Check(parts).Where(p => p.Level != Level.Info)), "提醒");
    Check(clock.ElapsedMilliseconds < 500, $"查了 {clock.ElapsedMilliseconds} 毫秒");
    Check(PageGuard.Check([.. parts, "#IF", "LEVEL > 1", "#ACT", "GIVEGOLD 5"]).Any(p => p.Leak && p.Line == 503), "最后夹一段白送的");
    Check(PageGuard.Check(["#IF", "LEVEL > 1", "#ACT", "GIVEGOLD 5", .. parts]).Any(p => p.Leak && p.Line == 3), "最前面夹一段白送的");
});

Test("写动作：两个 NPC 同名的页，各领各的；同一页再插一次沿用原来的记号", () =>
{
    var one = PageGuard.Insert(Build(fresh, "给金币"), 1, Pick("每人只领一次"), "@按钮1", new DateTime(2026, 1, 2, 3, 4, 5)).Lines;
    var two = PageGuard.Insert(Build(fresh, "给金币"), 1, Pick("每人只领一次"), "@按钮1", new DateTime(2026, 1, 2, 3, 4, 6)).Lines;
    Same(10000u, EngineHost.Instance.Rehearse(one, 0, 0, times: 2).Gold, "甲");
    Same(10000u, EngineHost.Instance.Rehearse(two, 0, 0, times: 2).Gold, "乙");
    var again = PageGuard.Insert(one, 1, Pick("每人只领一次"), "@按钮1", new DateTime(2027, 1, 1)).Lines;
    Same(1, again.SelectMany(l => l.Split(' ')).Where(w => w.StartsWith("领过_")).Distinct().Count(), "记号");
});

Test("写动作：跳到本文件别的页接着算，跳到别的文件说清楚", () =>
{
    List<string> file = ["[@A]", "#IF", "CHECKGOLD >= 100", "#ACT", "TAKEGOLD 100", "GOTO @发货", "", "[@B]", "#ACT", "GOTO @发货", "", "[@发货]", "#ACT", "GIVEGOLD 5"];
    IReadOnlyList<string>? Page(string page) => PageActions.Body(file, page);
    Same("", string.Join(" / ", PageGuard.Check(Page("@A")!, Page)), "扣了才跳");
    Same("1", string.Join(",", PageGuard.Check(Page("@B")!, Page).Where(p => p.Leak).Select(p => p.Line)), "没扣就跳");
    // 先查、跳走，后面还有一段闲话：跳是这一页跑完才跳，查过的还算数
    Same("", string.Join(" / ", PageGuard.Check(["#IF", "CHECKGOLD >= 100", "#ACT", "GOTO @收钱", "#IF", "#ACT", "LOCALMESSAGE \"好\" System"], page => page == "@收钱" ? ["#ACT", "TAKEGOLD 100"] : null)), "查了再跳去扣");
    IReadOnlyList<string>? Two(string page) => page switch { "@送" => ["#ACT", "GIVEGOLD 5"], "@买" => ["#IF", "CHECKGOLD >= 100", "#ACT", "TAKEGOLD 100", "GIVEGOLD 5"], _ => null };
    foreach (string jump in new[] { "LOOPGOTO @送 3", "RANDOMGOTO 100 50:@买|100:@送", "RANDOMGOTO 100 50:@送" })
        Check(PageGuard.Check(["#ACT", jump], Two).Any(p => p.Leak && p.Line == 1), jump);
    Same(0, PageGuard.Check(["#ACT", "RANDOMGOTO 100 50:@买|100:@买"], Two).Count(p => p.Leak), "随机跳的都收钱");
    Check(PageGuard.Check(["#ACT", "GOTO @外面"], Page).Single() is { Level: Level.Info } far && far.Text.Contains("@外面"), "别的文件");
    var document = ScriptDocument.FromText("[@MAIN]\n#SAY\n<领/@领>\n\n[@领]\n#ACT\nGIVEGOLD 5\nMOVE 0 1 1\n");
    Check(Analyzer.Read(document).Problems.Any(p => p.Leak && p.Line == 6), "文字链接的页");
});

Test("写动作：真脚本的每一页都不误报", () =>
{
    List<string> wrong = [], leaks = [];
    int count = 0;
    foreach (string file in Directory.GetFiles(Path.Combine(repository, "docs", "示例"), "*.txt", SearchOption.AllDirectories)
        .Concat(Directory.GetFiles(Path.Combine(repository, "ConfigExamples", "Envir", "NPCs"), "*.txt", SearchOption.AllDirectories))
        .Concat(extra == null ? [] : Directory.GetFiles(extra, "*.txt", SearchOption.AllDirectories)))
    {
        var lines = ScriptDocument.Open(file).Lines;
        var pages = lines.Where(l => l.StartsWith("[@") && l.TrimEnd().EndsWith(']')).ToList();
        foreach (string page in pages)
        {
            var (start, length) = PageActions.Find(lines, page)!.Value;
            count++;
            leaks.AddRange(PageGuard.Check(lines.Skip(start).Take(length).ToList(), p => PageActions.Body(lines, p)).Where(p => p.Level != Level.Info).Select(p => $"{Path.GetFileName(file)} {page} {p}"));
            wrong.AddRange(PageActions.Check(lines.Skip(start).Take(length).ToList(), pages).Where(p => p.Level == Level.Error).Select(p => $"{Path.GetFileName(file)} {page} {p}"));
        }
    }
    Console.WriteLine($"      看了 {count} 页，提醒会白送或没查背包 {leaks.Count} 处");
    if (Environment.GetEnvironmentVariable("LEAKS") is { } save) File.WriteAllLines(save, leaks);
    Same("", string.Join("\n      ", wrong.Take(20)), "误报");
});

Test("写动作：按钮点进去的页写错了，主窗口也会提醒", () =>
{
    var document = ScriptDocument.FromText("[@A]\n#ACT\nUIWINDOW 1 400 300 CENTER 0 0 \"窗口\"\nUIBUTTON 1 1 10 40 90 24 \"按钮\" @B\nUISHOW 1\n\n[@B]\n#ACT\nGIVEGOLDS 5\nGIVEGOLD 5\n");
    var analysis = Analyzer.Read(document);
    Same("8,9", string.Join(",", analysis.Problems.Select(p => p.Line).Distinct().Order()), "哪几行");
});

Test("写动作：错的行说得清", () =>
{
    var problems = PageActions.Check(["GIVEGOLD 5", "#IF", "GIVEGOLD 5", "#ACT", "GIVEGOLDS 5", "GOTO @没有", "GIVEGOLD", "TAKEITEM 木剑", "#ELSE", "[@X]"], []);
    foreach (var problem in problems) Console.WriteLine("      " + problem);
    Same("0,2,4,5,6,7,8,9", string.Join(",", problems.Where(p => p.Level != Level.Info).Select(p => p.Line).Distinct()), "哪些行");
});

Test("乱改：随手拖、加、复制、换层、删、写动作一千次，引擎始终收，撤销能退回原样", () =>
{
    var random = new Random(7);
    foreach (string name in Workspace.TemplateNames.Where(n => !n.StartsWith('7')))
    {
        var document = ScriptDocument.FromText(Workspace.Template(name));
        string original = document.Text;
        for (int step = 0; step < 170; step++)
        {
            var analysis = Analyzer.Read(document, true);
            // 删了别处要用的控件，工具会报「窗口里没有这个号」，那是对的
            var errors = analysis.Problems.Where(p => p.Level == Level.Error && !p.Text.Contains("没有这个号")).ToList();
            Check(errors.Count == 0, $"{name} 第 {step} 步：" + string.Join(" / ", errors));
            if (step % 40 == 39) { document.Undo(); continue; }
            document.Checkpoint();
            var window = analysis.Windows[random.Next(analysis.Windows.Count)];
            var control = window.Controls.Count > 0 ? window.Controls[random.Next(window.Controls.Count)] : null;
            int what = random.Next(7);
            if (control == null || what == 0 && window.Controls.Count < 40)
            {
                string command = UiSchema.Names.Keys.ElementAt(random.Next(UiSchema.Names.Count));
                if (command is "UIINPUT" or "UICHECK" && window.Controls.Count(c => c.Command is "UIINPUT" or "UICHECK") >= 10) command = "UITEXT";
                string page = command is "UIBUTTON" or "UIICON" ? Workspace.AddPage(document, "按钮", "BREAK") : "";
                Workspace.AddControl(document, window, command, new Point(random.Next(-50, 900), random.Next(-50, 700)), page);
            }
            else if (what == 1 && window.Controls.Count < 40 && control.Command is not ("UIINPUT" or "UICHECK")) Workspace.Duplicate(document, window, [control.Tokens], new Point(10, 10));
            else if (what == 2) Workspace.Reorder(document, control, random.Next(2) * 2 - 1, random.Next(2) == 0);
            else if (what == 3 && window.Controls.Count > 2) Workspace.Delete(document, [control.Line]);
            else if (what == 4 && control.Command == "UIBUTTON" && PageActions.Find(document.Lines, control.Param(8)) != null) PageActions.Replace(document, control.Param(8), ["#ACT", "GIVEGOLD 1", "BREAK"]);
            else Workspace.SetBounds(document, control, new Rectangle(random.Next(-50, 900), random.Next(-50, 700), random.Next(-5, 900), random.Next(-5, 700)));
        }
        while (document.CanUndo) document.Undo();
        Same(original, document.Text, name + " 撤销到底");
    }
});

Test("保险：常驻模板的号避开 NPC 窗口；用小号会说一声", () =>
{
    var analysis = Analyzer.Read(ScriptDocument.FromText(Workspace.Template(Workspace.TemplateNames[4])));
    Check(analysis.Windows.Where(w => w.Hud).All(w => int.Parse(w.Id) > 60000), "模板的号");
    analysis = Analyzer.Read(ScriptDocument.FromText("[@A]\n#ACT\nUIHUD 1 100 50 TR -100 0\nUISHOW 1\n"));
    Check(analysis.Problems.Any(p => p.Text.Contains("60001")), "没有提醒小号");
});

Test("保险：两种编码都读不出来的行不让存", () =>
{
    string path = Path.Combine(root, "坏行.txt");
    byte[] bytes = [.. Encoding.UTF8.GetBytes("[@A]\n; 好的一行\n"), 0xFF, 0xFF, (byte)'\n'];
    File.WriteAllBytes(path, bytes);
    var document = ScriptDocument.Open(path);
    Same("2", string.Join(",", document.BrokenLines), "坏行");
    bool stopped = false;
    try { document.Save(path, Path.Combine(root, "备份坏")); } catch (PatchConverter.UserException) { stopped = true; }
    Check(stopped && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), "要拦下，原文件不动");
});

Test("保险：混了一行老编码，别的中文不能乱，存出来每一行都对", () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    string path = Path.Combine(root, "混编码.txt");
    foreach (bool bom in new[] { false, true })
    {
        File.WriteAllBytes(path, [.. bom ? Encoding.UTF8.Preamble : [], .. Encoding.UTF8.GetBytes("[@A]\n; 第一行好的\n"), .. Encoding.GetEncoding(936).GetBytes("; 老编码的一行\n"), .. Encoding.UTF8.GetBytes("; 最后也好")]);
        var document = ScriptDocument.Open(path);
        Same("[@A]|; 第一行好的|; 老编码的一行|; 最后也好", string.Join("|", document.Lines), "读出来");
        document.Save(path, Path.Combine(root, "备份混"));
        Same("[@A]\n; 第一行好的\n; 老编码的一行\n; 最后也好", File.ReadAllText(path), "存出来");
    }
});

Test("保险：别的页里不认识的 # 段落会让服务端开不起来，要报不行", () =>
{
    var document = ScriptDocument.FromText(Workspace.Template(Workspace.TemplateNames[0]) + "\r\n[@别的页]\r\n#IF\r\n#ACT\r\nGIVEGOLD 1\r\n#ELSE\r\nBREAK\r\n");
    int line = document.Lines.IndexOf("#ELSE");
    Check(Analyzer.Read(document).Problems.Any(p => p.Level == Level.Error && p.Line == line), "没有报 #ELSE");
});

Test("保险：当前文件夹被选文件的窗口换走以后，不在那里建任何文件", () =>
{
    string server = Path.Combine(root, "正式服"), before = Environment.CurrentDirectory;
    Directory.CreateDirectory(server);
    Environment.CurrentDirectory = server;
    try
    {
        Analyzer.Read(ScriptDocument.FromText("[@A]\n#ACT\nADDNAMELIST 名单.txt\nUIWINDOW 1 400 300 CENTER 0 0 \"窗口\"\nUIBUTTON 1 1 10 40 90 24 \"按钮\" @B\nUISHOW 1\n\n[@B]\n#ACT\nADDNAMELIST 名单2.txt\n"));
        EngineHost.Instance.Understand("ADDNAMELIST 名单3.txt", true);
        Same(0, Directory.GetFileSystemEntries(server).Length, "建出来的东西");
    }
    finally { Environment.CurrentDirectory = before; }
});

Test("速度：一万行的 00Default 里改一个控件，等得起", () =>
{
    var text = new StringBuilder();
    for (int i = 0; i < 600; i++) text.Append($"[@_第{i}页]\n#IF\nLEVEL > {i}\n#ACT\nMOV N1 {i}\nLOCALMESSAGE \"你好 <$USERNAME>\" System\n#ELSEACT\nGOTO @_第{(i + 1) % 600}页\n").Append(string.Concat(Enumerable.Repeat("; 说明说明说明\n", 10)));
    for (int i = 1; i <= 10; i++) text.Append($"[@窗口{i}]\n#ACT\nUIWINDOW {i} 500 400 CENTER 0 0 \"窗口\"\n").Append(string.Concat(Enumerable.Range(1, 48).Select(n => $"UIBUTTON {i} {n} 10 {30 + n} 90 20 \"按钮{n}\" @_第{n}页\n"))).Append($"UISHOW {i}\n");
    var document = ScriptDocument.FromText(text.ToString());
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var analysis = Read(document, true);
    long read = clock.ElapsedMilliseconds;
    Clean(analysis);
    clock.Restart();
    var control = analysis.Windows[0].Controls[0];
    for (int i = 3; i <= 6; i++) LimitFinder.Range(control.Tokens, i, control.Window, true);
    Console.WriteLine($"      {document.Lines.Count} 行，读一遍 {read} 毫秒，问四个范围 {clock.ElapsedMilliseconds} 毫秒");
    Check(read < 3000, "读得太慢");
});

try { Directory.Delete(root, true); } catch (IOException) { }
Console.WriteLine($"\n通过 {passed}，失败 {failed}");
return failed == 0 ? 0 : 1;
