//装备栏扩展的封包（feature: claude/extra-equip）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    public sealed record CharacterPanelDisplay(bool ShowCombatPower = true, int ExtraButtonX = 8, int ExtraButtonY = 32)
    {
        public const int MaximumCoordinate = 1024;
    }

    /// <summary>扩展装备位配置。登录后和 GM 重载配置后发。</summary>
    public sealed class ExtraEquipInfo : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.ExtraEquipInfo; }
        }

        public ExtraEquipTable Table = new ExtraEquipTable();
        public CharacterPanelDisplay Display = new();

        protected override void ReadPacket(BinaryReader reader)
        {
            Table = new ExtraEquipTable(reader);
            if (reader.BaseStream.Length - reader.BaseStream.Position >= sizeof(bool) + 2 * sizeof(int))
                Display = new CharacterPanelDisplay(reader.ReadBoolean(), reader.ReadInt32(), reader.ReadInt32());
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            (Table ?? new ExtraEquipTable()).Save(writer);
            writer.Write(Display.ShowCombatPower);
            writer.Write(Display.ExtraButtonX);
            writer.Write(Display.ExtraButtonY);
        }
    }
}
