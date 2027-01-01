using System.Drawing;

/// <summary>只标记客户端自带的控件。脚本图片、道具和角色外观不参加界面换图。</summary>
public enum InterfacePanel
{
    None, Bottom, Bag, Character, Npc, NpcOptions,
    Chat, MiniMap, Skills, Shop, Storage, Login, Selection,
    Group, Guild, Trade, Recycle, AutoPlay, GameShop, Ranking, Mail, Stall
}

/// <summary>一张 PNG 的编号及完整画布大小，包括透明边。空号永不挪作别用。</summary>
public readonly record struct InterfaceImageId(int Number, Size Canvas);

public static partial class InterfaceImageIds
{
    private static readonly Dictionary<(InterfacePanel Panel, string Library, int Index, bool Alternate, int Slot), InterfaceImageId> Images = new();

    public static IEnumerable<InterfaceImageId> All => Images.Values.Concat(CombatImages.All);

    public static InterfaceImageId Find(InterfacePanel panel, string library, int index,
        bool pressed = false, bool hovered = false, int slot = 0)
    {
        // 滑块的悬停与按下、仓库页签的平常与悬停共用原图，PNG 各自留号。
        bool alternate = panel is (InterfacePanel.Npc or InterfacePanel.Shop or InterfacePanel.GameShop or InterfacePanel.Ranking) &&
                library == "Prguse2" && index == 206 && pressed ||
            panel == InterfacePanel.Guild && slot == 1 && library == "Prguse2" && index == 206 && pressed ||
            panel == InterfacePanel.Storage && library == "Title" && index is (743 or 745) && hovered;
        // 空位按位置区分，有人时按职业和选中状态显示。
        if (panel == InterfacePanel.Selection && library == "Title") slot = 0;
        return Images.GetValueOrDefault((panel, library, index, alternate, slot));
    }

    public static InterfaceImageId SinglePage(BagLayoutKind layout) =>
        Find(InterfacePanel.Bag, "单页", (int)layout);

