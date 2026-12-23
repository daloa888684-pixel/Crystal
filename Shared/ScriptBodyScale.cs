namespace ServerPackets
{
    public sealed class ScriptBodyScale : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptBodyScale;

        public uint ObjectId;
        public byte Percent;
        public long RemainingMilliseconds;

        protected override void ReadPacket(BinaryReader reader)
        {
            ObjectId = reader.ReadUInt32();
            Percent = reader.ReadByte();
            RemainingMilliseconds = reader.ReadInt64();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ObjectId);
            writer.Write(Percent);
            writer.Write(RemainingMilliseconds);
        }
    }
}
