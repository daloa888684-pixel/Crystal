using System.Drawing;
using System.Globalization;
using Server.MirEnvir;

namespace Server.MirDatabase
{
    public class NPCInfo
    {
        protected static Envir EditEnvir
        {
            get { return Envir.Edit; }
        }

        public int Index;

        public string FileName = string.Empty, Name = string.Empty;

        public int MapIndex;
        public Point Location;
        public ushort Rate = 100;
        public ushort Image;
        public Color Colour;

        public bool TimeVisible = false;
        public byte HourStart = 0;
        public byte MinuteStart = 0;
        public byte HourEnd = 0;
        public byte MinuteEnd = 1;
        public short MinLev = 0;
        public short MaxLev = 0;
        public string DayofWeek = "";
        public string ClassRequired = "";
        public bool Sabuk = false;
        public int FlagNeeded = 0;
        public int Conquest;
        public bool ShowOnBigMap;
        public int BigMapIcon;
        public bool CanTeleportTo;
        public bool ConquestVisible = true;

        public List<int> CollectQuestIndexes = new List<int>();
        public List<int> FinishQuestIndexes = new List<int>();

        public NPCInfo() { }
        public NPCInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();
            MapIndex = reader.ReadInt32();

            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
                CollectQuestIndexes.Add(reader.ReadInt32());

            count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
                FinishQuestIndexes.Add(reader.ReadInt32());

            FileName = reader.ReadString();
            Name = reader.ReadString();

            Location = new Point(reader.ReadInt32(), reader.ReadInt32());

            if (Envir.LoadVersion >= 72)
            {
                Image = reader.ReadUInt16();
            }
            else
            {
                Image = reader.ReadByte();
            }

            Rate = reader.ReadUInt16();

            if (Envir.LoadVersion >= 64)
            {
                TimeVisible = reader.ReadBoolean();
                HourStart = reader.ReadByte();
                MinuteStart = reader.ReadByte();
                HourEnd = reader.ReadByte();
                MinuteEnd = reader.ReadByte();
                MinLev = reader.ReadInt16();
                MaxLev = reader.ReadInt16();
                DayofWeek = reader.ReadString();
                ClassRequired = reader.ReadString();
                if (Envir.LoadVersion >= 66)
                    Conquest = reader.ReadInt32();
                else
                    Sabuk = reader.ReadBoolean();
                FlagNeeded = reader.ReadInt32();
            }

            if (Envir.LoadVersion > 95)
            {
                ShowOnBigMap = reader.ReadBoolean();
                BigMapIcon = reader.ReadInt32();
            }
            if (Envir.LoadVersion > 96)
                CanTeleportTo = reader.ReadBoolean();

            if (Envir.LoadVersion >= 107)
            {
                ConquestVisible = reader.ReadBoolean();
            }
        }
        public void Save(BinaryWriter writer)
        {
            writer.Write(Index);
            writer.Write(MapIndex);

            writer.Write(CollectQuestIndexes.Count());
            for (int i = 0; i < CollectQuestIndexes.Count; i++)
                writer.Write(CollectQuestIndexes[i]);

            writer.Write(FinishQuestIndexes.Count());
            for (int i = 0; i < FinishQuestIndexes.Count; i++)
                writer.Write(FinishQuestIndexes[i]);

            writer.Write(FileName);
            writer.Write(Name);

            writer.Write(Location.X);
            writer.Write(Location.Y);
            writer.Write(Image);
            writer.Write(Rate);

            writer.Write(TimeVisible);
            writer.Write(HourStart);
            writer.Write(MinuteStart);
            writer.Write(HourEnd);
            writer.Write(MinuteEnd);
            writer.Write(MinLev);
            writer.Write(MaxLev);
            writer.Write(DayofWeek);
            writer.Write(ClassRequired);
            writer.Write(Conquest);
            writer.Write(FlagNeeded);

            writer.Write(ShowOnBigMap);
            writer.Write(BigMapIcon);
            writer.Write(CanTeleportTo);
            writer.Write(ConquestVisible);
        }

        private const string CsvTail = "Name,Image,Rate,ShowOnBigMap,BigMapIcon,CanTeleportTo,ConquestVisible,MinLev,MaxLev,TimeVisible,HourStart,MinuteStart,HourEnd,MinuteEnd";
        public const string CsvHeader = "Index,FileName,MapFileName,LocationX,LocationY," + CsvTail;
        private const string GomHeader = "Index,FileName,Map,X,Y," + CsvTail;

        public static string ImportFile(string file) => EditorCsv.Import(file, fields =>
            fields.SequenceEqual(CsvHeader.Split(','), StringComparer.OrdinalIgnoreCase) ||
            fields.SequenceEqual(GomHeader.Split(','), StringComparer.OrdinalIgnoreCase), ImportRow);

