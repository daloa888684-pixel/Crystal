using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static class GameValidation
{
    private const string Prefix = "@GameValidation:";
    private const uint PromptNpcId = uint.MaxValue;
    private static readonly ConditionalWeakTable<PlayerObject, State> states = new();
    private static bool enabled;
    private static bool exemptStaff;
    private static int intervalSeconds;
    private static int timeoutSeconds;
    private static bool disconnectOnWrong, disconnectOnTimeout;
    private static bool checkCollision, checkParalysis;

    private sealed class State
    {
        internal Challenge Current;
        internal long Next;
    }

    private sealed record Challenge(string Token, int Answer, long Deadline);

    internal static bool CheckSpeed { get; private set; }
    internal static int MoveGraceMs { get; private set; }

    internal static void Load()
    {
        var ini = new InIReader(Path.Combine(Settings.ConfigPath, "GameValidation.ini"));
        states.Clear();
        enabled = ini.ReadBoolean("验证码", "Enabled", false);
        exemptStaff = ini.ReadBoolean("验证码", "ExemptStaff", true);
        intervalSeconds = Math.Clamp(ini.ReadInt32("验证码", "IntervalSeconds", 0), 0, 86_400);
        timeoutSeconds = Math.Clamp(ini.ReadInt32("验证码", "TimeoutSeconds", 45), 3, 300);
        disconnectOnWrong = DisconnectAction(ini.ReadString("验证码", "WrongAction", "Warn"));
        disconnectOnTimeout = DisconnectAction(ini.ReadString("验证码", "TimeoutAction", "Warn"));
        CheckSpeed = ini.ReadBoolean("移动校验", "CheckSpeed", false);
        MoveGraceMs = Math.Clamp(ini.ReadInt32("移动校验", "MoveGraceMs", 200), 50, 600);
        checkCollision = ini.ReadBoolean("移动校验", "CheckPlayerCollision", false);
        checkParalysis = ini.ReadBoolean("移动校验", "CheckParalysis", false);
    }

    internal static bool IsParalysed(PlayerObject player)
    {
        return checkParalysis &&
            (player.CurrentPoison & (PoisonType.Paralysis | PoisonType.LRParalysis | PoisonType.Frozen)) != PoisonType.None;
    }

    internal static bool BlocksPlayerStep(HumanObject moving, MapObject obstacle)
    {
        return checkCollision && moving is PlayerObject player && obstacle is PlayerObject { Blocking: true } &&
            !ReferenceEquals(player, obstacle);
    }

    internal static void Show(PlayerObject source, string mode)
    {
        if (!enabled) return;
        switch (mode)
        {
            case "0" when source != null:
                Open(source);
                break;
            case "1" when source?.CurrentMap != null:
                foreach (PlayerObject player in source.CurrentMap.Players.ToArray()) Open(player);
                break;
            case "2":
                foreach (PlayerObject player in Envir.Main.Players.ToArray()) Open(player);
                break;
            default:
                MessageQueue.Instance.Enqueue("验证码：SHOWGAMEVALIDATEDLG 的目标范围无效。");
                break;
        }
    }

    internal static void Process(PlayerObject player)
    {
        if (!enabled || player.Node == null || player.Connection == null) return;
        if (!states.TryGetValue(player, out State state))
        {
            if (intervalSeconds == 0 || !Eligible(player)) return;
            state = states.GetValue(player, static _ => new State());
            state.Next = NextPrompt();
        }

        if (state.Current is { } waiting)
        {
            if (Envir.Main.Time >= waiting.Deadline) Finish(player, state, "超时", disconnectOnTimeout);
            return;
        }
        if (intervalSeconds > 0 && Envir.Main.Time >= state.Next) Open(player);
    }

    internal static bool TryReply(PlayerObject player, C.NPCConfirmInput packet)
    {
        if (packet.NPCID != PromptNpcId && !packet.PageName.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        if (packet.NPCID != PromptNpcId || !states.TryGetValue(player, out State state) ||
            state.Current is not { } waiting || !waiting.Token.Equals(packet.PageName, StringComparison.Ordinal))
            return true;

        if (Envir.Main.Time >= waiting.Deadline)
            Finish(player, state, "超时", disconnectOnTimeout);
        else if (packet.Value.Length <= 8 && int.TryParse(packet.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int answer) &&
            answer == waiting.Answer)
            Finish(player, state, "通过", false);
        else
            Finish(player, state, "答错", disconnectOnWrong);
        return true;
    }

    private static void Open(PlayerObject player)
    {
        if (!Eligible(player)) return;
        State state = states.GetValue(player, static _ => new State());
        if (state.Current != null) return;

        int first = RandomNumberGenerator.GetInt32(12, 90);
        int second = RandomNumberGenerator.GetInt32(2, 20);
        string token = Prefix + Guid.NewGuid().ToString("N");
        state.Current = new Challenge(token, first + second, Envir.Main.Time + timeoutSeconds * 1000L);
        player.ReceiveChat($"游戏验证：请在 {timeoutSeconds} 秒内输入 {first} + {second} 的结果。", ChatType.System);
        player.Enqueue(new S.NPCRequestInput { NPCID = PromptNpcId, PageName = token });
    }

    private static void Finish(PlayerObject player, State state, string outcome, bool disconnect)
    {
        state.Current = null;
        state.Next = NextPrompt();
        player.ReceiveChat($"游戏验证：{outcome}。", ChatType.System);
        if (outcome != "通过") MessageQueue.Instance.Enqueue($"游戏验证：{player.Name} {outcome}。");
        if (disconnect) player.Connection.SendDisconnect(0);
    }

    private static bool Eligible(PlayerObject player)
    {
        return player.Node != null && player.Connection != null && !player.Dead && !player.Observer &&
            !(exemptStaff && player.IsGM);
    }

    private static long NextPrompt() => Envir.Main.Time + intervalSeconds * 1000L;
    private static bool DisconnectAction(string action) => action.Equals("Disconnect", StringComparison.OrdinalIgnoreCase);
}
