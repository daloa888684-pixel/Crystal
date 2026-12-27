// SPDX-License-Identifier: GPL-3.0-only
namespace UiEditor;

public enum ParamKind { WindowId, ControlId, X, Y, Width, Height, Anchor, OffsetX, OffsetY, Text, Image, Page, Item, Number, Flag, List }

/// <summary>命令里的一段。Safe 是核对别的参数时用的保底值，引擎一定收。</summary>
public sealed record UiParam(string Label, ParamKind Kind, string Safe);

/// <summary>每条命令各段的中文名和含义。段数由 Tests 和引擎里的登记表对照。</summary>
public static class UiSchema
{
    private static readonly UiParam Window = new("窗口号", ParamKind.WindowId, "1");
    private static readonly UiParam Control = new("控件号", ParamKind.ControlId, "1");
    private static readonly UiParam[] Box =
    [
        new("左", ParamKind.X, "0"), new("上", ParamKind.Y, "30"),
        new("宽", ParamKind.Width, "1"), new("高", ParamKind.Height, "1")
    ];

    public static readonly IReadOnlyDictionary<string, UiParam[]> Commands = new Dictionary<string, UiParam[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["UIWINDOW"] = [Window, new("宽", ParamKind.Width, "400"), new("高", ParamKind.Height, "300"), new("靠哪边", ParamKind.Anchor, "CENTER"),
            new("左右挪", ParamKind.OffsetX, "0"), new("上下挪", ParamKind.OffsetY, "0"), new("标题", ParamKind.Text, "\"\"")],
        ["UIHUD"] = [Window, new("宽", ParamKind.Width, "200"), new("高", ParamKind.Height, "100"), new("靠哪边", ParamKind.Anchor, "CENTER"),
            new("左右挪", ParamKind.OffsetX, "0"), new("上下挪", ParamKind.OffsetY, "0")],
        ["UIOPTIONS"] = [Window, new("层级", ParamKind.Number, "0"), new("能拖动", ParamKind.Flag, "0"), new("按 Esc 关闭", ParamKind.Flag, "0")],
        ["UIPERSIST"] = [Window, new("换地图不关", ParamKind.Flag, "0")],
        ["UISHOW"] = [Window],
        ["UICLOSE"] = [Window],
        ["UITEXT"] = Shape([new("文字", ParamKind.Text, "\"\"")]),
        ["UIIMAGE"] = Shape([new("图片", ParamKind.Image, "Prguse/0")]),
        ["UIBUTTON"] = Shape([new("按钮文字", ParamKind.Text, "\"\""), new("点了执行", ParamKind.Page, "@工具")]),
        ["UIICON"] = Shape([new("图片", ParamKind.Image, "Prguse/0"), new("点了执行", ParamKind.Page, "@工具")]),
        ["UIITEM"] = Shape([new("物品名", ParamKind.Item, "")]),
        ["UIPROGRESS"] = Shape([new("当前值", ParamKind.Number, "0"), new("上限", ParamKind.Number, "100")]),
        ["UIINPUT"] = Shape([new("最多几个字", ParamKind.Number, "20"), new("先填好的字", ParamKind.Text, "\" \"")]),
        ["UICHECK"] = Shape([new("先打勾", ParamKind.Flag, "0"), new("说明文字", ParamKind.Text, "\"\"")]),
        ["UILIST"] = Shape([new("每行一条", ParamKind.List, "\"\"")]),
        ["UISETTEXT"] = [Window, Control, new("文字", ParamKind.Text, "\"\"")],
        ["UISETIMAGE"] = [Window, Control, new("图片", ParamKind.Image, "Prguse/0")],
        ["UIREFRESH"] = [Window, Control],
        ["UISETPROGRESS"] = [Window, Control, new("当前值", ParamKind.Number, "0"), new("上限", ParamKind.Number, "100")],
    };

    private static UiParam[] Shape(UiParam[] rest) => [Window, Control, .. Box, .. rest];

    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["UITEXT"] = "文字", ["UIIMAGE"] = "图片", ["UIBUTTON"] = "按钮", ["UIICON"] = "图片按钮", ["UIITEM"] = "物品格",
        ["UIPROGRESS"] = "进度条", ["UIINPUT"] = "输入框", ["UICHECK"] = "勾选框", ["UILIST"] = "列表"
    };

    public static bool IsWindow(string command) => command is "UIWINDOW" or "UIHUD";
    public static bool IsControl(string command) => Names.ContainsKey(command);
    public static bool IsUpdate(string command) => command is "UISETTEXT" or "UISETIMAGE" or "UIREFRESH" or "UISETPROGRESS";

    public static readonly (string Code, string Name)[] Anchors =
    [
        ("TL", "左上角"), ("TC", "上边中间"), ("TR", "右上角"), ("CL", "左边中间"), ("CENTER", "屏幕正中"),
        ("CR", "右边中间"), ("BL", "左下角"), ("BC", "下边中间"), ("BR", "右下角")
    ];
}
