//战斗力的封包（feature: claude/combat-power）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    /// <summary>
    /// 战斗力。Kind：0 自己，1 英雄，2 查看别人装备（紧跟在 PlayerInspect 后面）。
    /// Show = false 时客户端不显示（配置关掉了，或者查看的人不在线）。
    /// </summary>
    public sealed class CombatPowerInfo : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.CombatPowerInfo; }
        }

        public byte Kind;
        public long Value;
        public bool Show;
        public string Name = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Kind = reader.ReadByte();
            Value = reader.ReadInt64();
            Show = reader.ReadBoolean();
            Name = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Kind);
            writer.Write(Value);
            writer.Write(Show);
            writer.Write(Name ?? string.Empty);
        }
    }
}
