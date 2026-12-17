//主界面常驻按钮的封包（feature: claude/main-buttons）。单独放一个文件，少和别的功能抢改 ServerPackets.cs / ClientPackets.cs。

/// <summary>按钮条整体怎么摆。Anchor：0=右下(主界面上方靠右) 1=左下 2=右上 3=左上 4=上方居中。</summary>
public class MainButtonLayout
{
    public byte Anchor;
    public short OffsetX, OffsetY;
    public byte PerLine = 6;      //一行(列)几个，超过就换行
    public byte Spacing = 4;
    public short Width = 48, Height = 48;   //没单独写大小的按钮用这个
    public bool Vertical;         //true = 竖着排(先往上/下排满一列再换列)

    public MainButtonLayout() { }

    public MainButtonLayout(BinaryReader reader)
    {
        Anchor = reader.ReadByte();
        OffsetX = reader.ReadInt16();
        OffsetY = reader.ReadInt16();
        PerLine = reader.ReadByte();
        Spacing = reader.ReadByte();
        Width = reader.ReadInt16();
        Height = reader.ReadInt16();
        Vertical = reader.ReadBoolean();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Anchor);
        writer.Write(OffsetX);
        writer.Write(OffsetY);
        writer.Write(PerLine);
        writer.Write(Spacing);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(Vertical);
    }
}

/// <summary>一个按钮（服务端已经把配置、全服状态、个人状态合在一起，发过来的都是要显示的）。</summary>
public class MainButtonInfo
{
    public string Name = string.Empty;     //按钮名（点了以后发回服务端认按钮用）
    public string Text = string.Empty;     //按钮上的字（图片按钮可以不写）
    public string Hint = string.Empty;     //鼠标停上去的提示
    public string Library = string.Empty;  //图库名：Prguse / Prguse2 / Prguse3 / UI_32bit / BuffIcon / Items / MagIcon / MagIcon2 ……
    public int Index = -1;                 //图片编号，-1 = 文字按钮
    public int HoverIndex = -1, PressIndex = -1;
    public bool HasPos;                    //true = 用下面的绝对坐标，不参加自动排列
    public short X, Y;                     //屏幕坐标，负数 = 从右边/下边往回数
    public short Width, Height;            //0 = 用整体默认大小（图片按钮用图片大小）
    public int TextColour = unchecked((int)0xFFFFFFFF);
    public int BackColour = unchecked((int)0xFF46321A);
    public string Badge = string.Empty;    //角标，空 = 没有，* = 只显示红点
    public bool Flash;                     //闪烁(亮起)
    public int Seconds = -1;               //倒计时剩余秒数，-1 = 没有
    public bool HideOnEnd;                 //倒计时走完客户端自己把按钮藏起来

    public MainButtonInfo() { }

    public MainButtonInfo(BinaryReader reader)
    {
        Name = reader.ReadString();
        Text = reader.ReadString();
        Hint = reader.ReadString();
        Library = reader.ReadString();
        Index = reader.ReadInt32();
        HoverIndex = reader.ReadInt32();
        PressIndex = reader.ReadInt32();
        HasPos = reader.ReadBoolean();
        X = reader.ReadInt16();
        Y = reader.ReadInt16();
        Width = reader.ReadInt16();
        Height = reader.ReadInt16();
        TextColour = reader.ReadInt32();
        BackColour = reader.ReadInt32();
        Badge = reader.ReadString();
        Flash = reader.ReadBoolean();
        Seconds = reader.ReadInt32();
        HideOnEnd = reader.ReadBoolean();
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(Name ?? string.Empty);
        writer.Write(Text ?? string.Empty);
        writer.Write(Hint ?? string.Empty);
        writer.Write(Library ?? string.Empty);
        writer.Write(Index);
        writer.Write(HoverIndex);
        writer.Write(PressIndex);
        writer.Write(HasPos);
        writer.Write(X);
        writer.Write(Y);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(TextColour);
        writer.Write(BackColour);
        writer.Write(Badge ?? string.Empty);
        writer.Write(Flash);
        writer.Write(Seconds);
        writer.Write(HideOnEnd);
    }
}

namespace ServerPackets
{
    /// <summary>主界面常驻按钮：整张按钮表。登录、重载配置、脚本改了按钮都会整张重发（按钮不多，省得分几种封包）。</summary>
    public sealed class MainButtonList : Packet
    {
        public override short Index
        {
            get { return (short)ServerPacketIds.MainButtonList; }
        }

        public bool Enabled;
        public MainButtonLayout Layout = new MainButtonLayout();
        public List<MainButtonInfo> Buttons = new List<MainButtonInfo>();

        protected override void ReadPacket(BinaryReader reader)
        {
            Enabled = reader.ReadBoolean();
            Layout = new MainButtonLayout(reader);
            int count = reader.ReadInt32();
            Buttons = new List<MainButtonInfo>(Math.Max(0, Math.Min(count, 200)));
            for (int i = 0; i < count; i++)
                Buttons.Add(new MainButtonInfo(reader));
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Enabled);
            (Layout ?? new MainButtonLayout()).Save(writer);
            writer.Write(Buttons.Count);
            foreach (MainButtonInfo button in Buttons)
                button.Save(writer);
        }
    }
}

namespace ClientPackets
{
    /// <summary>玩家点了主界面上的一个常驻按钮。服务端再核对一遍按钮在不在、该不该显示，再去跑脚本。</summary>
    public sealed class MainButtonClick : Packet
    {
        public override short Index
        {
            get { return (short)ClientPacketIds.MainButtonClick; }
        }

        public string Name = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Name = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Name ?? string.Empty);
        }
    }
}
