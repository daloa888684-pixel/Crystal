namespace ClientPackets
{
    public sealed class ScriptViewport : Packet
    {
        public override short Index => (short)ClientPacketIds.ScriptViewport;
        public ushort Width, Height;

        protected override void ReadPacket(BinaryReader reader)
        {
            Width = reader.ReadUInt16();
            Height = reader.ReadUInt16();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Width);
            writer.Write(Height);
        }
    }
}
