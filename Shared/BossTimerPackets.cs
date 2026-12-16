//BOSS 刷新倒计时的封包（feature: claude/boss-timer）。单独放一个文件，少和别的功能抢改 ServerPackets.cs / ClientPackets.cs。

/// <summary>BOSS 时间界面里的一行。</summary>
public class BossTimerRow
{
    public string Name = string.Empty;
    public string Where = string.Empty;      //地图名(坐标)，服务端按配置决定显示到哪一级
    public int Alive;                        //活着几只，> 0 = 已刷新
    public int RemainSeconds;                //死了还剩几秒刷新（收到封包那一刻），客户端自己往下数
    public string LastDeath = string.Empty;  //上次死亡时间 MM-dd HH:mm，空 = 开服后还没死过或不显示
    public string Killer = string.Empty;     //上次击杀者，空 = 不知道或不显示

    public BossTimerRow() { }

    public BossTimerRow(BinaryReader reader)
    {
        Name = reader.ReadString();
        Where = reader.ReadString();
        Alive = reader.ReadInt32();
        RemainSeconds = reader.ReadInt32();
        LastDeath = reader.ReadString();
        Killer = reader.ReadString();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Name ?? string.Empty);
        writer.Write(Where ?? string.Empty);
        writer.Write(Alive);
        writer.Write(RemainSeconds);
        writer.Write(LastDeath ?? string.Empty);
        writer.Write(Killer ?? string.Empty);
    }
}

namespace ServerPackets
{
    /// <summary>BOSS 刷新时间列表。Open = true 时客户端打开界面；false 只刷新已打开的界面。</summary>
    public sealed class BossTimerList : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.BossTimerList; }
        }

        public bool Open;
        public string Title = string.Empty;
        public List<BossTimerRow> Rows = new List<BossTimerRow>();

        protected override void ReadPacket(BinaryReader reader)
        {
            Open = reader.ReadBoolean();
            Title = reader.ReadString();
            int count = reader.ReadInt32();
            Rows = new List<BossTimerRow>(Math.Max(0, Math.Min(count, 1000)));
            for (int i = 0; i < count; i++)
                Rows.Add(new BossTimerRow(reader));
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Open);
            writer.Write(Title ?? string.Empty);
            writer.Write(Rows.Count);
            foreach (BossTimerRow row in Rows)
                row.Save(writer);
        }
    }
}

namespace ClientPackets
{
    /// <summary>BOSS 时间界面里点“刷新”，向服务端要最新列表。</summary>
    public sealed class BossTimerRequest : Packet
    {
        public override short Index
        {
            get { return (short)ClientPacketIds.BossTimerRequest; }
        }

        protected override void ReadPacket(BinaryReader reader)
        {
        }

        protected override void WritePacket(BinaryWriter writer)
        {
        }
    }
}
