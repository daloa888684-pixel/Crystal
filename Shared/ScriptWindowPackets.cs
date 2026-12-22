namespace ClientPackets
{
    public sealed class ScriptWindowShown : Packet
    {
        public override short Index => (short)ClientPacketIds.ScriptWindowShown;

        public ScriptWindowKind Kind;

        protected override void ReadPacket(BinaryReader reader) => Kind = (ScriptWindowKind)reader.ReadByte();
        protected override void WritePacket(BinaryWriter writer) => writer.Write((byte)Kind);
    }
}
