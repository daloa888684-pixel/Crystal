using System.Drawing;
using Client.MirScenes;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1507, "客户端超长文字和窗口大小")]
    public static Task<string> VerifyClientText(string root, string evidence, CancellationToken token)
    {
        static int Wide(string text) => text.Sum(c => c > 127 ? 12 : 6);
        string longText = string.Concat(Enumerable.Repeat("这件装备的说明很长", 20));
        var rows = ClientText.Rows(longText, 300, Wide);
        Check.That(rows.Count > 1 && rows.All(x => Wide(x) <= 300) && string.Concat(rows) == longText, "折行以后少了字或还是太宽");
        Check.That(ClientText.Rows("短的\r\n第二行", 300, Wide).SequenceEqual(["短的", "第二行"]), "原来的换行没留住");
        Check.That(ClientText.Rows("aaaa bbbb cccc dddd", 70, Wide).All(x => x.Split(' ').All(word => word.Length == 4)), "英文在词中间断开了");
        Check.That(ClientText.Rows("", 300, Wide).Count == 1 && ClientText.Rows(null, 300, Wide).Count == 1 && ClientText.Rows("宽", 1, Wide).Single() == "宽", "空的或一个字放不下时不对");
        Check.That(ClientText.Rows("😀😀😀", 13, _ => 99).All(x => !char.IsLowSurrogate(x[0])), "把一个表情符号切成两半");

        var lines = Enumerable.Range(0, 100).Select(i => (i * 15, i * 15 + 14)).ToList();
        var places = ClientText.Columns(lines, 700);
        Check.That(places.Max(x => x.Column) == 2 && places.All(x => x.Top >= 0 && x.Top + 14 <= 700), "分列以后还有放不下的");
        Check.That(places.Distinct().Count() == 100, "两行叠在一起了");
        Check.That(ClientText.Columns([(0, 900), (900, 910)], 700).SequenceEqual([(0, 0), (1, 0)]), "一行就超高时应当留在原列");
        Check.That(ClientText.Columns([], 700).Length == 0, "没有内容时出错");

        var scene = new Size(1920, 1080);
        Check.That(ClientText.ToScene(new Point(100, 100), scene, scene) == new Point(100, 100) &&
                   ClientText.ToScene(new Point(960, 520), new Size(1920, 1040), scene) == new Point(960, 540) &&
                   ClientText.ToScene(new Point(5, 5), Size.Empty, scene) == new Point(5, 5), "鼠标位置换算不对");

        Check.That(ClientText.GuildName("沙巴克") && ClientText.GuildName("abc_1-中") && !ClientText.GuildName("两字") &&
                   !ClientText.GuildName("有 空格") && !ClientText.GuildName("斜\\杠子") && !ClientText.GuildName(null) &&
                   ClientText.GuildName(new string('长', 16), 16) && !ClientText.GuildName(new string('长', 17), 16) &&
                   !ClientText.GuildName(new string('长', 21)), "行会名的规则和服务端不一样");
        return Task.FromResult("长说明折行、太高的另起一列、公告切段、鼠标位置换算和行会名规则都对");
    }
}
