public enum GomClientActionKind : byte
{
    ChatColour,
    OpenWindow,
    CopyText,
    PublishVariable,
    PanelButton,
    EtDialog,
}

public enum GomClientWindow : byte
{
    Inventory = 1,
    Equipment,
    Skills,
    Mail,
    Storage,
    Shop,
    Quests,
    Map,
    Group,
    Guild,
}

public enum GomPanel : byte
{
    Bag,
    Equipment,
    // 界面布局文件里的预留按钮，编号只往后加（claude/gom-ui-parity）
    BottomLeft,
    BottomRight,
    Character,
    Inspect,
    MiniMap,
}

namespace ServerPackets
{
    public sealed class GomNotice : Packet
    {
        public override short Index => (short)ServerPacketIds.GomNotice;

        public string Message = string.Empty;
        public int Foreground;
        public int Background;

        protected override void ReadPacket(BinaryReader reader)
        {
            Message = reader.ReadString();
            Foreground = reader.ReadInt32();
            Background = reader.ReadInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Message);
            writer.Write(Foreground);
            writer.Write(Background);
        }
    }

    public sealed class GomClientAction : Packet
    {
        public override short Index => (short)ServerPacketIds.GomClientAction;
        public override bool Observable => false;

        public GomClientActionKind Kind;
        public ChatType ChatType;
        public int Foreground;
        public int Background;
        public GomClientWindow Window;
        public EtDialogRequest EtDialog;
        public GomPanel Panel;
        public byte Slot;
        public bool Visible;
        public short X, Y;
        public string Key = string.Empty;
        public string Text = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Kind = (GomClientActionKind)reader.ReadByte();
            switch (Kind)
            {
                case GomClientActionKind.ChatColour:
                    ChatType = (ChatType)reader.ReadByte();
                    Foreground = reader.ReadInt32();
                    Background = reader.ReadInt32();
                    break;
                case GomClientActionKind.EtDialog:
                    EtDialog = new((EtDialogId)reader.ReadByte(), (EtDialogMode)reader.ReadByte(),
                        reader.ReadInt16(), reader.ReadInt16());
                    break;
                case GomClientActionKind.OpenWindow:
                    Window = (GomClientWindow)reader.ReadByte();
                    break;
                case GomClientActionKind.CopyText:
                    Text = reader.ReadString();
                    break;
                case GomClientActionKind.PublishVariable:
                    Key = reader.ReadString();
                    Text = reader.ReadString();
                    break;
                case GomClientActionKind.PanelButton:
                    Panel = (GomPanel)reader.ReadByte();
                    Slot = reader.ReadByte();
                    Visible = reader.ReadBoolean();
                    X = reader.ReadInt16();
                    Y = reader.ReadInt16();
                    Text = reader.ReadString();
                    break;
                default:
                    throw new InvalidDataException("Unknown GOM client action.");
            }
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Kind);
            switch (Kind)
            {
                case GomClientActionKind.ChatColour:
                    writer.Write((byte)ChatType);
                    writer.Write(Foreground);
                    writer.Write(Background);
                    break;
                case GomClientActionKind.EtDialog:
                    writer.Write((byte)EtDialog.Id);
                    writer.Write((byte)EtDialog.Mode);
                    writer.Write(EtDialog.X);
                    writer.Write(EtDialog.Y);
                    break;
                case GomClientActionKind.OpenWindow:
                    writer.Write((byte)Window);
                    break;
                case GomClientActionKind.CopyText:
                    writer.Write(Text);
                    break;
                case GomClientActionKind.PublishVariable:
                    writer.Write(Key);
                    writer.Write(Text);
                    break;
                case GomClientActionKind.PanelButton:
                    writer.Write((byte)Panel);
                    writer.Write(Slot);
                    writer.Write(Visible);
                    writer.Write(X);
                    writer.Write(Y);
                    writer.Write(Text);
                    break;
                default:
                    throw new InvalidDataException("Unknown GOM client action.");
            }
        }
    }
}

namespace ClientPackets
{
    public sealed class GomMessagesReady : Packet
    {
        public override short Index => (short)ClientPacketIds.GomMessagesReady;
        public bool SupportsStyledChat;

        protected override void ReadPacket(BinaryReader reader) =>
            SupportsStyledChat = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();

        protected override void WritePacket(BinaryWriter writer)
        {
            if (SupportsStyledChat) writer.Write(true);
        }
    }

    public sealed class GomPanelButtonClick : Packet
    {
        public override short Index => (short)ClientPacketIds.GomPanelButtonClick;

        public GomPanel Panel;
        public byte Slot;

        protected override void ReadPacket(BinaryReader reader)
        {
            Panel = (GomPanel)reader.ReadByte();
            Slot = reader.ReadByte();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Panel);
            writer.Write(Slot);
        }
    }
}
