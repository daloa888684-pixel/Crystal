// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;
using StatTool;
using StatTool.Tests;

// 引擎一个进程只能读一个服务端，所以跟窗口程序一样，每件事都另开一个自己去做
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
if (Jobs.Is(args)) return Jobs.Run(args, output);
if (args is ["造", var target]) { Samples.Create(target); return 0; }
if (args is ["打", var place]) return Fights.Run(place);
if (args is ["全表", var real]) { Console.WriteLine(Everything(real)); return 0; }

int passed = 0, failed = 0;
void Check(bool good, string what) { if (good) passed++; else { failed++; Console.WriteLine("不对：" + what); } }

string root = Path.Combine(Path.GetTempPath(), "数值表工具测试_" + Guid.NewGuid().ToString("N")), server = Path.Combine(root, "测试服");
Directory.CreateDirectory(root);
try
{
    Check(Self("造", server) == 0, "造测试服");
#if WINDOWS
    if (args is ["--升级窗口自检"]) return LevelingWindowTests.Run(server);
#endif
    LevelingTests.Run(server, Child, Check);
    if (args is ["--升级自检"])
    {
        Console.WriteLine($"升级估算通过 {passed}，失败 {failed}");
        return failed == 0 ? 0 : 1;
    }
    byte[] database = File.ReadAllBytes(Path.Combine(server, "Server.MirDB")), exp = File.ReadAllBytes(Path.Combine(server, "Configs", "ExpList.ini"));
    // 几组互不相干的一起跑
    var parts = new[] { Task.Run(() => Self("打", Copy("打架"))), Task.Run(() => Checkups(Copy("体检"))), Task.Run(() => Dangers(Copy("危险"))) };
    ExpFiles();
    Tables();
    foreach (var part in parts) Check(part.Result == 0, "分出去跑的那一组有不对的，看上面");

    void Tables()
    {
        string file = Path.Combine(root, "表.xlsx");
        Check(Job("--导出", server, file, out _) == 0, "导出");
        Check(Same(server), "导出不改服务端");
        Check(Job("--看差别", server, file, out var none) == 0 && none.Difference!.Changes.Count == 0 && none.Difference.Errors.Count == 0 && none.Difference.Notes.Count == 0, "原样导回没有差别");
        Check(Job("--写入", server, file, out var idle) == 0 && idle.Message.Contains("没有要写的") && Same(server) && !Directory.Exists(Path.Combine(server, Store.FolderName)), "没有差别就不写、不留备份");

        // 各种类型的列各改一处
        var book = new Book(file);
        book.Set("物品", "2", "攻击上限", "11");
        book.Set("物品", "2", "暴击几率", " ３ "); // 全角数字带空格，也是藏起来的列
        book.Set("物品", "2", "价格", "1,200");
        book.Set("物品", "2", "品质", "稀有");
        book.Set("物品", "2", "职业", "战士，法师");
        book.Set("物品", "2", "绑定", "不能丢、不能卖");
        book.Set("物品", "2", "能挖矿", "是");
        book.Set("物品", "10", "说明文字", "新的第一行\n第二行");
        book.Set("物品", "11", "说明文字", "只剩一行");
        book.Set("物品", "7", "生命", ""); // 清空就是 0
        book.Set("物品", "3", "价格", ""); // 别的数字空着当没改
        book.Set("怪物", "3", "经验", "77");
        book.Set("怪物", "3", "是 BOSS", "是");
        book.Set("技能", "FireBall", "伤害倍数", "1.35");
        book.Set("升级经验", "5", "升到下一级要多少经验", "4321");
        book.Set("升级经验", "40", "升到下一级要多少经验", "999999");
        book.Remove("怪物", "9"); // 删一行不会删怪
        book.Add("物品", "7", ("编号", ""), (StatTool.Tables.Inner, "新做的甲"), ("防御上限", "8"));
        string edited = book.Save("改过.xlsx");
        Check(Job("--看差别", server, edited, out var seen) == 0, "看差别");
        var changes = seen.Difference!.Changes;
        void Has(string table, string key, string field, string old, string now) => Check(changes.Any(c => c.Table == table && c.Key == key && c.Field == field && c.Old == old && c.New == now), $"差别里要有 {table} {key} {field} {old} → {now}");
        Has("物品", "2", "攻击上限", "10", "11"); Has("物品", "2", "暴击几率", "0", "3"); Has("物品", "2", "价格", "1000", "1200"); Has("物品", "2", "品质", "普通", "稀有");
        Has("物品", "2", "职业", "全职业", "战士、法师"); Has("物品", "2", "绑定", "无", "不能丢、不能卖"); Has("物品", "2", "能挖矿", "否", "是"); Has("物品", "7", "生命", "20", "0");
        Has("怪物", "3", "经验", "30", "77"); Has("怪物", "3", "是 BOSS", "否", "是"); Has("技能", "FireBall", "伤害倍数", "1", "1.35"); Has("升级经验", "5", "升到下一级要多少经验", "2500", "4321");
        Check(changes.Count(c => !c.IsNew) == 15, $"旧行只有 15 处差别，看到 {changes.Count(c => !c.IsNew)}");
        Check(changes.Where(c => c.IsNew).Select(c => c.Key).Distinct().Single() == "53" && changes.Any(c => c.IsNew && c.Field == "防御上限" && c.New == "8"), "新加的一行编号接在最后");
        Check(Same(server), "看差别不写");

        // 开着不写
        if (!OperatingSystem.IsWindows())
        {
            string program = Path.Combine(server, "Server.exe");
            File.Copy("/bin/sleep", program);
            using var running = Process.Start(program, "30")!;
            Thread.Sleep(200);
            Check(Job("--写入", server, edited, out var open) == 2 && open.Error.Contains("正开着") && Same(server), "服务端开着拒绝写");
            Check(Job("--看差别", server, edited, out _) == 0, "服务端开着也能看差别");
            running.Kill();
            running.WaitForExit();
            File.Delete(program);
        }

        string before = Dump(server);
        Check(Job("--写入", server, edited, out var written) == 0 && written.Message.Contains("改了 15 格") && written.Message.Contains("加了 1 行"), "写入：" + written.Error);
        Check(Job("--看差别", server, edited, out var again) == 0 && again.Difference!.Changes.Count == 0, "写完再看没有差别：" + string.Join("；", again.Difference?.Changes.Take(3).Select(c => c.ToString()) ?? []));
        var (was, now) = (before.Split('\n'), Dump(server).Split('\n'));
        Check(was.Except(now).Count() == 15 && now.Except(was).Count(l => !l.StartsWith("物品 53 ")) == 15, "全表逐格比，只有改过的 15 格变了");
        string text = File.ReadAllText(Path.Combine(server, "Configs", "ExpList.ini"));
        Check(text.StartsWith("; 我的经验表，别弄丢这行注释\r\n[Exp]\r\n") && text.Contains("\r\nLevel5=4321\r\n") && text.Contains("\r\nLevel40=999999\r\nLevel41=160000\r\n") && text.EndsWith("\r\n[别的]\r\nLevel3=7\r\n"), "经验表只动该动的行，后面没写的一级补上原来的数");
        Check(!Directory.EnumerateFiles(server, "~*").Any() && !Directory.Exists(Path.Combine(server, "Back Up")), "服务端里没有留下临时文件");

        // 别处又改过：表是旧的，改同一格要标出来，没改的格子不能把别处的改动盖回去
        var late = new Book(file);
        late.Set("怪物", "3", "经验", "88");
        Check(Job("--看差别", server, late.Save("晚到.xlsx"), out var conflict) == 0 && conflict.Difference!.Changes is [{ Field: "经验", Old: "77", New: "88" } only] && only.Note.Contains("30") && only.Note.Contains("77"), "旧表只带自己改的那一格，并提醒别处改过");
        // 看完差别以后表又被改了
        string answer = Path.Combine(root, "看过.json");
        Check(Self("--看差别", server, Path.Combine(root, "晚到.xlsx"), "--结果", answer) == 0, "留下看过的差别");
        late.Set("怪物", "4", "经验", "1");
        late.Save("晚到.xlsx");
        Check(Self("--写入", server, Path.Combine(root, "晚到.xlsx"), "--结果", answer) == 2 && Jobs.Read(answer).Error.Contains("不一样"), "和看过的不一样就不写");

        // 填错的一处都不许写
        void Bad(string what, string expect, Action<Book> change)
        {
            var bad = new Book(file);
            change(bad);
            string path = bad.Save("错.xlsx");
            var hash = Store.HashOf(File.ReadAllBytes(Path.Combine(server, "Server.MirDB")));
            Check(Job("--看差别", server, path, out var reply) == 1 && reply.Difference!.Errors.Any(e => e.Contains(expect)), $"{what} 要报「{expect}」，实际：{string.Join("；", reply.Difference?.Errors ?? [reply.Error])}");
            Check(Job("--写入", server, path, out _) == 2 && hash == Store.HashOf(File.ReadAllBytes(Path.Combine(server, "Server.MirDB"))), what + " 不许写");
        }
        Bad("字母当数字", "不是数字", b => b.Set("物品", "1", "价格", "很贵"));
        Bad("超过引擎能存的", "只能填 0 到 255", b => b.Set("物品", "1", "要求多少", "300"));
        Bad("小数", "要填整数", b => b.Set("怪物", "1", "等级", "1.5"));
        Bad("没有这个选项", "没有「仙器」这一项", b => b.Set("物品", "1", "品质", "仙器"));
        Bad("是否填别的", "只能填「是」或「否」", b => b.Set("物品", "1", "能挖矿", "也许"));
        Bad("改内部名", "内部名不能改", b => b.Set("物品", "1", StatTool.Tables.Inner, "别的剑"));
        Bad("编号重复", "前面已经有一行", b => b.Add("物品", "1"));
        Bad("编号不存在", "数据库里没有编号 9999", b => b.Add("物品", "1", ("编号", "9999")));
        Bad("新加的重名", "已经有了", b => b.Add("怪物", "1", ("编号", ""), ("经验", "5")));
        Bad("新加的没名字", "要填内部名", b => b.Add("怪物", "1", ("编号", ""), (StatTool.Tables.Inner, "")));
        Bad("技能不能加", "不能加新的一行", b => b.Add("技能", "FireBall", ("技能", "")));
        Bad("经验填 0", "经验要大于 0", b => b.Set("升级经验", "3", "升到下一级要多少经验", "0"));

        File.WriteAllText(Path.Combine(root, "假.xlsx"), "这不是表格");
        Check(Job("--看差别", server, Path.Combine(root, "假.xlsx"), out var fake) == 2 && fake.Error.Contains("不是 .xlsx"), "不是表格的文件说清楚");
        Check(Job("--导出", root + "没有", file, out var nowhere) == 2 && nowhere.Error.Contains("找不到"), "没有的文件夹说清楚");

        // 随便改几百格，写进去读出来要一样，再一路退回去
        var random = new Random(7);
        var wild = new Book(Export("随机底表.xlsx"));
        int cells = wild.Shake(random, 400);
        Check(Job("--写入", server, wild.Save("随机.xlsx"), out var shaken) == 0, "随机改 400 格写入：" + shaken.Error);
        Check(shaken.Difference!.Changes.Count == cells, $"随机改了 {cells} 格，写了 {shaken.Difference.Changes.Count} 格");
        Check(Job("--看差别", server, Path.Combine(root, "随机.xlsx"), out var settled) == 0 && settled.Difference!.Changes.Count == 0, "随机改的读回来都对");

        var backups = Store.List(server);
        Check(backups.Count == 2, "两次写入两份备份");
        Check(Store.ChangedSince(server, backups[0]).Count == 0 && Store.ChangedSince(server, backups[1]).Count > 0, "认得出后来又改过");
        Check(Job("--退回", server, backups[0].Folder, out _) == 0 && Job("--退回", server, backups[1].Folder, out _) == 0 && Same(server), "一次一次退回去，和最早的一个字节不差");
        Check(Store.List(server).Count == 4, "退回也留备份");
        string saved = Path.Combine(backups[1].Folder, "Server.MirDB");
        File.WriteAllBytes(saved, [1, 2, 3]);
        Check(Job("--退回", server, backups[1].Folder, out var spoiled) == 2 && spoiled.Error.Contains("被改过") && Same(server), "备份坏了不退");

        string Export(string name) { string path = Path.Combine(root, name); Check(Job("--导出", server, path, out _) == 0, "导出 " + name); return path; }
    }

    // 写得进去、可是会让服务端开不起来或者停掉的，要拦住
    int Dangers(string place)
    {
        int bad = 0;
        void Expect(bool good, string what) { lock (output) if (good) passed++; else { bad++; Console.WriteLine("不对：" + what); } }
        string folder = Path.Combine(root, "危险的表"), file = Path.Combine(folder, "表.xlsx");
        Directory.CreateDirectory(folder);
        Expect(Job("--导出", place, file, out _) == 0, "导出");
        (int Code, Reply Reply) Look(Action<Book> change)
        {
            var book = new Book(file);
            change(book);
            return (Job("--看差别", place, book.Save("改.xlsx"), out var reply), reply);
        }
        void Stops(string what, string expect, Action<Book> change)
        {
            var (code, reply) = Look(change);
            Expect(code == 1 && reply.Difference!.Errors.Any(e => e.Contains(expect)), $"{what} 要拦住并说「{expect}」，实际：{string.Join("；", reply.Difference?.Errors ?? [reply.Error])}");
            Expect(Job("--写入", place, Path.Combine(folder, "改.xlsx"), out _) == 2 && Same(place), what + " 不许写");
        }
        void Warns(string what, string expect, bool red, Action<Book> change)
        {
            var (code, reply) = Look(change);
            Expect(code == 0 && (reply.Difference!.Notes.Any(n => n.Contains(expect)) || reply.Difference.Changes.Any(c => c.Note.Contains(expect) && c.Danger == red)), $"{what} 要提醒「{expect}」，实际：{string.Join("；", reply.Difference?.Notes.Concat(reply.Difference.Errors).Concat(reply.Difference.Changes.Select(c => c.Note)) ?? [reply.Error])}");
        }
        void New(Book b, string name, params (string, string)[] more) => b.Add("怪物", "3", [("编号", ""), (StatTool.Tables.Inner, name), ("爆率文件", ""), .. more]);
        Stops("爆率文件指到没有的文件夹", "没有，服务端会开不起来", b => b.Set("怪物", "3", "爆率文件", "没有的文件夹\\某怪"));
        Stops("爆率文件里有星号", "不能做文件名", b => b.Set("怪物", "3", "爆率文件", "某*怪"));
        Stops("爆率文件往上指", "「..」", b => b.Set("怪物", "3", "爆率文件", "山里\\..\\..\\别处"));
        Stops("爆率文件用斜杠开头", "斜杠开头", b => b.Set("怪物", "3", "爆率文件", "\\某怪"));
        Stops("新怪名字带斜杠", "不能有", b => New(b, "冰/火王"));
        Stops("新怪名字带冒号", "不能有", b => New(b, "冰:火王"));
        Stops("新怪没有血", "生命要大于 0", b => New(b, "没血的怪", ("生命", "")));
        Stops("怪物生命 0", "生命要大于 0", b => b.Set("怪物", "3", "生命", "0"));
        Stops("怪物上下限填反", "填反", b => b.Set("怪物", "3", "攻击下限", "500"));
        Stops("攻击填满", "太大", b => { b.Set("怪物", "3", "攻击下限", "2147483647"); b.Set("怪物", "3", "攻击上限", "2147483647"); });
        Stops("物品防御填满", "太大", b => b.Set("物品", "2", "防御上限", "2147483647"));
        Stops("叠加数量 0", "叠加数量至少是 1", b => b.Set("物品", "10", "叠加数量", "0"));
        Stops("类型填没有的编号", "没有「99」这一项", b => b.Set("物品", "2", "类型", "99"));
        Stops("类型填编号", "没有「5」这一项", b => b.Set("物品", "2", "类型", "5"));
        Stops("性别填编号", "这一项", b => b.Set("物品", "2", "性别", "77"));
        Stops("职业填编号", "不能写编号", b => b.Set("物品", "2", "职业", "3"));
        Stops("绑定填编号", "不能写编号", b => b.Set("物品", "2", "绑定", "4"));
        Stops("新物品叫 GROUP", "当成组", b => b.Add("物品", "1", ("编号", ""), (StatTool.Tables.Inner, "Group礼包")));
        Stops("算式没有结果", "是算式", b => b.Set("物品", "2", "攻击上限", Xlsx.Unsolved));
        Warns("超过 1 亿", "超过 1 亿", true, b => b.Set("怪物", "3", "生命", "200000000"));
        Warns("敏捷是负数", "负数", true, b => b.Set("怪物", "3", "敏捷", "-3"));
        Warns("物品上下限填反", "填反", false, b => b.Set("物品", "2", "攻击下限", "50"));
        Warns("新的爆率文件", "新建一个空的", false, b => b.Set("怪物", "3", "爆率文件", "山里\\还没有的"));
        Warns("NewStats.ini 里写了的", "NewStats.ini 里给它写了 7", false, b => b.Set("物品", "9", "切割", "3"));
        Expect(Look(b => b.Set("怪物", "5", "经验", "9")).Reply.Difference!.Notes.Count == 0, "正常改动不啰嗦");
        Expect(Look(b => { b.Set("怪物", "3", "爆率文件", "山里\\带路径的怪"); New(b, "正常的新怪"); }) is (0, { Difference.Notes.Count: 0 }), "已经有的爆率文件、正常的新怪放行");
        Expect(Look(b => b.Set("物品", "8", "价格", "9")).Code == 0, "本来就填反的，这次没碰就不拦");

        // 数据库里已经有会出错的怪：体检要说中文，不能甩一堆英文
        Directory.Move(Path.Combine(place, "Envir", "Drops", "山里"), Path.Combine(place, "Envir", "Drops", "搬走了"));
        Expect(Job("--体检", place, Path.Combine(folder, "报告"), out var said) == 2 && !said.Crashed && said.Error.Contains("怪物 5 ") && said.Error.Contains("开不起来"), "爆率文件夹没了，体检说清楚：" + said.Error);
        Directory.Move(Path.Combine(place, "Envir", "Drops", "搬走了"), Path.Combine(place, "Envir", "Drops", "山里"));
        File.WriteAllText(Path.Combine(place, "Envir", "Drops", "野怪1.txt"), "#INSERT [没有.txt]\r\n1/2 没有这件东西\r\n");
        Expect(Job("--体检", place, Path.Combine(folder, "报告"), out said) == 0 && File.ReadAllText(Path.Combine(folder, "报告", Report.Page)) is var told && told.Contains("找不到 没有.txt") && told.Contains("没有这件东西"), "爆率文件里写错的行引擎跳过，体检照做，报告里说出来：" + said.Error);

        // M2 从别的地方启动、占着锁：写和退回都不行，看差别可以
        var good = new Book(file);
        good.Set("怪物", "3", "经验", "77");
        good.Set("升级经验", "5", "升到下一级要多少经验", "4321");
        string ready = good.Save("好.xlsx");
        using (ServerFolder.Hold(place))
        {
            Expect(Job("--写入", place, ready, out var held) == 2 && held.Error.Contains("正开着") && Same(place), "别处的 M2 开着也不写");
            Expect(Job("--看差别", place, ready, out _) == 0, "别处的 M2 开着能看差别");
        }
        Expect(Job("--写入", place, ready, out var wrote) == 0 && Store.Unfinished(place) == null, "放开以后能写：" + wrote.Error);
        // 写到一半断电：数据库换了，经验表还是旧的
        var last = Store.List(place)[0];
        string list = Path.Combine(last.Folder, "清单.json");
        File.WriteAllText(list, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(list), "\"State\": \"[^\"]*\"", "\"State\": \"正在写\""));
        Expect(Store.Unfinished(place) == null, "只差最后记一笔的算写完");
        File.WriteAllBytes(Path.Combine(place, "Configs", "ExpList.ini"), exp);
        Expect(Store.Unfinished(place)?.Folder == last.Folder, "写到一半的认得出");
        Expect(Job("--写入", place, ready, out var stopped) == 2 && stopped.Error.Contains("没写完"), "没写完的先退回再写");
        Expect(Job("--退回", place, last.Folder, out _) == 0 && Same(place) && Store.Unfinished(place) == null, "退回以后一个字节不差");
        Expect(ServerFolder.Elsewhere(place, place) == "" && ServerFolder.Elsewhere(Path.Combine(place, "Envir"), place) == "" && ServerFolder.Elsewhere(Path.Combine(place, "备份"), place).Contains("外面"), "打开的是别的服务端要说");
        return bad;
    }

    int Checkups(string place)
    {
        int bad = 0;
        void Expect(bool good, string what) { lock (output) if (good) passed++; else { bad++; Console.WriteLine("不对：" + what); } }
        string folder = Path.Combine(root, "报告");
        // 两遍一起跑，结果要一模一样，不然改完数值没法前后比
        var again = Task.Run(() => Self("--体检", place, folder + "二"));
        Expect(Self("--体检", place, folder) == 0 && again.Result == 0, "体检");
        string All(string where) => string.Join("\n", Xlsx.Read(Path.Combine(where, Report.Details)).SelectMany(p => p.Value.Select(r => p.Key + string.Join("|", r.OrderBy(c => c.Key).Select(c => c.Value)))));
        Expect(All(folder) == All(folder + "二"), "同一份数据体检两遍结果一样");
        Expect(Same(place), "体检不改服务端");
        var rows = Xlsx.Read(Path.Combine(folder, Report.Details))["毛病和建议"].Skip(1).Select(r => string.Join("|", Enumerable.Range(0, 8).Select(i => r.GetValueOrDefault(i) ?? ""))).ToList();
        void Finds(string kind, string who) => Expect(rows.Any(r => r.StartsWith(kind + "|" + who)), $"体检要挑出 {kind} {who}，挑到的是：{string.Join(" / ", rows.Where(r => r.StartsWith(kind)).Select(r => r.Split('|')[1]))}");
        Finds(Checkup.Stuck, "铁疙瘩"); Finds(Checkup.Free, "送财童子"); Finds(Checkup.Fierce, "一刀客"); Finds(Checkup.Jump, "神威剑"); Finds(Checkup.Price, "贱卖剑"); Finds(Checkup.Slow, "20"); Finds(Checkup.Loop, "亏本店老板"); Finds(Checkup.Swapped, "写反的甲");
        Expect(rows.Count(r => r.StartsWith(Checkup.Stuck) || r.StartsWith(Checkup.Free) || r.StartsWith(Checkup.Fierce)) == 3, "没毛病的野怪一只都不冤枉：" + string.Join(" / ", rows.Select(r => string.Join(" ", r.Split('|').Take(2)))));
        string[] tame = rows.First(r => r.StartsWith(Checkup.Fierce)).Split('|');
        Expect(int.TryParse(tame[7].Split(" / ")[^1], out int softer) && softer is > 5 and < 100, "太凶的怪要给出扛得住的攻击，给的是：" + string.Join("|", tame));
        Expect(!rows.Any(r => r.Contains("没地方刷")), "不刷的怪不管");
        string page = File.ReadAllText(Path.Combine(folder, Report.Page));
        Expect(page.Contains("神威剑") && page.Contains("升一级要多久") && !page.Contains("NaN") && !page.Contains("∞"), "报告写得出来");
        Expect(!page.Contains("藏起来的戒指"), "GM 商店的东西不算拿得到");
        return bad;
    }

    void ExpFiles()
    {
        var levels = Enumerable.Range(1, 500).Select(i => (long)i * 10).ToList();
        string With(string text, params (int, long)[] changed) => Encoding.UTF8.GetString(ExpFile.With(Encoding.UTF8.GetBytes(text), levels, changed.ToDictionary(c => c.Item1, c => c.Item2)));
        Check(With("", (3, 5)) == "[Exp]\r\nLevel3=5\r\nLevel4=40\r\n", "没有经验表时新写一份");
        Check(With("\uFEFF;注释\n[Exp]\nLevel1=10 \nLevel2=20\n[X]\nLevel2=9", (2, 7)) == "\uFEFF;注释\n[Exp]\nLevel1=10 \nLevel2=7\nLevel3=30\n[X]\nLevel2=9", "保留换行、注释和别的段");
        Check(With("[Exp]\r\nLevel1=10\r\nLevel2=20\r\nLevel1=99", (1, 8)) == "[Exp]\r\nLevel1=8\r\nLevel2=20\r\nLevel1=99", "写了两遍的，改引擎认的第一个");
        Check(With("[Exp]\r\nLevel500=5000", (500, 1)) == "[Exp]\r\nLevel500=1", "最后一级后面不用补");
    }

    string Copy(string name) { string to = Path.Combine(root, name); foreach (string f in Directory.EnumerateFiles(server, "*", SearchOption.AllDirectories)) { string t = Path.Combine(to, Path.GetRelativePath(server, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t); } return to; }
    bool Same(string folder) => File.ReadAllBytes(Path.Combine(folder, "Server.MirDB")).AsSpan().SequenceEqual(database) && File.ReadAllBytes(Path.Combine(folder, "Configs", "ExpList.ini")).AsSpan().SequenceEqual(exp);
}
finally { Directory.Delete(root, true); }

