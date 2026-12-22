namespace ServerPackets
{
    public sealed class LineNotice : Packet
    {
        public override short Index => (short)ServerPacketIds.LineNotice;
        public string Text = string.Empty;
        public int Argb;

        protected override void ReadPacket(BinaryReader reader)
        {
            Text = reader.ReadString();
            Argb = reader.ReadInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Text);
            writer.Write(Argb);
        }
    }
}
