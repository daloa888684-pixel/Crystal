using System.Globalization;

namespace GomImportCheck.Import;

public sealed partial class Importer
{
    private const int ShandaOffset = 20000;
    internal const int MaxShandaImage = ushort.MaxValue - ShandaOffset;

    // 未勾选时沿用老表的整数读法，勾选时要能分清真的 0 和空值、小数、错误文字。
    private string LookNumber(Row row, string field)
    {
        if (!_options.UseShandaNumbers) return Whole(row.Number(field));
        string text = row.Text(field);
        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) &&
               value == decimal.Truncate(value) ? value.ToString("0", CultureInfo.InvariantCulture) : text;
    }

    internal static bool TryShandaNumber(string kind, string raw, out int target)
    {
        target = 0;
        int max = kind switch
        {
            LookBook.Armour or LookBook.Weapon => short.MaxValue,
            LookBook.Monster or LookBook.Npc or LookBook.Icon or LookBook.MiniMap => ushort.MaxValue,
            _ => 0
        };
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
            value > max - ShandaOffset) return false;
        target = value + ShandaOffset;
        return true;
    }

    // 只在同名取舍结束、确定搬入这一条后调用。同号不同记录也要逐条计数。
    private int ShandaNumber(string kind, string raw, string name, int fallback)
    {
        var entry = _result.Looks[kind, raw];
        if (!TryShandaNumber(kind, raw, out int target))
        {
            int limit = (kind is LookBook.Armour or LookBook.Weapon ? short.MaxValue : ushort.MaxValue) - ShandaOffset;
            string reason = $"原编号应为 0 到 {limit} 的整数，未使用盛大编号，按原对照处理";
            // NPC 和小地图已在读原文件时记下文件名与行号。
            if (kind is not (LookBook.Npc or LookBook.MiniMap))
                Lose(kind, "原编号", name, raw, reason);
            if (fallback >= ShandaOffset && entry.Basis is LookBasis.SameNumbering or LookBasis.Unsure)
            {
                entry.Basis = LookBasis.Unsure;
                entry.Detail = reason + "，未使用未经确认的高编号";
                return entry.Target = 0;
            }
            return fallback;
        }

        entry.Target = target;
        entry.Basis = LookBasis.Shanda;
        entry.Detail = "盛大原编号加 20000";
        entry.ShandaUses++;
        return target;
    }
}