    static InterfaceImageIds()
    {
        const string p = "Prguse", p2 = "Prguse2", title = "Title", ui = "UI_32bit", chr = "ChrSel";
        InterfacePanel panel = InterfacePanel.Bottom;
        void Add(int number, int width, int height, string library, int source, int frames = 1, bool alternate = false, int slot = 0)
        {
            for (int i = 0; i < frames; i++)
                Images.Add((panel, library, source + i, alternate, slot), new(number + i, new Size(width, height)));
        }

        Add(30000, 1024, 152, p, 1);
        for (int i = 0; i < 5; i++)
            Add(30001 + 4 * i, 20, 20, p, 1900 + 3 * i, 3);
        Add(30021, 40, 38, p, 826, 3);
        Add(30025, 40, 40, p, 1960, 3);
        Add(30601, 1024, 152, p, 2);
        Add(30602, 68, 96, p, 12);
        Add(30603, 72, 104, p, 13);
        Add(30604, 104, 80, p, 4);
        Add(30605, 104, 80, p, 6);
        Add(30606, 1004, 8, p, 8);
        Add(30607, 76, 12, p, 76);
        Add(30608, 76, 12, ui, 473);
        Add(30609, 76, 12, ui, 472);

        panel = InterfacePanel.Bag;
        Add(31000, 316, 236, title, 196);
        Add(31001, 72, 24, title, 737);
        Add(31005, 72, 24, title, 738);
        Add(31008, 72, 24, title, 169);
        Add(31009, 72, 24, title, 739);
        Add(31013, 48, 25, title, 483, 3);
        Add(31017, 24, 21, p2, 360, 3);
        Add(31021, 16, 15, p2, 366, 3);
        Add(31601, 72, 24, title, 197);
        Add(31602, 72, 24, title, 168);
        Add(31604, 72, 24, title, 198);
        Add(31605, 84, 6, p, 24);
        Add(31606, 84, 6, ui, 471);
        Add(31607, 84, 6, ui, 470);
        Add(31608, 148, 32, p2, 307);
        foreach (var layout in new[] { BagLayoutKind.Tall, BagLayoutKind.Square, BagLayoutKind.Wide })
            Images.Add((panel, "单页", (int)layout, false, 0), new(31608 + (int)layout, BagLayouts.Shape(layout).Size));
        // 格子动画每一帧的画布不同。
        Size[] frames = [new(8, 7), new(16, 15), new(24, 22), new(28, 28), new(32, 30),
            new(24, 25), new(24, 21), new(16, 15), new(8, 7)];
        for (int i = 0; i < frames.Length; i++)
            Add(31612 + i, frames[i].Width, frames[i].Height, p, 410 + i);

        RegisterCommunityImages();

        panel = InterfacePanel.Character;
        Add(32000, 264, 380, title, 504);
        for (int i = 0; i < 4; i++)
            Add(32003 + 4 * i, 64, 20, title, 500 + i);
        Add(32017, 24, 21, p2, 360, 3);
        Add(32601, 248, 284, p, 340, 2);
        Add(32603, 248, 284, title, 506, 3);
        Add(32606, 32, 32, p, 100, 3);

        panel = InterfacePanel.Npc;
        Add(33000, 440, 224, p, 384);
        Add(33001, 12, 12, p2, 197, 3);
        Add(33005, 12, 12, p2, 207, 3);
        Add(33009, 12, 18, p2, 205, 2);
        Add(33011, 12, 18, p2, 206, alternate: true);
        Add(33013, 24, 21, p2, 360, 3);
        Add(33017, 24, 21, p2, 257, 3);
        Add(33021, 96, 25, title, 530);
        Add(33022, 96, 25, title, 284);
        Add(33023, 96, 25, title, 286);
        Add(33601, 440, 224, p, 385);
        Add(33602, 440, 224, p, 995);
        Add(33610, 96, 25, title, 531, 9);

        panel = InterfacePanel.NpcOptions;
        Add(33025, 252, 33, title, 841, 3);
        Add(33029, 12, 12, p2, 197, 3);
        Add(33033, 12, 12, p2, 207, 3);
        Add(33603, 439, 47, title, 836);
        Add(33604, 438, 43, title, 838);
        Add(33605, 438, 40, title, 839);
        Add(33606, 438, 44, title, 840);
        Add(33607, 438, 32, title, 837);

        panel = InterfacePanel.Chat;
        Add(34000, 632, 68, p, 2221);
        Add(34001, 12, 8, p, 2018, 3);
        Add(34005, 12, 6, p, 2021, 3);
        Add(34009, 12, 6, p, 2024, 3);
        Add(34013, 12, 8, p, 2027, 3);
        Add(34017, 8, 14, p, 2015, 3);
        Add(34021, 24, 13, p, 2036, 3);
        Add(34025, 24, 13, p, 2039, 3);
        Add(34029, 24, 13, p, 2042, 3);
        Add(34033, 24, 13, p, 2045, 3);
        Add(34041, 24, 13, p, 2051, 3);
        Add(34045, 24, 13, p, 2054, 3);
        Add(34049, 24, 13, p, 2004, 3);
        Add(34053, 24, 13, p, 2063, 3);
        Add(34057, 24, 13, p, 2057, 3);
        Add(34061, 24, 13, p, 2060, 3);
        Add(34065, 72, 24, title, 463);
        Add(34067, 72, 24, title, 462);
        Add(34069, 72, 24, title, 464);
        Add(34071, 72, 24, title, 465);
        Add(34073, 24, 21, p2, 360, 3);
        Add(34077, 60, 25, title, 471, 2);
        Add(34079, 60, 25, title, 470);
        Add(34081, 60, 25, title, 474, 2);
        Add(34083, 60, 25, title, 473);
        Add(34085, 16, 12, p, 2087);
        Add(34089, 16, 13, p, 2071);
        Add(34093, 16, 13, p, 2075);
        Add(34097, 16, 13, p, 2073);
        Add(34101, 16, 13, p, 2085);
        Add(34105, 16, 13, p, 2077);
        Add(34113, 16, 13, p, 2081);
        Add(34117, 16, 13, p, 2083);
        Add(34601, 632, 68, p, 2220);
        Add(34602, 632, 116, p, 2224);
        Add(34603, 632, 116, p, 2223);
        Add(34604, 632, 164, p, 2227);
        Add(34605, 632, 164, p, 2226);
        Add(34606, 408, 67, p, 2201);
        Add(34607, 408, 67, p, 2200);
        Add(34608, 408, 115, p, 2204);
        Add(34609, 408, 115, p, 2203);
        Add(34610, 408, 163, p, 2207);
        Add(34611, 408, 163, p, 2206);
        Add(34612, 4, 21, p, 2012);
        Add(34613, 4, 69, p, 2013);
        Add(34614, 4, 116, p, 2014);
        Add(34615, 632, 16, p, 2034);
        Add(34616, 408, 16, p, 2035);
        Add(34617, 224, 180, title, 466, 2);
        Add(34621, 16, 13, p, 2086);
        Add(34622, 16, 13, p, 2070);
        Add(34623, 16, 13, p, 2074);
        Add(34624, 16, 13, p, 2072);
        Add(34625, 16, 13, p, 2084);
        Add(34626, 16, 13, p, 2076);
        Add(34628, 16, 13, p, 2080);
        Add(34629, 16, 13, p, 2082);

        panel = InterfacePanel.MiniMap;
        Add(35000, 128, 154, p, 2090);
        Add(35001, 20, 20, p, 2099, 3);
        Add(35005, 20, 20, p, 2096, 3);
        Add(35009, 16, 15, p, 2102, 3);
        Add(35601, 128, 45, p, 2091);
        Add(35602, 20, 18, p, 544);
        Add(35603, 20, 20, p, 2093);
        Add(35604, 20, 20, p, 2095);
        Add(35605, 20, 20, p, 2094);
        Add(35606, 20, 20, p, 2092);

        panel = InterfacePanel.Skills;
        Add(36000, 216, 28, p, 2190);
        Add(36001, 16, 28, p, 2247);
        Add(36005, 16, 14, p, 398);
        Add(36007, 16, 14, p, 399);
        Add(36009, 16, 14, p, 396);
        Add(36011, 16, 14, p, 397);
        Add(36013, 76, 25, title, 287, 3);
        Add(36017, 60, 25, title, 156, 3);
        for (int i = 0; i < 16; i++)
            Add(36021 + 4 * i, 32, 32, p, 1656, 3, slot: i);
        Add(36601, 204, 28, p, 2193);
        Add(36602, 24, 9, title, 516);
        Add(36603, 24, 11, title, 517);
        Add(36604, 380, 144, p, 710);
        Add(36605, 24, 22, p2, 1260, 22);
        Add(36627, 36, 34, p2, 1290, 34);

        panel = InterfacePanel.Shop;
        Add(37000, 244, 334, p, 1000);
        Add(37001, 80, 25, title, 312, 3);
        Add(37005, 24, 21, p2, 360, 3);
        Add(37009, 12, 12, p2, 197, 3);
        Add(37013, 12, 12, p2, 207, 3);
        Add(37017, 12, 18, p2, 205, 2);
        Add(37019, 12, 18, p2, 206, alternate: true);
        Add(37021, 24, 21, p2, 360, 3, slot: 1);
        Add(37025, 48, 25, title, 180, 3);
        Add(37029, 80, 25, title, 336, 3);
        Add(37033, 48, 25, title, 293, 3);
        Add(37037, 48, 25, title, 290, 3);
        Add(37041, 80, 25, title, 715, 3);
        Add(37601, 37, 14, title, 27);
        Add(37602, 70, 15, title, 12);
        Add(37603, 12, 9, p, 550);
        Add(37604, 337, 215, p, 1109);
        Add(37605, 176, 147, p2, 351);
        Add(37606, 176, 146, p, 392);
        Add(37607, 204, 220, title, 711);

        panel = InterfacePanel.Storage;
        Add(38000, 388, 346, p, 586);
        Add(38001, 72, 23, title, 743);
        Add(38002, 72, 23, title, 743, alternate: true);
        Add(38003, 72, 23, title, 744);
        Add(38005, 72, 23, title, 745);
        Add(38006, 72, 23, title, 745, alternate: true);
        Add(38007, 72, 23, title, 746);
        Add(38009, 48, 25, title, 483, 3);
        Add(38013, 48, 25, title, 113, 3);
        Add(38017, 24, 21, p2, 360, 3);
        Add(38601, 71, 15, title, 0);
        Add(38602, 372, 265, p, 2443);

        panel = InterfacePanel.Login;
        Add(39000, 1024, 768, chr, 0);
        Add(39001, 48, 48, title, 320, 3);
        Add(39005, 100, 25, title, 323, 3);
        Add(39009, 100, 25, title, 326, 3);
        Add(39013, 100, 25, title, 332, 3);
        Add(39017, 100, 25, title, 329, 3);
        Add(39021, 32, 32, title, 300, 3);
        Add(39025, 64, 32, title, 303, 3);
        Add(39029, 64, 32, title, 306, 3);
        Add(39033, 64, 32, title, 309, 3);
        for (int i = 0; i < 36; i++)
            Add(39037 + 4 * i, 32, 32, p, 1081, 3, slot: i);
        Add(39181, 76, 25, title, 200, 3);
        Add(39185, 76, 25, title, 203, 3);
        Add(39189, 90, 25, title, 107, 3);
        Add(39193, 68, 25, title, 110, 3);
        Add(39601, 1024, 768, chr, 1, 18);
        Add(39619, 100, 117, p, 79);
        Add(39620, 328, 220, p, 1084);
        Add(39621, 102, 24, title, 30);
        Add(39622, 32, 20, title, 31, 2);
        Add(39624, 216, 278, p, 1080);
        Add(39625, 588, 460, p, 63);
        Add(39626, 348, 268, p, 50);

        panel = InterfacePanel.Selection;
        Add(40000, 1024, 768, p, 65);
        Add(40001, 100, 25, title, 340, 3);
        Add(40005, 100, 25, title, 343, 3);
        Add(40009, 100, 25, title, 346, 3);
        Add(40013, 100, 25, title, 349, 3);
        Add(40017, 100, 25, title, 352, 3);
        for (int i = 0; i < 4; i++)
            Add(40021 + 4 * i, 288, 54, p, 44, 1, slot: i);
        Add(40037, 60, 25, title, 360, 3);
        Add(40041, 60, 25, title, 280, 3);
        Add(40045, 44, 42, p, 2420, 3);
        Add(40049, 44, 42, p, 2423, 3);
        Add(40053, 44, 42, p, 2426, 3);
        Add(40057, 44, 42, p, 2429, 3);
        Add(40061, 44, 42, p, 2432, 3);
        Add(40601, 84, 19, title, 40);
        Add(40602, 288, 56, title, 660, 3);
        Add(40605, 288, 56, title, 665, 3);
        Add(40608, 588, 460, p, 73);
        Add(40609, 187, 20, title, 20);
        Add(40610, 92, 20, p, 940, 9);
        // 选人、新建角色共用人物和叠光。每帧保留原库完整画布。
        void Poses(int number, int first, params Size[] sizes)
        {
            for (int i = 0; i < sizes.Length; i++)
                Add(number + i, sizes[i].Width, sizes[i].Height, chr, first + i);
        }
        Poses(40621, 20, // 男战人物
            new(196, 302), new(196, 302), new(196, 302), new(196, 302),
            new(196, 303), new(196, 303), new(196, 303), new(196, 303),
            new(196, 303), new(196, 303), new(196, 303), new(196, 303),
            new(196, 303), new(196, 302), new(196, 302), new(196, 302));
        Poses(40653, 300, // 女战人物
            new(184, 299), new(188, 299), new(188, 299), new(188, 299),
            new(188, 299), new(188, 299), new(184, 298), new(184, 298),
            new(184, 298), new(184, 298), new(184, 298), new(184, 299),
            new(184, 299), new(184, 299), new(184, 299), new(184, 299));
        Poses(40685, 40, // 男法人物
            new(176, 386), new(172, 386), new(172, 384), new(172, 385),
            new(180, 385), new(180, 384), new(180, 385), new(176, 384),
            new(180, 383), new(192, 384), new(196, 385), new(192, 384),
            new(184, 385), new(184, 385), new(180, 384), new(180, 386));
        Poses(40701, 600, // 男法叠光
            new(164, 392), new(168, 397), new(172, 399), new(184, 401),
            new(192, 398), new(204, 398), new(212, 402), new(224, 402),
            new(224, 403), new(220, 403), new(200, 403), new(200, 401),
            new(204, 402), new(200, 397), new(196, 400), new(168, 391));
        Poses(40717, 320, // 女法人物
            new(148, 351), new(152, 351), new(152, 351), new(152, 352),
            new(152, 352), new(156, 353), new(160, 353), new(160, 353),
            new(164, 353), new(168, 353), new(168, 353), new(168, 353),
            new(172, 352), new(172, 352), new(164, 351), new(152, 351));
        Poses(40733, 880, // 女法叠光
            new(172, 355), new(180, 356), new(176, 356), new(188, 356),
            new(184, 357), new(192, 359), new(192, 358), new(200, 359),
            new(208, 359), new(208, 359), new(208, 358), new(212, 359),
            new(212, 358), new(204, 357), new(192, 355), new(168, 355));
        Poses(40749, 60, // 男道人物
            new(168, 298), new(164, 298), new(164, 298), new(160, 298),
            new(160, 298), new(160, 297), new(160, 297), new(160, 298),
            new(160, 298), new(160, 298), new(160, 298), new(164, 298),
            new(164, 297), new(164, 298), new(164, 298), new(164, 297));
        Poses(40781, 340, // 女道人物
            new(156, 299), new(152, 299), new(152, 300), new(152, 300),
            new(148, 300), new(148, 300), new(148, 300), new(148, 300),
            new(148, 300), new(148, 300), new(152, 300), new(152, 300),
            new(152, 300), new(152, 300), new(152, 300), new(152, 299));
    }
}
