//背包侧边专属格的封包（feature: claude/bag-side-slots）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    /// <summary>专属格配置。登录后和 GM 重载配置后发。</summary>
    public sealed class BagSlotInfo : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.BagSlotInfo; }
        }

        public BagSlotTable Table = new BagSlotTable();

        protected override void ReadPacket(BinaryReader reader)
        {
            Table = new BagSlotTable(reader);
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            (Table ?? new BagSlotTable()).Save(writer);
        }
    }
}
