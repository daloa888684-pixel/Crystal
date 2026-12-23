namespace ServerPackets
{
    public sealed class ScriptSpellRangeFrame : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptSpellRangeFrame;

        public byte Slot;
        public ushort Range;
        public byte ColorIndex;
        public ushort Width;

        protected override void ReadPacket(BinaryReader reader)
        {
            Slot = reader.ReadByte();
            Range = reader.ReadUInt16();
            ColorIndex = reader.ReadByte();
            Width = reader.ReadUInt16();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Slot);
            writer.Write(Range);
            writer.Write(ColorIndex);
            writer.Write(Width);
        }
    }
}
