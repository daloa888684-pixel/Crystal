using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class RepairScrollTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        const string tip = "Repairs equipped weapons durability to maximum.";
        string version = ImportSamples.Version(Path.Combine(work, "卷轴版本"));
        string db = Path.Combine(version, "Mud2", "DB"), table = Path.Combine(db, "StdItems.csv");
        File.Move(Path.Combine(db, "StdItems.DB"), Path.Combine(db, "原样例.bak"));
        File.WriteAllLines(table,
        [
            "Idx,Name,StdMode,Shape,ToolTip",
            "1,外来卷,3,1,将装备中的武器耐久修满。",
            "2,完好油,3,10,修满武器耐久。",
            "3,普通油,3,9,修复武器，损失部分耐久上限",
            "4,误作油的药,0,1,修满武器耐久。",
            "5,不明卷,3,9," + tip,
            "6,普通回城,3,3,回城",
            "7,另一张卷,3,2,修复武器耐久。",
            "8,旧同名,3,1,",
            "9,无关卷,3,1,不能修满武器耐久。",
            "10,外来同名,3,10,修满武器耐久。",
            "11,中文底板,3,1,把装备中武器的持久修复到最大。",
            "12,带补充说明,3,9,修满武器耐久，不会降低耐久上限。",
            "13,否定说明,3,1,本卷无法修复武器，使用后回城。"
        ], Samples.Gbk);
        string server = ImportSamples.Server(Path.Combine(work, "卷轴底板")), path = Path.Combine(server, "Server.MirDB");
        string old = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = server;
            var world = Envir.Main;
            world.MagicInfoList.Clear();
            if (!world.LoadDB()) throw new InvalidDataException("样例底板读取失败");
            void Add(int id, string name, string text) => world.ItemInfoList.Add(new ItemInfo
            {
                Name = name, Type = ItemType.Scroll, Index = id, ToolTip = text
            });
            Add(707, "战神油[707]", tip);
            Add(708, "战神油[708]", tip);
            Add(709, "旧同名", tip);
            Add(710, "外来同名", "");
            world.ItemIndex = 710;
            world.SaveDB();
        }
        finally { Environment.CurrentDirectory = old; }
        var original = File.ReadAllBytes(path);
        var lines = File.ReadAllBytes(table);

        foreach (var (id, name, other) in new[] { (707, "WarGodOil", "[H]WarGodOil"), (708, "[H]WarGodOil", "WarGodOil") })
        {
            void CheckEnglish(string what, string internalName, int shape, string description, bool duplicate, int expected)
            {
                var item = new ItemInfo { Index = id, Name = internalName, Type = ItemType.Scroll, Shape = (short)shape, ToolTip = description };
                var data = new List<ItemInfo> { item };
                if (duplicate) data.Add(new ItemInfo { Index = 808, Name = internalName.ToLowerInvariant().Insert(2, " ") });
                var messages = new List<string>();
                RepairScrollChecks.Check(data, (_, message) => messages.Add(message));
                check($"英文底板 {id} {what}", item.Shape == expected && messages.Count == 1 &&
                    messages[0].Contains(expected == 5 ? "改为用途 5" : "保留原值"), string.Join("、", messages));
            }
            CheckEnglish("原始卷轴", name, 0, tip, false, 5);
            CheckEnglish("编号对调", other, 0, tip, false, 0);
            CheckEnglish("内部名重复", name, 0, tip, true, 0);
            CheckEnglish("说明不符", name, 0, "修满武器", false, 0);
            CheckEnglish("用途已改", name, 4, tip, false, 4);
        }

        foreach (bool adopt in new[] { false, true })
        {
            string output = Path.Combine(work, adopt ? "改用来表" : "保留底板");
            var result = Importer.Run(new()
            {
                Version = version, Server = server, Output = output, Trial = true, UseGom = adopt ? ["物品"] : []
            });
            ImportReport.Write(result);
            var notes = result.Remarks.Where(m => m.Kind == "卷轴用途").ToList();
            void Verify(string label, bool valid) => check((adopt ? "采用" : "保留") + "卷轴：" + label, valid, "");
            ItemInfo Item(string name) => Envir.Main.ItemInfoList.Single(i => i.Name == name);
            bool Warn(string name, string location, int shape) => notes.Count(m => m.Name == name &&
                m.Text.Contains(location) && m.Text.Contains($"用途 {shape}")) == 1;

            foreach (int id in new[] { 707, 708 })
            {
                string name = $"战神油[{id}]";
                Verify($"旧库 {id} 修满并注明原值", Item(name).Shape == 5 && Warn(name, "Server.MirDB", 0) &&
                    notes.Any(m => m.Name == name && m.Text.Contains($"编号 {id} ") && m.Text.Contains("用途 5")));
            }
            Verify("自定义底板冲突只提示", Item("旧同名").Shape == 0 && Item("旧同名").ToolTip == tip &&
                Warn("旧同名", "Server.MirDB", 0));
            Verify("说明与地牢逃脱冲突，保留定位", Warn("外来卷", "StdItems.csv 第 2 行", 0) &&
                Item("外来卷").Shape == 0 && Item("外来卷").ToolTip.Contains("修满"));
            Verify("普通修理不能代替修满", Warn("不明卷", "StdItems.csv 第 6 行", 4) && Item("不明卷").Shape == 4);
            Verify("普通修理说明与随机传送冲突", Warn("另一张卷", "StdItems.csv 第 8 行", 2));
            Verify("同名套用底板用途后复核", adopt
                ? Warn("外来同名", "StdItems.csv 第 11 行", 0) && Item("外来同名").ToolTip.Contains("修满")
                : notes.All(m => m.Name != "外来同名") && string.IsNullOrEmpty(Item("外来同名").ToolTip));
            Verify("底板中文说明和肯定句", Warn("中文底板", "StdItems.csv 第 12 行", 0) &&
                Warn("带补充说明", "StdItems.csv 第 13 行", 4) && notes.All(m => m.Name != "否定说明"));
            Verify("不误报", notes.All(m => m.Name is not ("普通油" or "完好油" or "普通回城" or "误作油的药" or "无关卷")) &&
                Item("普通油").Shape == 4 && Item("完好油").Shape == 5 && Item("普通回城").Shape == 1);
            Verify("没有把纠正用途误报成文件差异", result.Warnings.All(s => !s.Contains("和原文件差")));
            Verify("原库与来表不变", original.SequenceEqual(File.ReadAllBytes(path)) && lines.SequenceEqual(File.ReadAllBytes(table)));
            string csv = File.ReadAllText(Path.Combine(output, "明细", "没搬进来的和要看一眼的.csv"));
            Verify("明细可按行号和物品编号查", csv.Contains("卷轴用途") && csv.Contains("StdItems.csv 第 2 行") &&
                csv.Contains("物品编号 707 ") && csv.Contains("物品编号 708 "));
        }
    }
}
