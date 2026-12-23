namespace ServerPackets
{
    public sealed class ScriptEquipmentSlotText : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptEquipmentSlotText;

        public EquipmentSlot Slot;
        public byte ColorIndex;
        public short X;
        public short Y;
        public string Text = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Slot = (EquipmentSlot)reader.ReadByte();
            ColorIndex = reader.ReadByte();
            X = reader.ReadInt16();
            Y = reader.ReadInt16();
            Text = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Slot);
            writer.Write(ColorIndex);
            writer.Write(X);
            writer.Write(Y);
            writer.Write(Text);
        }
    }
}
