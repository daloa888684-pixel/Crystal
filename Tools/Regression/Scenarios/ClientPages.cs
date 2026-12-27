using System.Drawing;
using Client.MirScenes;
using static Client.MirScenes.ClientPageLayout;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(275, "客户端页面与地图显示")]
    public static Task<string> ClientPages(string root, string evidence, CancellationToken token)
    {
        int count = 0;
        void Verify(string check, bool result)
        {
            token.ThrowIfCancellationRequested();
            Check.That(result, "客户端页面检查未通过 " + check);
            count++;
        }

        static string Name(string type, string index, string? name) => name ?? (type + index);
        foreach (var page in Enum.GetValues<Page>())
        {
            var plain = Compose(page, " 今日进度 (1/3) ", Name);
            Verify("原文", plain.Text == " 今日进度 (1/3) " && plain.Parts.Count == 0);
            var colours = Compose(page, "欢迎 {来访/Red}，请 {稍候/Blue}。", Name);
            Verify("显示顺序", colours.Text == "欢迎 来访，请 稍候。" && colours.Parts.Count == 2 &&
                colours.Parts[0] == new Part(3, Kind.Colour, "来访", "Red") &&
                colours.Parts[1] == new Part(8, Kind.Colour, "稍候", "Blue"));
        }
        foreach (var page in new[] { Page.Npc, Page.Notice })
        {
            var sites = Compose(page, "服务 (帮助/https://example.com/a) (导航/http://example.org)", Name);
            Verify("帮助", sites.Text == "服务 帮助 导航" && sites.Parts.Count == 2 &&
                sites.Parts[0] == new Part(3, Kind.Web, "帮助", "https://example.com/a") &&
                sites.Parts[1] == new Part(6, Kind.Web, "导航", "http://example.org"));
        }
        foreach (var page in new[] { Page.Npc, Page.Quest })
        {
            var data = Compose(page, "[ITEM:1|铁剑] [NPC:2|铁匠] [MONSTER:3|半兽人]", Name);
            Verify("资料", data.Text == "铁剑 铁匠 半兽人" && data.Parts.Count == 3 &&
                data.Parts[0] == new Part(0, Kind.Item, "铁剑", "1") &&
                data.Parts[1] == new Part(3, Kind.Npc, "铁匠", "2") &&
                data.Parts[2] == new Part(6, Kind.Monster, "半兽人", "3"));
            var resolved = Compose(page, "任务 <$ITEM:15> 与 {向导/Green}", Name);
            Verify("名称和颜色", resolved.Text == "任务 ITEM15 与 向导" &&
                resolved.Parts.Count == 2 && resolved.Parts[1].Start == resolved.Text.IndexOf("向导", StringComparison.Ordinal));
        }

        var options = Compose(Page.Npc, "任务 <查看进度/@status>  <提交任务/@submit>", Name);
        Verify("入口", options.Text == "任务 查看进度  提交任务" && options.Parts.Count == 2 &&
            options.Parts[0] == new Part(3, Kind.Command, "查看进度", "@status") &&
            options.Parts[1] == new Part(9, Kind.Command, "提交任务", "@submit"));
        var detail = Compose(Page.Npc, "<{完成/Blue}/@done> <下一页/@page(2)>", Name);
        Verify("标签文字", detail.Text == "完成 下一页" && detail.Parts.Select(p => p.Target).SequenceEqual(["@done", "@page(2)"]));
        Verify("网址", IsWebAddress("HTTPS://example.org/") && !IsWebAddress("../help") && !IsWebAddress("https://"));

        var rows = new List<GuildRank>();
        Verify("职位页", !ClientViewRules.InsertRank(rows, new()) && rows.Count == 0);
        var chief = new GuildRank { Name = "会长" };
        var member = new GuildRank { Name = "成员" };
        var deputy = new GuildRank { Name = "副会长", Index = 1 };
        rows.Add(chief);
        Verify("成员", ClientViewRules.InsertRank(rows, member) && rows.SequenceEqual([chief, member]) && member.Index == 1);
        Verify("副会长", ClientViewRules.InsertRank(rows, deputy) && rows.SequenceEqual([chief, deputy, member]) && member.Index == 2);

        var cells = new object?[4, 3];
        for (int x = 0; x < 4; x++)
            for (int y = 0; y < 3; y++) cells[x, y] = new();
        for (int x = -1; x <= 4; x++)
            for (int y = -1; y <= 3; y++)
                Verify("坐标", ClientViewRules.HasCell(cells, 4, 3, new Point(x, y)) == (x >= 0 && x < 4 && y >= 0 && y < 3));
        cells[1, 1] = null;
        Verify("地图加载", !ClientViewRules.HasCell(cells, 4, 3, new(1, 1)) &&
            !ClientViewRules.HasCell(cells, 5, 3, new(4, 2)) && !ClientViewRules.HasCell(cells, 3, 3, new(3, 2)) &&
            !ClientViewRules.HasCell<object>(null, 4, 3, new(1, 1)));
        return Task.FromResult($"客户端页面、按钮顺序、位置、行会列表和地图检查 {count} 项通过");
    }
}
