namespace ServerPackets;

public enum AutoPlayWindowRequest : byte { None, Show, Hide, Hunt, Start }

/// <summary>内挂控制页的可选尾部。零值保留原按键、动作和界面。</summary>
public readonly record struct AutoPlayPanelOptions(
    bool AllowWindow, bool LockSettings, bool ClassicStyle,
    int MoveMs, int AttackMs, int MagicMs,
    bool TabName, bool TopGreen, bool NoShift)
{
    public const int MaxMs = 5000;
    public const int TailBytes = 2 + 3 * sizeof(ushort);

    public static int Interval(int ms) => Math.Clamp(ms, 0, MaxMs);

    internal void Write(BinaryWriter writer, AutoPlayWindowRequest request)
    {
        writer.Write((byte)((AllowWindow ? 1 : 0) | (LockSettings ? 2 : 0) | (ClassicStyle ? 4 : 0) |
            (TabName ? 8 : 0) | (TopGreen ? 16 : 0) | (NoShift ? 32 : 0)));
        writer.Write((ushort)Interval(MoveMs));
        writer.Write((ushort)Interval(AttackMs));
        writer.Write((ushort)Interval(MagicMs));
        writer.Write((byte)request);
    }

    internal static AutoPlayPanelOptions Read(BinaryReader reader, out AutoPlayWindowRequest request)
    {
        byte flags = reader.ReadByte();
        var result = new AutoPlayPanelOptions((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0,
            Interval(reader.ReadUInt16()), Interval(reader.ReadUInt16()), Interval(reader.ReadUInt16()),
            (flags & 8) != 0, (flags & 16) != 0, (flags & 32) != 0);
        var action = (AutoPlayWindowRequest)reader.ReadByte();
        request = (result.AllowWindow || action == AutoPlayWindowRequest.Start) && Enum.IsDefined(action) ? action : AutoPlayWindowRequest.None;
        return result;
    }
}

/// <summary>只限制本机主动动作。移动、攻击、施法分别计时，不能缩短游戏原有间隔。</summary>
public struct ClientActionTiming
{
    private long _move, _attack, _spell;

    public bool TryStart(AutoPlayPanelOptions settings, MirAction action, long now)
    {
        switch (action)
        {
            case MirAction.Walking or MirAction.Running or MirAction.Sneek or MirAction.WalkingBow or
                MirAction.RunningBow or MirAction.MountWalking or MirAction.MountRunning:
                return TryAdvance(ref _move, settings.MoveMs, now);
            case MirAction.Attack1 or MirAction.Attack2 or MirAction.Attack3 or MirAction.Attack4 or
                MirAction.Attack5 or MirAction.AttackRange1 or MirAction.AttackRange2 or
                MirAction.AttackRange3 or MirAction.MountAttack:
                return TryAdvance(ref _attack, settings.AttackMs, now);
            case MirAction.Spell:
                return TryAdvance(ref _spell, settings.MagicMs, now);
            default:
                return true;
        }
    }

    private static bool TryAdvance(ref long readyAt, int delay, long now)
    {
        if (delay <= 0) { readyAt = 0; return true; }
        if (now < readyAt) return false;
        readyAt = now + delay;
        return true;
    }
}
