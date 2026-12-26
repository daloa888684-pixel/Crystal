public sealed record CustomEquipmentLine(int Slot, string Name, int Value, int Colour, bool Percent, Stat? Binding)
{
    // 未绑定的 8 至 17 以前只记为 null。缺少旧编号时仍按行号显示，不改变属性。
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public byte UnboundCode { get; init; }

    public Stat? EffectiveStat()
    {
        if (!Percent || Binding == null) return Binding;
        return Binding switch
        {
            Stat.MaxAC => Stat.MaxACRatePercent,
            Stat.MaxMAC => Stat.MaxMACRatePercent,
            Stat.MaxDC => Stat.MaxDCRatePercent,
            Stat.MaxMC => Stat.MaxMCRatePercent,
            Stat.MaxSC => Stat.MaxSCRatePercent,
            Stat.AttackSpeed => Stat.AttackSpeedRatePercent,
            Stat.HP => Stat.HPRatePercent,
            Stat.MP => Stat.MPRatePercent,
            Stat.MaxACRatePercent or Stat.MaxMACRatePercent or Stat.MaxDCRatePercent or Stat.MaxMCRatePercent
                or Stat.MaxSCRatePercent or Stat.AttackSpeedRatePercent or Stat.HPRatePercent or Stat.MPRatePercent
                or Stat.ExpRatePercent or Stat.ItemDropRatePercent or Stat.GoldDropRatePercent
                or Stat.CriticalRate or Stat.CriticalDamage or Stat.DamageReductionPercent => Binding,
            _ => null
        };
    }
}

public sealed record CustomItemTooltip(int ItemIndex, List<CustomEquipmentLine> Lines, string Top,
    string Notes, int NotesColour, int[] Background)
{
    public const int MaxLines = 10;
    public const int MaxBackgrounds = 3;
    public static CustomItemTooltip Empty(int index) => new(index, new(), string.Empty, string.Empty, 0, new int[MaxBackgrounds]);

    public void AddStats(Stats stats)
    {
        foreach (CustomEquipmentLine line in Lines)
            if (line.EffectiveStat() is Stat bound)
                stats[bound] += line.Value;
    }
}

namespace ClientPackets
{
    public sealed class RequestCustomItemTooltip : Packet
    {
        public override short Index => (short)ClientPacketIds.RequestCustomItemTooltip;
        public ulong ItemId;

        protected override void ReadPacket(BinaryReader reader) => ItemId = reader.ReadUInt64();
        protected override void WritePacket(BinaryWriter writer) => writer.Write(ItemId);
    }
}

namespace ServerPackets
{
    public sealed class CustomItemTooltipInfo : Packet
    {
        public override short Index => (short)ServerPacketIds.CustomItemTooltipInfo;
        public override bool Observable => false;
        public ulong ItemId;
        public CustomItemTooltip Tooltip;
        public bool ForHero;
        public Stats EquippedStats;
        public Stats EquipmentSetStats;

        protected override void ReadPacket(BinaryReader reader)
        {
            ItemId = reader.ReadUInt64();
            if (ItemId == 0)
            {
                ForHero = reader.ReadBoolean();
                EquippedStats = new Stats(reader);
                if (reader.BaseStream.Position < reader.BaseStream.Length)
                    EquipmentSetStats = new Stats(reader);
                return;
            }
            int itemIndex = reader.ReadInt32();
            int count = reader.ReadByte();
            if (count > CustomItemTooltip.MaxLines) throw new InvalidDataException("Invalid custom equipment line count.");
            var lines = new List<CustomEquipmentLine>(count);

            for (int i = 0; i < count; i++)
            {
                int slot = reader.ReadByte();
                string name = reader.ReadString();
                int value = reader.ReadInt32();
                int colour = reader.ReadInt32();
                bool percent = reader.ReadBoolean();
                short binding = reader.ReadInt16();
                lines.Add(new CustomEquipmentLine(slot, name, value, colour, percent, binding < 0 ? null : (Stat)binding));
            }

            string top = reader.ReadString();
            string notes = reader.ReadString();
            int notesColour = reader.ReadInt32();
            var background = new int[CustomItemTooltip.MaxBackgrounds];
            for (int i = 0; i < background.Length; i++) background[i] = reader.ReadByte();
            Tooltip = new CustomItemTooltip(itemIndex, lines, top, notes, notesColour, background);
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ItemId);
            if (ItemId == 0)
            {
                writer.Write(ForHero);
                EquippedStats.Save(writer);
                EquipmentSetStats?.Save(writer);
                return;
            }
            CustomItemTooltip data = Tooltip ?? CustomItemTooltip.Empty(0);
            writer.Write(data.ItemIndex);
            writer.Write((byte)data.Lines.Count);
            foreach (CustomEquipmentLine line in data.Lines)
            {
                writer.Write((byte)line.Slot);
                writer.Write(line.Name);
                writer.Write(line.Value);
                writer.Write(line.Colour);
                writer.Write(line.Percent);
                writer.Write(line.Binding is Stat stat ? (short)stat : (short)-1);
            }
            writer.Write(data.Top);
            writer.Write(data.Notes);
            writer.Write(data.NotesColour);
            for (int i = 0; i < CustomItemTooltip.MaxBackgrounds; i++) writer.Write((byte)data.Background[i]);
        }
    }
}