if (args is ["--核对", var pack])
{
    // 拿一个真的服务端副本试：原样导出导回，再随便改几百格写进去、退回来
    pack = ServerFolder.Find(pack);
    string temp = Path.Combine(Path.GetTempPath(), "数值表核对_" + Guid.NewGuid().ToString("N")), copy = Path.Combine(temp, "副本"), file = Path.Combine(temp, "表.xlsx");
    foreach (string folder in new[] { "Configs", "Localization" }) CopyFolder(Path.Combine(pack, folder), Path.Combine(copy, folder));
    File.Copy(Path.Combine(pack, "Server.MirDB"), Path.Combine(copy, "Server.MirDB"));
    byte[] first = File.ReadAllBytes(Path.Combine(copy, "Server.MirDB"));
    Check(Job("--导出", copy, file, out var made) == 0 && Job("--看差别", copy, file, out var same) == 0 && same.Difference!.Changes.Count == 0, "真服务端原样导回没有差别");
    Console.WriteLine(made.Message);
    for (int round = 1; round <= 3; round++)
    {
        var book = new Book(file);
        int cells = book.Shake(new Random(round), 500);
        string changed = Path.Combine(temp, "改.xlsx");
        book.SaveTo(changed);
        Check(Job("--写入", copy, changed, out var reply) == 0 && reply.Difference!.Changes.Count == cells, $"第 {round} 轮随机改 {cells} 格：{reply.Error}{reply.Message}");
        Check(Job("--看差别", copy, changed, out var left) == 0 && left.Difference!.Changes.Count == 0, $"第 {round} 轮读回来都对");
        Check(Job("--退回", copy, Store.List(copy)[0].Folder, out _) == 0 && File.ReadAllBytes(Path.Combine(copy, "Server.MirDB")).AsSpan().SequenceEqual(first), $"第 {round} 轮退回一个字节不差");
    }
    Directory.Delete(temp, true);
}
Console.WriteLine($"通过 {passed}，不对 {failed}");
return failed == 0 ? 0 : 1;

