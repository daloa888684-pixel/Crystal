namespace ClientPackets
{
    public sealed class NpcAdvancedSubmit : Packet
    {
        public override short Index => (short)ClientPacketIds.NpcAdvancedSubmit;

        public uint FormVersion;
        public uint NPCID;
        public string Page = string.Empty;
        public Dictionary<string, string> Variables = new();
        public Dictionary<string, ulong> Items = new();
        public bool Valid = true;

        protected override void ReadPacket(BinaryReader reader)
        {
            FormVersion = reader.ReadUInt32();
            NPCID = reader.ReadUInt32();
            Page = reader.ReadString();
            int fields = reader.ReadByte();
            if (fields > NpcAdvancedLayout.MaxFields + NpcAdvancedLayout.MaxEtFields)
            {
                Valid = false;
                return;
            }

            for (int i = 0; i < fields; i++)
            {
                string id = reader.ReadString(), value = reader.ReadString();
                Valid &= (NpcAdvancedLayout.ValidId(id) || EtNpcField.IsId(id)) && value.Length <= NpcAdvancedLayout.MaxInputLength &&
                    Variables.TryAdd(id, value);
            }

            int items = reader.ReadByte();
            if (items > NpcAdvancedLayout.MaxItems)
            {
                Valid = false;
                return;
            }

            for (int i = 0; i < items; i++)
            {
                string id = reader.ReadString();
                ulong item = reader.ReadUInt64();
                Valid &= NpcAdvancedLayout.ValidId(id) && Items.TryAdd(id, item);
            }
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(FormVersion);
            writer.Write(NPCID);
            writer.Write(Page);
            writer.Write((byte)Variables.Count);
            foreach (var entry in Variables)
            {
                writer.Write(entry.Key);
                writer.Write(entry.Value);
            }

            writer.Write((byte)Items.Count);
            foreach (var entry in Items)
            {
                writer.Write(entry.Key);
                writer.Write(entry.Value);
            }
        }
    }
}
