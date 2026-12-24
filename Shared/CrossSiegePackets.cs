namespace ClientPackets
{
    public sealed class CrossSiegePassport : Packet
    {
        public override short Index => (short)ClientPacketIds.CrossSiegePassport;
        public string Ticket = string.Empty;

        protected override void ReadPacket(BinaryReader reader) => Ticket = reader.ReadString();
        protected override void WritePacket(BinaryWriter writer) => writer.Write(Ticket);
    }
}

namespace ServerPackets
{
    public sealed class CrossSiegeTravel : Packet
    {
        public override short Index => (short)ServerPacketIds.CrossSiegeTravel;
        public bool Returning;
        public string Address = string.Empty;
        public ushort Port;
        public string Ticket = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Returning = reader.ReadBoolean();
            Address = reader.ReadString();
            Port = reader.ReadUInt16();
            Ticket = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Returning);
            writer.Write(Address);
            writer.Write(Port);
            writer.Write(Ticket);
        }
    }
}
