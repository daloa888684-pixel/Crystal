//装备栏扩展的封包（feature: claude/extra-equip）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    public sealed record PickupNotice(bool Enabled, byte Foreground, byte Background, int X, int Y, bool FromRight)
    {
        public static PickupNotice Read(BinaryReader reader)
        {
            byte flags = reader.ReadByte();
            return new PickupNotice((flags & 1) != 0, reader.ReadByte(), reader.ReadByte(),
                Math.Min(4096, (int)reader.ReadUInt16()), Math.Min(4096, (int)reader.ReadUInt16()), (flags & 2) != 0);
        }

        internal void Write(BinaryWriter writer)
        {
            writer.Write((byte)((Enabled ? 1 : 0) | (FromRight ? 2 : 0)));
            writer.Write(Foreground);
            writer.Write(Background);
            writer.Write((ushort)Math.Clamp(X, 0, 4096));
            writer.Write((ushort)Math.Clamp(Y, 0, 4096));
        }
    }

    public sealed record PickupPanelOptions(bool ShowPlayerHp, bool ShowMonsterHp, bool DisableScroll,
        bool DisableLogout, int ElementMask, PickupNotice Item, PickupNotice Experience, PickupNotice Level)
    {
        internal static PickupPanelOptions Read(BinaryReader reader)
        {
            if (reader.BaseStream.Length - reader.BaseStream.Position < 25 || reader.ReadByte() != 1) return null;
            byte flags = reader.ReadByte();
            return new((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0, reader.ReadUInt16() & 511,
                PickupNotice.Read(reader), PickupNotice.Read(reader), PickupNotice.Read(reader));
        }

        internal void Write(BinaryWriter writer)
        {
            writer.Write((byte)1);
            writer.Write((byte)((ShowPlayerHp ? 1 : 0) | (ShowMonsterHp ? 2 : 0) |
                (DisableScroll ? 4 : 0) | (DisableLogout ? 8 : 0)));
            writer.Write((ushort)(ElementMask & 511));
            Item.Write(writer);
            Experience.Write(writer);
            Level.Write(writer);
        }
    }

    public sealed record ClientDisplayOptions(bool ShowCombatPower = true, int ExtraButtonX = 8, int ExtraButtonY = 32,
        bool SinglePageInventory = false, bool CycleRebirthNameColour = false, int RebirthNameColourInterval = 1000,
        bool AllowMiniMapPath = true, bool ShowCreditOverlay = false, int CreditOverlayX = 12, int CreditOverlayY = 96,
        bool ExperienceInChat = false, bool LockVolumeControls = false)
    {
        public PickupPanelOptions Pickup { get; init; }
        /// <summary>SinglePageInventory 分不清的新排列才记在这里，旧客户端看不懂也能照单页或两页显示。</summary>
        private byte ExtraBagLayout { get; init; }
        /// <summary>允许玩家自己在背包上换排列。</summary>
        public bool PlayerBagLayout { get; init; }

        public BagLayoutKind BagLayout => ExtraBagLayout > 0 ? (BagLayoutKind)ExtraBagLayout :
            SinglePageInventory ? BagLayoutKind.Tall : BagLayoutKind.TwoPages;

        public ClientDisplayOptions WithBagLayout(BagLayoutKind kind) => this with
        {
            SinglePageInventory = kind is BagLayoutKind.Tall or BagLayoutKind.Square or BagLayoutKind.Wide,
            ExtraBagLayout = kind > BagLayoutKind.Tall ? (byte)kind : (byte)0,
        };

        internal bool HasBagTail => ExtraBagLayout > 0 || PlayerBagLayout;

        internal void WriteBagTail(BinaryWriter writer)
        {
            writer.Write((byte)1);
            writer.Write((byte)BagLayout);
            writer.Write((byte)(PlayerBagLayout ? 1 : 0));
        }

        internal ClientDisplayOptions ReadBagTail(BinaryReader reader)
        {
            if (reader.BaseStream.Length - reader.BaseStream.Position < 3 || reader.ReadByte() != 1) return this;
            byte kind = reader.ReadByte(), flags = reader.ReadByte();
            var options = BagLayouts.IsKnown(kind) ? WithBagLayout((BagLayoutKind)kind) : this;
            return options with { PlayerBagLayout = (flags & 1) != 0 };
        }

        public const int MaximumCoordinate = 1024;
        public const int DefaultCreditOverlayX = 12;
        public const int DefaultCreditOverlayY = 96;
        public const int MaximumOverlayCoordinate = 4096;
        public const int MinimumRebirthNameColourInterval = 100;
        public const int MaximumRebirthNameColourInterval = 10000;

        public static int ClampRebirthNameColourInterval(int value) =>
            Math.Clamp(value, MinimumRebirthNameColourInterval, MaximumRebirthNameColourInterval);
    }

    /// <summary>未下发时完全使用原版提示框。快速设置只改变外观，不改内容和拿起物品的行为。</summary>
    public sealed record ItemTipOptions(byte Preset = 0, byte Layout = 0, byte Style = 0, byte Colour = 0, byte Alpha = 204,
        bool Border = true, bool Separators = true, bool ShowAdded = true, bool FollowMouse = true,
        bool Progress = false, bool Requirements = true, bool Serial = false)
    {
        public ItemTipOptions Resolve() => Preset switch
        {
            1 => this with { Layout = 0, Style = 0, Colour = 0, Alpha = 204, Border = true, Separators = true },
            2 => this with { Layout = 1, Style = 2, Colour = 0, Alpha = 180, Border = true, Separators = true },
            _ => this
        };

        internal void Write(BinaryWriter writer)
        {
            writer.Write((byte)1);
            writer.Write(Preset);
            writer.Write(Layout);
            writer.Write(Style);
            writer.Write(Colour);
            writer.Write(Alpha);
            writer.Write((byte)((Border ? 1 : 0) | (Separators ? 2 : 0) | (ShowAdded ? 4 : 0) | (FollowMouse ? 8 : 0) |
                (Progress ? 16 : 0) | (Requirements ? 32 : 0) | (Serial ? 64 : 0)));
        }

        internal static ItemTipOptions Read(BinaryReader reader)
        {
            if (reader.BaseStream.Length - reader.BaseStream.Position < 7 || reader.ReadByte() != 1) return null;
            byte preset = reader.ReadByte(), layout = reader.ReadByte(), style = reader.ReadByte();
            byte colour = reader.ReadByte(), alpha = reader.ReadByte(), flags = reader.ReadByte();
            if (preset > 2 || layout > 1 || style > 2 || flags > 127) return null;
            return new(preset, layout, style, colour, alpha, (flags & 1) != 0, (flags & 2) != 0,
                (flags & 4) != 0, (flags & 8) != 0, (flags & 16) != 0, (flags & 32) != 0, (flags & 64) != 0);
        }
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
        public ItemTipOptions Tooltip;
        public GameFeature Disabled;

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
                    Tooltip = Missing(reader) ? null : ItemTipOptions.Read(reader);
                    Display = Display with { Pickup = Missing(reader) ? null : PickupPanelOptions.Read(reader) };
                    Display = Display.ReadBagTail(reader);
                    if (reader.BaseStream.Position < reader.BaseStream.Length) Disabled = (GameFeature)reader.ReadByte();
                }
            }
        }

        /// <summary>占位的 0 表示这一块没下发，跳过它才能读到后面追加的内容。</summary>
        private static bool Missing(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Position >= stream.Length) return true;
            if (reader.ReadByte() == 0) return true;
            stream.Position--;
            return false;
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
            // 有关闭项才追加一字节。前面的可选段按旧协议补齐，不改变全开时的包长。
            bool bagTail = Display.HasBagTail || Disabled != GameFeature.None;
            if (bagTail || Display.Pickup != null || Tooltip != null || flags != 0 || Display.CreditOverlayX != ClientDisplayOptions.DefaultCreditOverlayX ||
                Display.CreditOverlayY != ClientDisplayOptions.DefaultCreditOverlayY)
            {
                writer.Write(flags);
                writer.Write(Display.CreditOverlayX);
                writer.Write(Display.CreditOverlayY);
                if (Tooltip != null) Tooltip.Write(writer);
                else if (Display.Pickup != null || bagTail) writer.Write((byte)0);
                if (Display.Pickup != null) Display.Pickup.Write(writer);
                else if (bagTail) writer.Write((byte)0);
                if (bagTail) Display.WriteBagTail(writer);
                if (Disabled != GameFeature.None) writer.Write((byte)Disabled);
            }
        }
    }
}
