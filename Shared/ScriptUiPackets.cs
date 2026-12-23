public enum ScriptUiAnchor : byte { TL, TC, TR, CL, Center, CR, BL, BC, BR }
public enum ScriptUiKind : byte { Text, Image, Button }

public sealed record ScriptUiWidget(ushort Id, ScriptUiKind Kind, short X, short Y,
    ushort Width, ushort Height, string Text);

namespace ServerPackets
{
    public sealed class ScriptUiFrame : Packet
    {
        public const int MaxWidgets = 48;
        public const int MaxText = 256;
        public override short Index => (short)ServerPacketIds.ScriptUiFrame;

        public ushort Window;
        public Guid Instance;
        public bool Open;
        public ScriptUiAnchor Anchor;
        public short X, Y;
        public ushort Width, Height;
        public string Title = "";
        public List<ScriptUiWidget> Widgets = new();

        protected override void ReadPacket(BinaryReader reader)
        {
            Window = reader.ReadUInt16();
            Instance = new Guid(reader.ReadBytes(16));
            Open = reader.ReadBoolean();
            if (!Open) return;
            Anchor = (ScriptUiAnchor)reader.ReadByte();
            X = reader.ReadInt16();
            Y = reader.ReadInt16();
            Width = reader.ReadUInt16();
            Height = reader.ReadUInt16();
            Title = ReadText(reader, MaxText);
            int count = reader.ReadByte();
            if (count > MaxWidgets) throw new InvalidDataException();
            for (int i = 0; i < count; i++)
                Widgets.Add(new ScriptUiWidget(reader.ReadUInt16(), (ScriptUiKind)reader.ReadByte(),
                    reader.ReadInt16(), reader.ReadInt16(), reader.ReadUInt16(), reader.ReadUInt16(),
                    ReadText(reader, MaxText)));
        }

        public static string ReadText(BinaryReader reader, int limit)
        {
            string text = reader.ReadString();
            if (text.Length > limit) throw new InvalidDataException();
            return text;
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Window);
            writer.Write(Instance.ToByteArray());
            writer.Write(Open);
            if (!Open) return;
            writer.Write((byte)Anchor);
            writer.Write(X);
            writer.Write(Y);
            writer.Write(Width);
            writer.Write(Height);
            writer.Write(Title);
            writer.Write((byte)Widgets.Count);
            foreach (var widget in Widgets)
            {
                writer.Write(widget.Id);
                writer.Write((byte)widget.Kind);
                writer.Write(widget.X);
                writer.Write(widget.Y);
                writer.Write(widget.Width);
                writer.Write(widget.Height);
                writer.Write(widget.Text);
            }
        }
    }
}

namespace ClientPackets
{
    public sealed class ScriptUiClick : Packet
    {
        public override short Index => (short)ClientPacketIds.ScriptUiClick;

        public ushort Window, Control;
        public Guid Instance;
        public uint Sequence;

        protected override void ReadPacket(BinaryReader reader)
        {
            Window = reader.ReadUInt16();
            Control = reader.ReadUInt16();
            Instance = new Guid(reader.ReadBytes(16));
            Sequence = reader.ReadUInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Window);
            writer.Write(Control);
            writer.Write(Instance.ToByteArray());
            writer.Write(Sequence);
        }
    }
}
