// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text.Json;
using PatchConverter;

namespace UiEditor;

public sealed record BuiltInPart(string Key, string Caption, Rectangle Bounds, string Library, int[] Images,
    bool Button, string? Lock, string? PictureLock, bool Visible, string Parent = "窗口")
{
    public bool IsWindow => Key == "窗口";
    public bool IsCell => Key.StartsWith("Grid[") || Key.StartsWith("QuestGrid[");
    public bool Movable => !IsWindow && Lock == null;
    public bool HasPicture => Images.Length != 0;
    public bool CanChangeImage => HasPicture && Lock == null && PictureLock == null;
    public string ImageValue => !HasPicture ? "" : Library + "," + string.Join(",", Images);

    public int PictureIndex(int frame) => !HasPicture ? -1 : Images[frame >= 0 && frame < Images.Length ? frame : 0];
}

/// <summary>可编辑字段和窗口状态以客户端导出的内置排列为准。图片画布和可点击范围分别处理。</summary>
public sealed record BuiltInPanel(string Key, string Title, PictureGroup Group)
{
    public static IReadOnlyList<BuiltInPanel> All { get; } =
    [
        new("MainDialog", "主界面底栏", PictureGroup.Bottom),
        new(BagLayouts.File, "背包", PictureGroup.Bag),
        new("ChatDialog", "聊天框", PictureGroup.Chat),
        new("ChatControlBar", "聊天频道条", PictureGroup.Chat),
        new("ChatOptionDialog", "聊天设置", PictureGroup.Chat),
        new("MiniMapDialog", "小地图", PictureGroup.MiniMap)
    ];

    public string FileName => Key + ".txt";
    public override string ToString() => Title;
    public IReadOnlyList<string> States => Key == BagLayouts.File
        ? [.. Enum.GetValues<BagLayoutKind>().Select(BagLayouts.State), BagLayouts.QuestState]
        : PanelLayouts.States(Key);