static void CopyFolder(string from, string to)
{
    foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) { string target = Path.Combine(to, Path.GetRelativePath(from, file)); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target); }
}

static Process Child(string[] arguments)
{
    var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
    if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(typeof(Samples).Assembly.Location);
    foreach (string argument in arguments) start.ArgumentList.Add(argument);
    return Process.Start(start)!;
}

static int Self(params string[] arguments)
{
    using var process = Child(arguments);
    string said = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (arguments[0] == "打" || process.ExitCode is not (0 or 1 or 2)) Console.Write(said);
    return process.ExitCode;
}

static string Dump(string folder)
{
    using var process = Child(["全表", folder]);
    string said = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return said;
}

static string Everything(string folder)
{
    EngineHost.Start(folder);
    return string.Join("\n", StatTool.Tables.All().SelectMany(t => t.Rows().SelectMany(row => t.Fields.Select(f => $"{t.Name} {t.Key(row)} {f.Title}={f.Get(row).Replace("\n", "\\n")}"))));
}

static int Job(string job, string folder, string other, out Reply reply)
{
    string answer = Path.Combine(Path.GetTempPath(), $"数值表测试_{Guid.NewGuid():N}.json");
    int code = Self(job, folder, other, "--结果", answer);
    reply = Jobs.Read(answer);
    File.Delete(answer);
    return code;
}
