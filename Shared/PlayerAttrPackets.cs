//人物属性读写和自定义 BUFF 的封包（feature: claude/player-attr-buff）。单独放一个文件，少和别的功能抢改 ServerPackets.cs。

/// <summary>一个自定义 BUFF 的显示资料（名称、图标、说明），来自服务端 Configs\CustomBuffs.ini。</summary>
public sealed class CustomBuffDef
{
    public int Id;
    public string Name = string.Empty;
    public int Icon;          //BuffIcon 库的图号；加 10000 用 Prguse2 库，加 20000 用 MagIcon 库（和原版 BUFF 图标同一个规则）
    public string Desc = string.Empty;
    public int MaxLayer = 1;

    public CustomBuffDef() { }

    public CustomBuffDef(BinaryReader reader)
    {
        Id = reader.ReadInt32();
        Name = reader.ReadString();
        Icon = reader.ReadInt32();
        Desc = reader.ReadString();
        MaxLayer = reader.ReadInt32();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(Name ?? string.Empty);
        writer.Write(Icon);
        writer.Write(Desc ?? string.Empty);
        writer.Write(MaxLayer);
    }
}

/// <summary>身上的一个自定义 BUFF。RemainMs = -1 表示永久。</summary>
public sealed class CustomBuffState
{
    public int Id;
    public int Layers = 1;
    public long RemainMs = -1;
    public Stats Stats = new Stats();

    public CustomBuffState() { }

    public CustomBuffState(BinaryReader reader)
    {
        Id = reader.ReadInt32();
        Layers = reader.ReadInt32();
        RemainMs = reader.ReadInt64();
        Stats = new Stats(reader);
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(Layers);
        writer.Write(RemainMs);
        (Stats ?? new Stats()).Save(writer);
    }
}

namespace ServerPackets
{
    /// <summary>自定义 BUFF 的显示资料。登录后和 GM @重载BUFF 后发。</summary>
    public sealed class CustomBuffDefs : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.CustomBuffDefs; }
        }

        public List<CustomBuffDef> Defs = new List<CustomBuffDef>();

        protected override void ReadPacket(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            Defs = new List<CustomBuffDef>(count);
            for (int i = 0; i < count; i++) Defs.Add(new CustomBuffDef(reader));
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Defs?.Count ?? 0);
            if (Defs == null) return;
            foreach (CustomBuffDef def in Defs) def.Save(writer);
        }
    }

    /// <summary>
    /// 人物属性状态：AttrStats = 脚本永久加的属性合计 + 不显示图标的 BUFF 的属性（客户端加进面板）；
    /// Buffs = 要在 BUFF 栏显示的自定义 BUFF（属性也由客户端从这里加，不要和 AttrStats 重复）。
    /// 有变化就整包重发。
    /// </summary>
    public sealed class PlayerAttrState : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.PlayerAttrState; }
        }

        public Stats AttrStats = new Stats();
        public List<CustomBuffState> Buffs = new List<CustomBuffState>();

        protected override void ReadPacket(BinaryReader reader)
        {
            AttrStats = new Stats(reader);
            int count = reader.ReadInt32();
            Buffs = new List<CustomBuffState>(count);
            for (int i = 0; i < count; i++) Buffs.Add(new CustomBuffState(reader));
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            (AttrStats ?? new Stats()).Save(writer);
            writer.Write(Buffs?.Count ?? 0);
            if (Buffs == null) return;
            foreach (CustomBuffState b in Buffs) b.Save(writer);
        }
    }
}
