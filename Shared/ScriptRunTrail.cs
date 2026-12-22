namespace ServerPackets
{
    public sealed class ScriptRunTrail : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptRunTrail;
        public uint ObjectId;
        public bool Enabled;
        public int RemainingMilliseconds;

        protected override void ReadPacket(BinaryReader reader)
        {
            ObjectId = reader.ReadUInt32();
            Enabled = reader.ReadBoolean();
            RemainingMilliseconds = reader.ReadInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ObjectId);
            writer.Write(Enabled);
            writer.Write(RemainingMilliseconds);
        }
    }
}