    public IReadOnlyList<BuiltInPart> Defaults(string state, bool secondPage = false, bool patchPaged = false)
    {
        if (!States.Contains(state)) throw new UserException($"请先选择「{Title}」的状态");
        var parts = new List<BuiltInPart>();
        void Part(string key, string caption, int x, int y, int w, int h, string lib = "", int[]? images = null,
            bool button = false, bool visible = true, string? reason = null, string parent = "窗口")
        {
            bool bag = Key == BagLayouts.File;
            string? locked = reason ?? (bag ? null : PanelLayouts.LockedReason(Key, key));
            bool codeImage = bag
                ? key is "ItemButton" or "ItemButton2" or "QuestButton" or "DelItemButton" or "WeightBar"
                : PanelLayouts.CodeImage(Key, key);
            parts.Add(new(key, caption, new(x, y, w, h), lib, images ?? [], button, locked,
                codeImage ? "图号随游戏状态切换，只能改位置和大小" : null, visible, parent));
        }

        const string p = "Prguse", title = "Title", p2 = "Prguse2";
        void Button(string key, string caption, int x, int y, int w, int h, int index, string lib = p) =>
            Part(key, caption, x, y, w, h, lib, [index, index + 1, index + 2], true);
        void Frame(int w, int h, int index, string lib = p) =>
            Part("窗口", "窗口底图", 0, 0, w, h, lib, [index]);

        switch (Key)
        {
            case "MainDialog":
                bool wide = state == "宽屏";
                Frame(1024, 150, wide ? 2 : 1);
                Part("LeftCap", "左饰条", -67, 54, 65, 95, p, [12], visible: wide);
                Part("RightCap", "右饰条", 1024, 46, 69, 104, p, [13], visible: wide);
                Part("HealthOrb", "血量和魔法", 0, 30, 101, 80, p, [4]);
                Part("HealthLabel", "生命", 0, 57, 90, 15, parent: "HealthOrb");
                Part("ManaLabel", "魔法", 0, 72, 90, 15, parent: "HealthOrb");
                Part("TopLabel", "上方数值", 9, 50, 85, 30, visible: false, parent: "HealthOrb");
                Part("BottomLabel", "下方数值", 9, 80, 85, 30, visible: false, parent: "HealthOrb");
                Part("ExperienceBar", "经验条", 9, 143, 1004, 7, p, [8]);
                Part("ExperienceLabel", "经验值", 9, 143, 1004, 7, visible: false);
                Part("WeightBar", "负重条", 919, 103, 74, 12, p, [76]);
                Button("CharacterButton", "人物", 905, 76, 20, 20, 1900);
                Button("InventoryButton", "背包", 928, 76, 20, 20, 1903);
                Button("SkillButton", "技能", 951, 76, 20, 20, 1906);
                Button("QuestButton", "任务", 974, 76, 20, 20, 1909);
                Button("OptionButton", "设置", 997, 76, 20, 20, 1912);
                Button("GameShopButton", "商城", 919, 35, 38, 38, 826);
                Button("MenuButton", "系统菜单", 969, 35, 38, 38, 1960);
                Part("LevelLabel", "等级", 5, 108, 42, 14);
                Part("CharacterName", "角色名", 6, 120, 90, 16);
                Part("GoldLabel", "金币", 919, 119, 99, 13);
                Part("WeightLabel", "负重", 919, 101, 40, 14);
                Part("SpaceLabel", "空格", 994, 101, 26, 14);
                break;
            case "ChatDialog":
                int step = state switch { "四行" => 0, "七行" => 1, _ => 2 };
                int down = step * 48;
                Frame(629, 67 + down, 2221 + step * 3);
                Part("CountBar", "滚动槽", 622, 16, 2, step == 2 ? 116 : 21 + down, p, [2012 + step]);
                Part("PositionBar", "滚动滑块", 619, 16, 7, 14, p, [2015, 2016, 2017], true);
                Button("HomeButton", "第一行", 618, 1, 9, 8, 2018);
                Button("UpButton", "上一行", 618, 9, 9, 6, 2021);
                Button("DownButton", "下一行", 618, 39 + down, 9, 6, 2024);
                Button("EndButton", "最后一行", 618, 45 + down, 9, 8, 2027);
                Part("ChatTextBox", "输入框", 1, 54 + down, 627, 13);
                break;
            case "ChatControlBar":
                Frame(629, 15, 2034);
                Button("NormalButton", "普通", 12, 1, 21, 13, 2036);
                Button("ShoutButton", "喊话", 34, 1, 21, 13, 2039);
                Button("WhisperButton", "私聊", 56, 1, 21, 13, 2042);
                Button("LoverButton", "夫妻", 78, 1, 21, 13, 2045);
                Button("GroupButton", "组队", 122, 1, 21, 13, 2051);
                Button("GuildButton", "行会", 144, 1, 21, 13, 2054);
                Button("TradeButton", "交易", 166, 1, 21, 13, 2004);
                Button("ReportButton", "举报", 552, 1, 21, 13, 2063);
                Button("SizeButton", "切换高度", 574, 1, 21, 13, 2057);
                Button("SettingsButton", "聊天设置", 596, 1, 21, 13, 2060);
                break;
            case "ChatOptionDialog":
                bool filter = state == "过滤";
                Frame(222, 180, filter ? 466 : 467, title);
                Part("FilterTabButton", "过滤页签", 8, 8, 68, 21, title, filter ? [463, 463, 462] : [462, 462, 463], true);
                Part("ChatTabButton", "背景页签", 78, 8, 68, 21, title, filter ? [464, 464, 465] : [465, 465, 464], true);
                Button("CloseButton", "关闭", 198, 3, 21, 21, 360, p2);
                void Filter(string key, string caption, int x, int y, int index) =>
                    Part(key, caption, x, y, 13, 13, p, [index], true, filter);
                Part("AllButton", "全部", 74, 47, 12, 11, p, [2087], true, filter);
                Filter("GeneralButton", "普通", 40, 69, 2071);
                Filter("WhisperButton", "私聊", 40, 92, 2075);
                Filter("ShoutButton", "喊话", 40, 115, 2073);
                Filter("SystemButton", "系统", 40, 138, 2085);
                Filter("LoverButton", "夫妻", 135, 69, 2077);
                Filter("GroupButton", "组队", 135, 115, 2081);
                Filter("GuildButton", "行会", 135, 138, 2083);
                Part("TransparencyOffButton", "不透明", 45, 90, 60, 25, title, [471, 472, 470], true, !filter);
                Part("TransparencyOnButton", "透明", 115, 90, 60, 25, title, [474, 475, 473], true, !filter);
                break;
            case "MiniMapDialog":
                int y = state == "展开" ? 131 : 22;
                Frame(126, y + 23, state == "展开" ? 2090 : 2091);
                Part("MapNameLabel", "地图名", 2, 2, 120, 18);
                Part("LocationLabel", "坐标", 46, y, 56, 18);
                Part("LightSetting", "光照", 102, y, 20, 20, p, [2093]);
                Button("ToggleButton", "展开或收起", 109, 3, 15, 15, 2102);
                Button("BigMapButton", "大地图", 25, y, 20, 20, 2096);
                Button("MailButton", "邮件", 4, y, 20, 20, 2099);
                Part("NewMail", "新邮件提示", 5, y + 1, 18, 18, p, [544]);
                break;
            case BagLayouts.File:
                bool quest = state == BagLayouts.QuestState;
                var layout = quest ? BagLayoutKind.TwoPages : Enum.GetValues<BagLayoutKind>().Single(x => BagLayouts.State(x) == state);
                bool paged = layout == BagLayoutKind.TwoPages || layout == BagLayoutKind.Patch && patchPaged;
                var shape = BagLayouts.Shape(paged ? BagLayoutKind.TwoPages : layout);
                int right = shape.ExtraWidth, bottom = shape.ExtraHeight;
                if (paged) Frame(313, 235, 196, title);
                else if (layout == BagLayoutKind.Patch) Frame(shape.Size.Width, shape.Size.Height, 196, title);
                else Frame(shape.Size.Width, shape.Size.Height, (int)layout, "单页");
                Part("ItemButton", "物品一", 6, 7, 68, 21, title, [quest || secondPage && paged ? 737 : 197], true);
                Part("ItemButton2", "物品二", 76, 7, 68, 21, title, [secondPage && !quest ? 168 : 738], true, paged);
                Part("QuestButton", "任务", paged ? 146 : 76, 7, 68, 21, title, [quest ? 198 : 739], true);
                Button("CloseButton", "关闭", 289 + right, 3, 21, 21, 360, p2);
                Part("AddButton", "扩充背包", 235 + right, 5, 48, 25, title, [483, 484, 485], true, !quest && (!paged || secondPage));
                Part("DelItemButton", "删除物品", 291 + right, 212 + bottom, 13, 15, p2, [366, 367, 368], true);
                Part("WeightBar", "负重条", 182 + right, 217 + bottom, 81, 6, p, [24]);
                Part("GoldLabel", "金币", 40, 212 + bottom, 111, 14);
                Part("WeightLabel", "空格", 268 + right, 212 + bottom, 26, 14);
                Part("_sortButton", "整理", 151 + right, 210 + bottom, 29, 17, visible: !quest);
                Part("_layoutButton", "排列", 219 + right, 9, 15, 17);
                for (int i = 0; i < (quest ? 40 : BagLayouts.Cells); i++)
                {
                    var cell = shape.Cell(paged ? i % 40 : i);
                    string name = quest ? "QuestGrid" : "Grid";
                    Part($"{name}[{i}]", $"第 {i + 1} 格", cell.X, cell.Y, 36, 32, visible: quest || !paged || (i >= 40) == secondPage);
                }
                if (paged && !quest)
                    for (int i = 0; i < 10; i++)
                        Part($"LockBar[{i}]", $"锁条 {i + 1}", 9 + i % 2 * 148, 37 + i / 2 * 33, 147, 32, p2, [307], visible: secondPage);
                break;
        }
        return parts;
    }
}

