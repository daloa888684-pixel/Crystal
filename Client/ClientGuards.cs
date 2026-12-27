#nullable enable
using System.Collections.Generic;
using System.Drawing;

namespace Client;

/// <summary>客户端各处共用的范围检查，不依赖窗口和显卡，能单独测试。</summary>
internal static class ClientGuards
{
    /// <summary>显卡贴图单边上限。再大多数显卡建不出来。</summary>
    internal const int MaxTexture = 8192;

    /// <summary>这么大的贴图能不能建。宽高是 0、负数或太大的都不建，控件就当看不见。</summary>
    internal static bool CanMakeTexture(Size size) =>
        size.Width > 0 && size.Height > 0 && size.Width <= MaxTexture && size.Height <= MaxTexture;

    /// <summary>灯光图编号夹到现有的张数里。count 至少是 1。</summary>
    internal static int LightIndex(int light, int count) => Math.Clamp(light, 0, count - 1);

    /// <summary>状态带的第几个数值，没带就用 missing。</summary>
    internal static int BuffValue(int[]? values, int index, int missing) =>
        values != null && index >= 0 && index < values.Length ? values[index] : missing;

    /// <summary>排行榜第 row 行有没有人：按名单里实际有几个算，不只看服务端报的总数。</summary>
    internal static bool HasRank(int row, int total, int listed) => row >= 0 && row < total && row < listed;

    /// <summary>鼠标上拿着的那一样，还在不在原来那一格。held 是拿起来时的编号，0 是拿起来时就没有。</summary>
    internal static bool HeldGone(ulong held, ulong now) => held != 0 && held != now;
}

/// <summary>同一个错误一分钟只写一条，后面的只数次数，免得一个错把日志名额用光。</summary>
internal sealed class RepeatedErrors
{
    private const int Window = 60000, MaxKinds = 200;
    private readonly Dictionary<string, (long Until, int Skipped)> _seen = new();

    /// <summary>要写的内容；这一分钟里写过的返回 null。</summary>
    internal string? Next(string? text, long now)
    {
        text ??= "";
        if (_seen.TryGetValue(text, out var last))
        {
            if (now < last.Until)
            {
                _seen[text] = (last.Until, last.Skipped + 1);
                return null;
            }
        }
        else if (_seen.Count >= MaxKinds) _seen.Clear();

        _seen[text] = (now + Window, 0);
        return last.Skipped > 0 ? $"{text}（同一个错误又出了 {last.Skipped} 次）" : text;
    }
}