        public static string FromText(string text) => EditorCsv.Parse(text, ImportRow);

        public static string ImportRow(string[] data)
        {
            if (data.Length != 19) return $"应有 19 列，实际 {data.Length} 列";
            // 搬入工具给新增行编的序号不对应库里的 NPC 编号。
            int index;
            if (data[0].StartsWith('新') && int.TryParse(data[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int serial) && serial > 0)
                index = -1;
            else if (!int.TryParse(data[0], out index) || index < -1)
                return "编号应为非负整数、-1 或“新”加正整数";
            if (!int.TryParse(data[3], out var x)) return "横坐标不是有效数字";
            if (!int.TryParse(data[4], out var y)) return "纵坐标不是有效数字";
            if (!ushort.TryParse(data[6], out var image)) return "图号不是有效数字";
            if (!ushort.TryParse(data[7], out var rate)) return "频率不是有效数字";
            if (!bool.TryParse(data[8], out var show)) return "大地图显示应为 True 或 False";
            if (!int.TryParse(data[9], out var icon)) return "大地图图标不是有效数字";
            if (!bool.TryParse(data[10], out var teleport)) return "允许传送应为 True 或 False";
            if (!bool.TryParse(data[11], out var visible)) return "攻城显示应为 True 或 False";
            if (!short.TryParse(data[12], out var min)) return "最低等级不是有效数字";
            if (!short.TryParse(data[13], out var max)) return "最高等级不是有效数字";
            if (!bool.TryParse(data[14], out var time)) return "按时间显示应为 True 或 False";
            if (!byte.TryParse(data[15], out var startHour)) return "开始小时不是有效数字";
            if (!byte.TryParse(data[16], out var startMinute)) return "开始分钟不是有效数字";
            if (!byte.TryParse(data[17], out var endHour)) return "结束小时不是有效数字";
            if (!byte.TryParse(data[18], out var endMinute)) return "结束分钟不是有效数字";
            var map = EditEnvir.MapInfoList.FirstOrDefault(d => d.FileName == data[2]);
            if (map == null) return $"找不到地图“{data[2]}”";

            var info = index == -1 ? null : EditEnvir.NPCInfoList.FirstOrDefault(it => it.Index == index);
            bool isNew = info == null;
            if (isNew) info = new NPCInfo { Index = ++EditEnvir.NPCIndex };
            info.FileName = data[1];
            info.MapIndex = map.Index;
            info.Location = new Point(x, y);
            info.Name = data[5];
            info.Image = image;
            info.Rate = rate;
            info.ShowOnBigMap = show;
            info.BigMapIcon = icon;
            info.CanTeleportTo = teleport;
            info.ConquestVisible = visible;
            info.MinLev = min;
            info.MaxLev = max;
            info.TimeVisible = time;
            info.HourStart = startHour;
            info.MinuteStart = startMinute;
            info.HourEnd = endHour;
            info.MinuteEnd = endMinute;
            if (isNew) EditEnvir.NPCInfoList.Add(info);
            return null;
        }

        public string ToText() => EditorCsv.Format(
            Index, FileName, EditEnvir.MapInfoList.FirstOrDefault(d => d.Index == MapIndex)?.FileName, Location.X, Location.Y,
            Name, Image, Rate, ShowOnBigMap, BigMapIcon, CanTeleportTo, ConquestVisible,
            MinLev, MaxLev, TimeVisible, HourStart, MinuteStart, HourEnd, MinuteEnd);

        public override string ToString()
        {
            return $" [{Index}] {FileName}: {Name}, {Functions.PointToString(Location)}";
        }

        /// <summary>玩家看到的 NPC 名（开启汉化时为中文）。</summary>
        public string GameName
        {
            get
            {
                string display = Server.MirEnvir.DisplayNames.NPC(Name);
                return display != (DisplayNames.NumberedBase(Name) ?? Name) ? display : BaseGameName;
            }
        }

        /// <summary>内部名 '_' 后面那段（不翻译）。</summary>
        public string BaseGameName
        {
            get
            {
                string s = DisplayNames.NumberedBase(Name) ?? Name;
                if (s.Contains("_"))
                {
                    string[] splitName = s.Split('_');
                    s = splitName[splitName.Length - 1];
                }
                return s;
            }
        }

        public ClientNPCInfo ClientInformation
        {
            get
            {
                return new ClientNPCInfo
                {
                    ObjectID = 0,
                    Index = Index,
                    FileName = FileName,
                    Name = Server.MirEnvir.DisplayNames.NPC(Name),
                    MapIndex = MapIndex,
                    Location = Location,
                    Image = Image,
                    Rate = Rate,
                    ShowOnBigMap = ShowOnBigMap,
                    BigMapIcon = BigMapIcon,
                    Icon = BigMapIcon,
                    CanTeleportTo = CanTeleportTo
                };
            }
        }
    }
}