/// <summary>窗口数据只用于核对、取坐标。旧清单不能解锁控件，也不能在布局中新增字段。</summary>
public sealed class PanelReference
{
    public sealed record Entry(string Type, string Parent, Rectangle Bounds, string Dynamic);
    private readonly Dictionary<(string, string), Entry> _entries = [];
    public Entry? Find(string panel, string key) => _entries.GetValueOrDefault((panel, key));

    public static PanelReference Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var json = JsonDocument.Parse(stream);
            var result = new PanelReference();
            foreach (var window in json.RootElement.GetProperty("窗口").EnumerateArray())
            {
                var key = Text(window, "类");
                if (!BuiltInPanel.All.Any(p => p.Key == key)) continue;
                var items = window.GetProperty("控件").EnumerateArray().ToArray();
                var names = new Dictionary<int, string>();
                foreach (var item in items) names[Number(item, "id")] = Name(item);
                foreach (var item in items)
                {
                    var parent = names.GetValueOrDefault(Number(item, "父id"), Text(item, "父控件"));
                    result._entries.TryAdd((key, Name(item)), new(Text(item, "类型"), parent,
                        new(Number(item, "X"), Number(item, "Y"), Number(item, "宽"), Number(item, "高")),
                        Text(item, "代码会改它的")));
                }
            }
            if (result._entries.Count == 0) throw new UserException("清单里没找到已接入的窗口");
            return result;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new UserException($"读不出 {Path.GetFileName(path)} 的窗口清单，{e.Message}");
        }

        static string Text(JsonElement item, string name) => item.TryGetProperty(name, out var v) ? v.ToString() : "";
        static int Number(JsonElement item, string name) => int.TryParse(Text(item, name), out int n) ? n : 0;
        static string Name(JsonElement item) => Text(item, "控件") is "（窗口本身）" ? "窗口" : Text(item, "控件");
    }
}
