namespace ServerPackets
{
    /// <summary>
    /// 脚本面板（claude/script-panels）：屏幕上同时挂多个，照 GOM 的 AddDlg。
    /// Open = false 时只有名字，客户端把这一个收掉；名字已经开着就是原地换内容。
    /// </summary>
    public sealed class ScriptPanel : Packet
    {
        public const int MaxLines = 100, MaxName = 20, MaxCharacters = 20000, MaxLibrary = 40;
        public override short Index => (short)ServerPacketIds.ScriptPanel;
        public override bool Observable => false; //旁观的人不挂，也不看他是不是老客户端

        public string Name = string.Empty;
        public int Instance;
        public bool Open;
        public string Library = string.Empty;
        public int Image = -1;
        public short X, Y, TextX, TextY;
        public short ScreenWidth, ScreenHeight; //坐标是照多大的画面写的，0 = 照写的摆
        public byte Anchor;                     //挂在哪个窗口上，编号和 GOM 一样，0 = 屏幕
        public bool Movable, Reset;             //Reset：玩家拖走过也摆回去
        public List<string> Lines = new();

        protected override void ReadPacket(BinaryReader reader)
        {
            Name = reader.ReadString();
            Open = reader.ReadBoolean();
            if (!Open) return;
            Instance = reader.ReadInt32();
            Library = reader.ReadString();
            Image = reader.ReadInt32();
            X = reader.ReadInt16();
            Y = reader.ReadInt16();
            TextX = reader.ReadInt16();
            TextY = reader.ReadInt16();
            ScreenWidth = reader.ReadInt16();
            ScreenHeight = reader.ReadInt16();
            Anchor = reader.ReadByte();
            Movable = reader.ReadBoolean();
            Reset = reader.ReadBoolean();
            int count = reader.ReadByte();
            if (count > MaxLines) throw new InvalidDataException();
            for (int i = 0; i < count; i++) Lines.Add(reader.ReadString());
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Name);
            writer.Write(Open);
            if (!Open) return;
            writer.Write(Instance);
            writer.Write(Library);
            writer.Write(Image);
            writer.Write(X);
            writer.Write(Y);
            writer.Write(TextX);
            writer.Write(TextY);
            writer.Write(ScreenWidth);
            writer.Write(ScreenHeight);
            writer.Write(Anchor);
            writer.Write(Movable);
            writer.Write(Reset);
            writer.Write((byte)Lines.Count);
            foreach (string line in Lines) writer.Write(line);
        }

        /// <summary>除了「摆回去」，画出来会不会和上一次不一样。</summary>
        public bool SameLook(ScriptPanel other) => other != null && Open == other.Open && Instance == other.Instance &&
            Library == other.Library && Image == other.Image && X == other.X && Y == other.Y &&
            TextX == other.TextX && TextY == other.TextY && ScreenWidth == other.ScreenWidth && ScreenHeight == other.ScreenHeight &&
            Anchor == other.Anchor && Movable == other.Movable && Lines.SequenceEqual(other.Lines);
    }
}

namespace ClientPackets
{
    /// <summary>点了脚本面板上的一个链接（claude/script-panels）。</summary>
    public sealed class ScriptPanelClick : Packet
    {
        public override short Index => (short)ClientPacketIds.ScriptPanelClick;

        public string Name = string.Empty;
        public int Instance;
        public string Link = string.Empty; //@页面

        protected override void ReadPacket(BinaryReader reader)
        {
            Name = reader.ReadString();
            Instance = reader.ReadInt32();
            Link = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Name);
            writer.Write(Instance);
            writer.Write(Link);
        }
    }
}
