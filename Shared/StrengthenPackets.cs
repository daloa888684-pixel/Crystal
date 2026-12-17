//全部位强化的封包（feature: claude/strengthen）。单独放一个文件，少和别的功能抢改 ServerPackets.cs / ClientPackets.cs。

namespace ServerPackets
{
    /// <summary>强化规则表。登录、换图、重载配置后发；Open = true 时客户端打开强化界面。</summary>
    public sealed class StrengthenInfo : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.StrengthenInfo; }
        }

        public bool Open;
        public StrengthenTable Table = new StrengthenTable();

        protected override void ReadPacket(BinaryReader reader)
        {
            Open = reader.ReadBoolean();
            Table = new StrengthenTable(reader);
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Open);
            Table.Save(writer);
        }
    }

    /// <summary>强化结果。装备本身的变化另外用 RefreshItem / DeleteItem 发。</summary>
    public sealed class StrengthenResult : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.StrengthenResult; }
        }

        public ulong UniqueID;
        public StrengthenResultType Result;
        public byte Level;
        public string Message = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            UniqueID = reader.ReadUInt64();
            Result = (StrengthenResultType)reader.ReadByte();
            Level = reader.ReadByte();
            Message = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(UniqueID);
            writer.Write((byte)Result);
            writer.Write(Level);
            writer.Write(Message ?? string.Empty);
        }
    }
}

namespace ClientPackets
{
    /// <summary>强化背包或身上的一件装备。UseProtect = 勾了“使用保护符”。</summary>
    public sealed class StrengthenItem : Packet
    {
        public override short Index
        {
            get { return (short)ClientPacketIds.StrengthenItem; }
        }

        public ulong UniqueID;
        public bool UseProtect;

        protected override void ReadPacket(BinaryReader reader)
        {
            UniqueID = reader.ReadUInt64();
            UseProtect = reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(UniqueID);
            writer.Write(UseProtect);
        }
    }
}
