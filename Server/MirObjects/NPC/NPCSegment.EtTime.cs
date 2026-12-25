using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private static readonly CultureInfo EtChineseCulture = CultureInfo.GetCultureInfo("zh-CN");

    private bool EtCheckTime(PlayerObject player, List<string> args)
    {
        if (!TryEtDate(SLValue(player, args[1]), out DateTime start) ||
            !TryEtDate(SLValue(player, args[2]), out DateTime end) ||
            !GomIsOp(args[3]) || !SLInt(player, args[4], out long threshold)) return false;
        long seconds = (end.Ticks - start.Ticks) / TimeSpan.TicksPerSecond;
        GmpSetVar(player, args[5], seconds.ToString(CultureInfo.InvariantCulture));
        return GomCompare(args[3], seconds, threshold);
    }

    private static bool TryEtDate(string value, out DateTime date) =>
        ScriptLang.TryParseDateTime(value, out date) ||
        DateTime.TryParseExact(value, "yyyy-M-d-H-m-s", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ||
        DateTime.TryParseExact(value, "yyyy-M-d-H:m:s", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private void EtDecodeTime(PlayerObject player, List<string> args)
    {
        if (!SLInt(player, args[2], out long seconds) || seconds < 0) return;
        string mode = args.Count == 4 ? SLValue(player, args[3]) : string.Empty;
        if (mode is not ("" or "0" or "1")) return;
        long hours = seconds / 3600;
        string clock = FormattableString.Invariant($"{(mode == "1" ? hours : hours % 24)}时{seconds / 60 % 60}分{seconds % 60}秒");
        GmpSetVar(player, args[1], mode == "1" ? clock : FormattableString.Invariant($"{hours / 24}天{clock}"));
    }

    private void EtGetDateTime(PlayerObject player, List<string> args)
    {
        string pattern = SLValue(player, args[1]).ToLowerInvariant() switch
        {
            "c" => "yyyy-M-d H:mm:ss",
            "d" => "%d",
            "dd" => "dd",
            "ddd" => "dddd",
            "ddddd" => "yyyy-M-d",
            "dddddd" => "yyyy年M月d日",
            "ee" or "yy" => "yy",
            "m" => "%M",
            "mm" => "MM",
            "mmm" => "MMMM",
            "yyyy" => "yyyy",
            "t" => "H:mm",
            "tt" => "H:mm:ss",
            "ttampm" => "h:mm:sstt",
            "yy-mm-dd" => "yy-MM-dd",
            "hh:nn:ss" => "HH:mm:ss",
            _ => null
        };
        if (pattern != null) GmpSetVar(player, args[2], ScriptLang.LocalNow.ToString(pattern, EtChineseCulture));
    }

    private void EtUnixToString(PlayerObject player, List<string> args)
    {
        if (!SLInt(player, args[1], out long stamp) || stamp is < -62135596800L or > 253402300799L) return;
        DateTime date;
        try
        {
            date = ScriptLang.StampToLocal(stamp);
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }

        GmpSetVar(player, args[2], date.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture));
        GmpSetVar(player, args[3], date.ToString("yyyy-MM-dd-HH-mm-ss", CultureInfo.InvariantCulture));
    }
}
