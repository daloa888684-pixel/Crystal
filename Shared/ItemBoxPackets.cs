//物品框（OK 框）的封包（feature: claude/item-attr）。单独放一个文件，少和别的功能抢改 ServerPackets.cs / ClientPackets.cs。

namespace ServerPackets
{
    /// <summary>
    /// 物品框状态。Mode：0 = 关闭框，1 = 打开框（框是空的），2 = 框里现在放的物品变了（UniqueID = 0 表示空了）。
    /// Title / Hint 只在 Mode = 1 时有意义；Message 不为空时客户端在框下面显示这句话（比如“这件东西不能放”）。
    /// </summary>
    public sealed class ItemBox : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.ItemBox; }
        }

        public byte Mode;
        public string Title = string.Empty;
        public string Hint = string.Empty;
        public ulong UniqueID;
        public string Message = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Mode = reader.ReadByte();
            Title = reader.ReadString();
            Hint = reader.ReadString();
            UniqueID = reader.ReadUInt64();
            Message = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Mode);
            writer.Write(Title ?? string.Empty);
            writer.Write(Hint ?? string.Empty);
            writer.Write(UniqueID);
            writer.Write(Message ?? string.Empty);
        }
    }
}

namespace ClientPackets
{
    /// <summary>
    /// 玩家往物品框里放东西 / 取回。UniqueID = 背包里那件物品；UniqueID = 0 = 取回（框变空）。
    /// Close = true 表示客户端把框关了（NPC 对话关掉时也会发）。
    /// </summary>
    public sealed class ItemBoxPut : Packet
    {
        public override short Index
        {
            get { return (short)ClientPacketIds.ItemBoxPut; }
        }

        public ulong UniqueID;
        public bool Close;

        protected override void ReadPacket(BinaryReader reader)
        {
            UniqueID = reader.ReadUInt64();
            Close = reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(UniqueID);
            writer.Write(Close);
        }
    }
}
