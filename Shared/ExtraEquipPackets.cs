//装备栏扩展的封包（feature: claude/extra-equip）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    public sealed record ClientDisplayOptions(bool ShowCombatPower = true, int ExtraButtonX = 8, int ExtraButtonY = 32,
        bool SinglePageInventory = false, bool CycleRebirthNameColour = false, int RebirthNameColourInterval = 1000,
        bool AllowMiniMapPath = true, bool ShowCreditOverlay = false, int CreditOverlayX = 12, int CreditOverlayY = 96,
        bool ExperienceInChat = false, bool LockVolumeControls = false)
    {
        public const int MaximumCoordinate = 1024;
        public const int DefaultCreditOverlayX = 12;
        public const int DefaultCreditOverlayY = 96;
        public const int MaximumOverlayCoordinate = 4096;
        public const int MinimumRebirthNameColourInterval = 100;
        public const int MaximumRebirthNameColourInterval = 10000;

        public static int ClampRebirthNameColourInterval(int value) =>
            Math.Clamp(value, MinimumRebirthNameColourInterval, MaximumRebirthNameColourInterval);
    }

    /// <summary>扩展装备位配置。登录后和 GM 重载配置后发。</summary>
    public sealed class ExtraEquipInfo : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.ExtraEquipInfo; }
        }

        public ExtraEquipTable Table = new ExtraEquipTable();
        public ClientDisplayOptions Display = new();

        protected override void ReadPacket(BinaryReader reader)
        {
            Table = new ExtraEquipTable(reader);
            if (reader.BaseStream.Length - reader.BaseStream.Position >= sizeof(bool) + 2 * sizeof(int))
            {
                bool showCombatPower = reader.ReadBoolean();
                int buttonX = reader.ReadInt32(), buttonY = reader.ReadInt32();
                bool singlePage = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
                Display = new ClientDisplayOptions(showCombatPower, buttonX, buttonY, singlePage);
                if (reader.BaseStream.Length - reader.BaseStream.Position >= sizeof(bool) + sizeof(int))
                {
                    Display = Display with
                    {
                        CycleRebirthNameColour = reader.ReadBoolean(),
                        RebirthNameColourInterval = ClientDisplayOptions.ClampRebirthNameColourInterval(reader.ReadInt32()),
                        AllowMiniMapPath = reader.BaseStream.Position >= reader.BaseStream.Length || reader.ReadBoolean()
                    };
                }
                if (reader.BaseStream.Length - reader.BaseStream.Position >= sizeof(byte) + 2 * sizeof(int))
                {
                    byte flags = reader.ReadByte();
                    Display = Display with
                    {
                        ShowCreditOverlay = (flags & 1) != 0,
                        ExperienceInChat = (flags & 2) != 0,
                        LockVolumeControls = (flags & 4) != 0,
                        CreditOverlayX = Math.Clamp(reader.ReadInt32(), 0, ClientDisplayOptions.MaximumOverlayCoordinate),
                        CreditOverlayY = Math.Clamp(reader.ReadInt32(), 0, ClientDisplayOptions.MaximumOverlayCoordinate),
                    };
                }
            }
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            (Table ?? new ExtraEquipTable()).Save(writer);
            writer.Write(Display.ShowCombatPower);
            writer.Write(Display.ExtraButtonX);
            writer.Write(Display.ExtraButtonY);
            writer.Write(Display.SinglePageInventory);
            writer.Write(Display.CycleRebirthNameColour);
            writer.Write(Display.RebirthNameColourInterval);
            writer.Write(Display.AllowMiniMapPath);
            byte flags = (byte)((Display.ShowCreditOverlay ? 1 : 0) |
                (Display.ExperienceInChat ? 2 : 0) | (Display.LockVolumeControls ? 4 : 0));
            if (flags != 0 || Display.CreditOverlayX != ClientDisplayOptions.DefaultCreditOverlayX ||
                Display.CreditOverlayY != ClientDisplayOptions.DefaultCreditOverlayY)
            {
                writer.Write(flags);
                writer.Write(Display.CreditOverlayX);
                writer.Write(Display.CreditOverlayY);
            }
        }
    }
}
