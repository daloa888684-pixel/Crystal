using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    // ET 的实际数量变量位于可选参数之前。先取完所有输入，再写结果，允许输入与输出复用变量。
    private void EtTakeBag(PlayerObject player, IList<string> args, bool extended)
    {
        int result = extended ? 10 : 7;
        string output = args[result].Trim('"');
        if (output.StartsWith("<$STR(", StringComparison.OrdinalIgnoreCase) && output.EndsWith(")>", StringComparison.Ordinal))
            output = output[6..^2];
        bool temporary = IsEtTemporaryVar(output);
        if (!ScriptVars.Enabled || !temporary && !ScriptVars.TryParseVar(output, out _))
        {
            GomParseError($"{args[0]} 需要可写的计数变量（{Key}）");
            return;
        }

        string Input(int i) => i >= args.Count ? "0" : ReplaceValue(player, EtHumanValue(player, args[i])).Trim();
        bool Number(int i, out long n) => long.TryParse(Input(i), NumberStyles.None, CultureInfo.InvariantCulture, out n);
        int Execute()
        {
            if (!Number(2, out long limit) || limit is < 1 or > int.MaxValue ||
                !Number(result + 1, out long bead) || bead != 0 ||
                !Number(result + 2, out long rule) || rule > 3)
            {
                GomParseError($"{args[0]} 数量须为正数，聚灵珠暂只接受 0，回收规则为 0..3（{Key}）");
                return 0;
            }

            string[] names = Input(1).TrimEnd('|').Split('|', StringSplitOptions.TrimEntries);
            var indices = new HashSet<int>();
            foreach (string name in names)
            {
                if (name.Length == 0 || name.Contains('*')) return 0;
                var world = MirEnvir.Envir.Main;
                string normalized = name.Replace(" ", string.Empty);
                var originals = world.ItemInfoList.Where(i => string.Equals(
                    i.Name.Replace(" ", string.Empty), normalized, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                if (originals.Length > 1) return 0;
                var info = originals.FirstOrDefault() ?? GmDatabaseNameAliases.Item(world, name);
                if (info == null)
                {
                    var matched = world.ItemInfoList.Where(i =>
                        string.Equals(i.FriendlyName, name, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(DisplayNames.Item(i.Name, i.BaseName), name, StringComparison.OrdinalIgnoreCase))
                        .Take(2).ToArray();
                    if (matched.Length != 1) return 0;
                    info = matched[0];
                }
                indices.Add(info.Index);
            }
            long diamonds = 0, tokens = 0, honour = 0;
            if (!Number(3, out long credit) || !Number(4, out long gold) || !Number(5, out long points) ||
                extended && (!Number(6, out diamonds) || !Number(7, out tokens) || !Number(8, out honour)) ||
                !Number(result - 1, out long exp))
            {
                GomParseError($"{args[0]} 单件奖励须为非负整数（{Key}）");
                return 0;
            }
            int count = RecycleSystem.TakeFromBag(player, indices, (int)limit, (int)rule,
                new(credit, gold, points, diamonds, tokens, honour, exp));
            if (count < 0) GomParseError($"{args[0]} 回收结算超限或发放受限，已保留原物品（{Key}）");
            return Math.Max(0, count);
        }

        int taken = Execute();
        if (temporary) SetEtHumanValue(player, output, taken.ToString(CultureInfo.InvariantCulture));
        else SLSet(player, output, taken);
    }
}
