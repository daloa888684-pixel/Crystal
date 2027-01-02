using System.Globalization;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

public static partial class ItemBoxSystem
{
    private static IReadOnlyDictionary<int, (int Mode, string Name)> _etNecklaces =
        new Dictionary<int, (int Mode, string Name)>();

    private static void LoadEtNecklaces()
    {
        string path = Path.Combine(Settings.ConfigPath, "EtNecklaceTypes.txt");
        var types = new Dictionary<int, (int Mode, string Name)>();
        var duplicates = new HashSet<int>();
        try
        {
            if (File.Exists(path))
            {
                int line = 0;
                foreach (string entry in File.ReadLines(path))
                {
                    line++;
                    if (string.IsNullOrWhiteSpace(entry) || entry.TrimStart().StartsWith(';')) continue;
                    string[] columns = entry.Split('\t', 3, StringSplitOptions.TrimEntries);
                    if (columns is not [var number, var subtype, { Length: > 0 } name] ||
                        !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                        !int.TryParse(subtype, NumberStyles.None, CultureInfo.InvariantCulture, out int mode) ||
                        mode is not (19 or 20 or 21))
                    {
                        MessageQueue.Enqueue($"项链类型：{path} 第 {line} 行要写物品编号、19/20/21 和物品原名，用 Tab 分隔。");
                        continue;
                    }

                    if (duplicates.Contains(index) || !types.TryAdd(index, (mode, name)))
                    {
                        types.Remove(index);
                        duplicates.Add(index);
                        MessageQueue.Enqueue($"项链类型：{path} 第 {line} 行重复登记物品编号 {index}，该编号停用。");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            types.Clear();
            MessageQueue.Enqueue($"项链类型：{path} 读取失败，项链细分类型停用。{ex.Message}");
        }
        Volatile.Write(ref _etNecklaces, types);
    }

    internal static int? EtNecklaceMode(ItemInfo item) =>
        item?.Type == ItemType.Necklace && Volatile.Read(ref _etNecklaces).TryGetValue(item.Index, out var original) &&
        original.Name.Equals(item.Name, StringComparison.Ordinal) ? original.Mode : null;

    internal static int? ReadEtBoxLuck(PlayerObject player, int slot)
    {
        var item = GetBoxItem(player, slot);
        return EtNecklaceMode(item?.Info) == 19 ? item.AddedStats[Stat.Luck] : null;
    }

    internal static string ChangeEtBoxLuck(PlayerObject player, int slot, int expected, int next, uint fee)
    {
        var item = GetBoxItem(player, slot);
        if (EtNecklaceMode(item?.Info) != 19) return "物品框中没有确认过原库类型的幸运项链";
        if (item.Count != 1 || PlayerObject.PastExpiry(item) || !PlayerObject.CanUseAsMaterial(item))
            return "物品已过期、处于保护状态或数量不是一件";
        if (item.AddedStats[Stat.Luck] != expected) return "框中物品的附加幸运已变化";
        if (Clamp(next) != next || expected == next) return "新的附加幸运越界或没有变化";
        if (player.Account.Credit < fee) return "元宝余额不足";

        // NPC 在地图线程顺序执行。所有拒绝条件都查过后，在发包和记录前一起提交属性与余额。
        item.AddedStats[Stat.Luck] = next;
        player.Account.Credit -= fee;
        Changed(player, item, false);
        if (fee > 0) player.Enqueue(new S.LoseCredit { Credit = fee });
        if (Log) MessageQueue.Enqueue($"[附加属性] {player.Name} {item.Info.Name}({item.UniqueID}) 幸运：{expected} → {next}，元宝 {fee}。");
        return null;
    }
}
