//副本计时和结算的封包（feature: claude/dungeon）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

namespace ServerPackets
{
    /// <summary>副本倒计时。Show = false 时客户端隐藏倒计时。SecondsLeft = -1 表示不限时。</summary>
    public sealed class DungeonTimer : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.DungeonTimer; }
        }

        public bool Show;
        public string Name = string.Empty;
        public int SecondsLeft;
        public bool Finished;
        public string Status = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Show = reader.ReadBoolean();
            Name = reader.ReadString();
            SecondsLeft = reader.ReadInt32();
            Finished = reader.ReadBoolean();
            Status = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Show);
            writer.Write(Name ?? string.Empty);
            writer.Write(SecondsLeft);
            writer.Write(Finished);
            writer.Write(Status ?? string.Empty);
        }
    }

    /// <summary>副本结算结果。Result：0 通关 1 超时 2 失败 3 放弃。ShowPanel = false 时客户端不弹面板（服务端另发聊天文字）。</summary>
    public sealed class DungeonResult : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.DungeonResult; }
        }

        public string Name = string.Empty;
        public byte Result;
        public string Grade = string.Empty;
        public int UsedSeconds;
        public int Kills;
        public int StaySeconds;
        public bool ShowPanel = true;

        protected override void ReadPacket(BinaryReader reader)
        {
            Name = reader.ReadString();
            Result = reader.ReadByte();
            Grade = reader.ReadString();
            UsedSeconds = reader.ReadInt32();
            Kills = reader.ReadInt32();
            StaySeconds = reader.ReadInt32();
            ShowPanel = reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Name ?? string.Empty);
            writer.Write(Result);
            writer.Write(Grade ?? string.Empty);
            writer.Write(UsedSeconds);
            writer.Write(Kills);
            writer.Write(StaySeconds);
            writer.Write(ShowPanel);
        }
    }
}
