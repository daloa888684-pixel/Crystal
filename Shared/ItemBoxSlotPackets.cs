public static class ItemBoxSlotLimits
{
    public const int LegacySlots = 6;
    public const int MaxSlots = 8;
}

namespace ServerPackets
{
    public sealed class ItemBoxSlots : Packet
    {
        public override short Index => (short)ServerPacketIds.ItemBoxSlots;

        public byte Mode;
        public string Title = string.Empty;
        public string Hint = string.Empty;
        public string Message = string.Empty;
        public ulong[] Items = Array.Empty<ulong>();

        protected override void ReadPacket(BinaryReader reader)
        {
            Mode = reader.ReadByte();
            Title = reader.ReadString();
            Hint = reader.ReadString();
            Message = reader.ReadString();
            byte count = reader.ReadByte();
            if (count > ItemBoxSlotLimits.MaxSlots) throw new InvalidDataException("Invalid item box size.");
            Items = new ulong[count];
            for (int index = 0; index < count; index++)
                Items[index] = reader.ReadUInt64();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Mode);
            writer.Write(Title ?? string.Empty);
            writer.Write(Hint ?? string.Empty);
            writer.Write(Message ?? string.Empty);
            writer.Write(checked((byte)Items.Length));
            foreach (ulong item in Items)
                writer.Write(item);
        }
    }
}

namespace ClientPackets
{
    public sealed class ItemBoxSlotPut : Packet
    {
        public override short Index => (short)ClientPacketIds.ItemBoxSlotPut;

        public byte Slot;
        public ulong UniqueID;
        public bool Close;

        protected override void ReadPacket(BinaryReader reader)
        {
            Slot = reader.ReadByte();
            UniqueID = reader.ReadUInt64();
            Close = reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Slot);
            writer.Write(UniqueID);
            writer.Write(Close);
        }
    }
}
