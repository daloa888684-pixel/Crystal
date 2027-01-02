using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    internal const string EtBoxLuckChange = "ETCHANGEBOXLUCK";

    private static void AddEtBoxLuck(Dictionary<string, ClassicGomCommand> table)
    {
        table["ETCHECKBOXLUCK"] = new("ETCHECKBOXLUCK 格子 比较符 幸运",
            args => ClassicGomFirstError(ClassicGomCompareAt(args, 1), ClassicGomCount(args, 3, 3),
                ClassicGomBoxAt(args, 0), ClassicGomNumberAt(args, 2, int.MinValue, int.MaxValue, "附加幸运")),
            Check: call => call.Number(0, 0, ClassicGomLastBox, "格子", out long slot) &&
                call.Number(2, int.MinValue, int.MaxValue, "附加幸运", out long expected) &&
                ItemBoxSystem.ReadEtBoxLuck(call.Player, (int)slot) is { } current && call.Compare(1, current, expected));

        table[EtBoxLuckChange] = new("ETCHANGEBOXLUCK 格子 原附加幸运 新附加幸运 元宝费用",
            args => ClassicGomFirstError(ClassicGomCount(args, 4, 4), ClassicGomBoxAt(args, 0),
                ClassicGomNumberAt(args, 1, int.MinValue, int.MaxValue, "原附加幸运"),
                ClassicGomNumberAt(args, 2, int.MinValue, int.MaxValue, "新附加幸运"),
                ClassicGomNumberAt(args, 3, 0, uint.MaxValue, "元宝费用")),
            Act: call =>
            {
                if (!call.Number(0, 0, ClassicGomLastBox, "格子", out long slot) ||
                    !call.Number(1, int.MinValue, int.MaxValue, "原附加幸运", out long oldValue) ||
                    !call.Number(2, int.MinValue, int.MaxValue, "新附加幸运", out long newValue) ||
                    !call.Number(3, 0, uint.MaxValue, "元宝费用", out long fee)) return;
                if (ItemBoxSystem.ChangeEtBoxLuck(call.Player, (int)slot, (int)oldValue, (int)newValue, (uint)fee) is { } error)
                {
                    call.Fail(error);
                    ScriptPoint.RejectCost(error);
                }
            });
    }
}
