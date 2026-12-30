using System.Drawing;

/// <summary>只标记客户端自带的控件。脚本图片、道具和角色外观不参加界面换图。</summary>
public enum InterfacePanel { None, Bottom, Bag, Character, Npc, NpcOptions }

/// <summary>一张 PNG 的编号及完整画布大小，包括透明边。空号永不挪作别用。</summary>
public readonly record struct InterfaceImageId(int Number, Size Canvas);

public static class InterfaceImageIds
{
    private static readonly Dictionary<(InterfacePanel Panel, string Library, int Index, bool Pressed), InterfaceImageId> Images = new();

    public static IEnumerable<InterfaceImageId> All => Images.Values;

    public static InterfaceImageId Find(InterfacePanel panel, string library, int index, bool pressed = false)
    {
        // NPC 滑块的悬停和按下共用原图 206，新图分别留号。
        bool separate = pressed && panel == InterfacePanel.Npc && library == "Prguse2" && index == 206;
        return Images.GetValueOrDefault((panel, library, index, separate));
    }

    public static InterfaceImageId SinglePage(BagLayoutKind layout) =>
        Find(InterfacePanel.Bag, "单页", (int)layout);

    static InterfaceImageIds()
    {
        const string p = "Prguse", p2 = "Prguse2", title = "Title", ui = "UI_32bit";
        InterfacePanel panel = InterfacePanel.Bottom;
        void Add(int number, int width, int height, string library, int source, int frames = 1, bool pressed = false)
        {
            for (int i = 0; i < frames; i++)
                Images.Add((panel, library, source + i, pressed), new(number + i, new Size(width, height)));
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
            Images.Add((panel, "单页", (int)layout, false), new(31608 + (int)layout, BagLayouts.Shape(layout).Size));
        // 格子动画每一帧的画布不同。
        Size[] frames = [new(8, 7), new(16, 15), new(24, 22), new(28, 28), new(32, 30),
            new(24, 25), new(24, 21), new(16, 15), new(8, 7)];
        for (int i = 0; i < frames.Length; i++)
            Add(31612 + i, frames[i].Width, frames[i].Height, p, 410 + i);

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
        Add(33011, 12, 18, p2, 206, pressed: true);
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
    }
}
