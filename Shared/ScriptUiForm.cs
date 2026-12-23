public static class ScriptUiForm
{
    public const ScriptUiKind Item = (ScriptUiKind)3, Progress = (ScriptUiKind)4,
        Input = (ScriptUiKind)5, Check = (ScriptUiKind)6, List = (ScriptUiKind)7;
    public const int MaxFields = 12, MaxFieldLength = 80;

    public static string CleanInput(string value) => new(value.Select(character => character switch
    {
        '<' => '＜', '>' => '＞', '|' => '｜', '\\' => '＼', '{' => '｛', '}' => '｝',
        _ when char.IsControl(character) => ' ',
        _ => character
    }).ToArray());
}

namespace ClientPackets
{
    public sealed class ScriptUiSubmit : Packet
    {
        public override short Index => (short)ClientPacketIds.ScriptUiSubmit;
        public ushort Window, Control;
        public Guid Instance;
        public uint Sequence;
        public Dictionary<ushort,string> Fields = new();

        protected override void ReadPacket(BinaryReader reader)
        {
            Window = reader.ReadUInt16();
            Instance = new Guid(reader.ReadBytes(16));
            Control = reader.ReadUInt16();
            Sequence = reader.ReadUInt32();
            int count = reader.ReadByte();
            if (count > ScriptUiForm.MaxFields) throw new InvalidDataException();
            for (int i=0;i<count;i++)
            {
                ushort field = reader.ReadUInt16();
                if (!Fields.TryAdd(field,ServerPackets.ScriptUiFrame.ReadText(reader,ScriptUiForm.MaxFieldLength)))
                    throw new InvalidDataException();
            }
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Window);
            writer.Write(Instance.ToByteArray());
            writer.Write(Control);
            writer.Write(Sequence);
            writer.Write((byte)Fields.Count);
            foreach (var field in Fields)
            {
                writer.Write(field.Key);
                writer.Write(field.Value);
            }
        }
    }
}
