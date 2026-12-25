using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

public static class StatusControlRules
{
    private const string Section = "StatusControl";
    public const string DefaultTuningLabel = "默认值待调";

    public sealed record Options(ParalysisActions Allowed, AttackMode? ForcedAttackMode);

    public static Options Saved { get; private set; } = new(ParalysisActions.None, null);
    internal static Options Active { get; private set; } = Saved;

    internal static void Load(InIReader reader)
    {
        ParalysisActions allowed = ParalysisActions.None;
        if (reader.ReadBoolean(Section, "AllowParalysedWalk", false)) allowed |= ParalysisActions.Walk;
        if (reader.ReadBoolean(Section, "AllowParalysedRun", false)) allowed |= ParalysisActions.Run;
        if (reader.ReadBoolean(Section, "AllowParalysedAttack", false)) allowed |= ParalysisActions.Attack;
        if (reader.ReadBoolean(Section, "AllowParalysedCast", false)) allowed |= ParalysisActions.Cast;
        int mode = reader.ReadInt32(Section, "ForcedAttackMode", -1, false);
        Saved = new Options(allowed, mode is >= (int)AttackMode.Peace and <= (int)AttackMode.All ? (AttackMode)mode : null);
        Active = Saved;
    }

    internal static void Save(InIReader reader)
    {
        Options values = Saved;
        reader.Write(Section, "Tuning", DefaultTuningLabel);
        reader.Write(Section, "AllowParalysedWalk", values.Allowed.HasFlag(ParalysisActions.Walk));
        reader.Write(Section, "AllowParalysedRun", values.Allowed.HasFlag(ParalysisActions.Run));
        reader.Write(Section, "AllowParalysedAttack", values.Allowed.HasFlag(ParalysisActions.Attack));
        reader.Write(Section, "AllowParalysedCast", values.Allowed.HasFlag(ParalysisActions.Cast));
        reader.Write(Section, "ForcedAttackMode", values.ForcedAttackMode.HasValue ? (int)values.ForcedAttackMode.Value : -1);
    }

    public static void Update(Options options)
    {
        if ((options.Allowed & ~ParalysisActions.All) != 0 ||
            (options.ForcedAttackMode.HasValue && !Enum.IsDefined(options.ForcedAttackMode.Value)))
            throw new InvalidOperationException("状态控制的动作或攻击模式不正确。");

        Settings.ApplySetup(() => Saved = options);
    }

    internal static bool Allows(ParalysisActions action) => (Active.Allowed & action) != 0;

    internal static void Send(PlayerObject player)
    {
        if (player.Connection?.SupportsClientConvenience != true || Active.Allowed == ParalysisActions.None) return;
        player.Enqueue(new S.ClientConvenience
        {
            Action = ConvenienceAction.ParalysisControls,
            Value = (int)Active.Allowed,
        });
    }
}
