using System.Drawing;

namespace ServerPackets
{
    public sealed record CurrencyDisplayEntry(string Name, int Icon, bool Visible, Point Position, long Balance);

    public sealed class CurrencyDisplay : Packet
    {
        public const int Count = 5;

        public override short Index => (short)ServerPacketIds.CurrencyDisplay;
        public override bool Observable => false;
        public CurrencyDisplayEntry[] Entries = Array.Empty<CurrencyDisplayEntry>();

        protected override void ReadPacket(BinaryReader reader)
        {
            var entries = new CurrencyDisplayEntry[Count];
            for (int i = 0; i < entries.Length; i++)
            {
                string name = reader.ReadString();
                int icon = reader.ReadInt32();
                bool visible = reader.ReadBoolean();
                var position = new Point(reader.ReadInt32(), reader.ReadInt32());
                long balance = reader.ReadInt64();
                entries[i] = new CurrencyDisplayEntry(name, icon, visible, position, balance);
            }

            Entries = entries;
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            if (Entries.Length != Count)
                throw new InvalidOperationException("Invalid currency entry count.");

            foreach (CurrencyDisplayEntry entry in Entries)
            {
                writer.Write(entry.Name);
                writer.Write(entry.Icon);
                writer.Write(entry.Visible);
                writer.Write(entry.Position.X);
                writer.Write(entry.Position.Y);
                writer.Write(entry.Balance);
            }
        }
    }
}
