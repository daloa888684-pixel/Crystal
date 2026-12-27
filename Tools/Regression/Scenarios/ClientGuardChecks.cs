using System.Drawing;
using Client;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1501, "客户端范围检查")]
    public static Task<string> ClientGuardChecks(string root, string evidence, CancellationToken token)
    {
        int count = 0;
        void Verify(string check, bool result)
        {
            token.ThrowIfCancellationRequested();
            Check.That(result, "客户端范围检查未通过 " + check);
            count++;
        }

        Verify("贴图大小", ClientGuards.CanMakeTexture(new Size(1, 1)) && ClientGuards.CanMakeTexture(new Size(1920, 1080)) &&
            !ClientGuards.CanMakeTexture(Size.Empty) && !ClientGuards.CanMakeTexture(new Size(0, 20)) &&
            !ClientGuards.CanMakeTexture(new Size(100, -5)) && !ClientGuards.CanMakeTexture(new Size(int.MaxValue, 20)));
        Verify("灯光编号", ClientGuards.LightIndex(0, 10) == 0 && ClientGuards.LightIndex(9, 10) == 9 &&
            ClientGuards.LightIndex(10, 10) == 9 && ClientGuards.LightIndex(-1, 10) == 0);
        Verify("状态数值", ClientGuards.BuffValue([7, 8], 0, -1) == 7 && ClientGuards.BuffValue([], 0, -1) == -1 &&
            ClientGuards.BuffValue(null, 0, -1) == -1 && ClientGuards.BuffValue([7], 1, 0) == 0);
        Verify("排行行数", Enumerable.Range(0, 20).Count(i => ClientGuards.HasRank(i, 20, 3)) == 3 &&
            Enumerable.Range(0, 20).Count(i => ClientGuards.HasRank(i, 5, 20)) == 5 && !ClientGuards.HasRank(0, 0, 0));
        Verify("拿着的物品", !ClientGuards.HeldGone(0, 0) && !ClientGuards.HeldGone(5, 5) &&
            ClientGuards.HeldGone(5, 0) && ClientGuards.HeldGone(5, 6) && !ClientGuards.HeldGone(0, 6));

        var errors = new RepeatedErrors();
        Verify("第一条照写", errors.Next("甲", 1000) == "甲" && errors.Next("乙", 1000) == "乙");
        Verify("一分钟内合并", Enumerable.Range(0, 500).All(i => errors.Next("甲", 1001 + i) == null));
        Verify("过后带次数", errors.Next("甲", 61000) == "甲（同一个错误又出了 500 次）" && errors.Next("乙", 61000) == "乙");
        for (int i = 0; i < 1000; i++) errors.Next("错误" + i, 70000);
        Verify("种类很多也不涨", errors.Next("错误999", 70001) == null && errors.Next(null, 70001) == "");
        return Task.FromResult($"{count} 组检查通过");
    }
}
