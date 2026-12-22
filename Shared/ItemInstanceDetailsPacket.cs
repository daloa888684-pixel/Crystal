namespace ServerPackets
{
    [Flags]
    public enum InstanceItemRestrictions : byte
    {
        None = 0, Drop = 1, Trade = 2, Store = 4, Recycle = 8
    }

    public sealed class ItemInstanceDetails : Packet
    {
        public override short Index => (short)ServerPacketIds.ItemInstanceDetails;
        public ulong ItemId;
        public string DisplayName = string.Empty;
        public int NameColor;
        public string BoundTo = string.Empty;
        public InstanceItemRestrictions Restrictions;
        public string DropSource = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            ItemId = reader.ReadUInt64();
            DisplayName = reader.ReadString();
            NameColor = reader.ReadInt32();
            BoundTo = reader.ReadString();
            Restrictions = (InstanceItemRestrictions)reader.ReadByte();
            DropSource = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ItemId);
            writer.Write(DisplayName);
            writer.Write(NameColor);
            writer.Write(BoundTo);
            writer.Write((byte)Restrictions);
            writer.Write(DropSource);
        }
    }
}
