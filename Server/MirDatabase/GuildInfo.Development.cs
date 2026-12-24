namespace Server.MirDatabase
{
    public partial class GuildInfo
    {
        // Optional guild file trailer. Existing guild files have no trailer.
        private const uint DevelopmentMarker = 0x31564447;
        private readonly int[] _development = new int[4];

        internal static int GetDevelopmentIndex(string command, bool check)
        {
            if (command.StartsWith("CHECK", StringComparison.Ordinal) != check) return -1;
            return (check ? command.AsSpan(5) : command.AsSpan()) switch
            {
                "GUILDBUILDPOINT" => 0,
                "GUILDAURAEPOINT" => 1,
                "GUILDSTABILITYPOINT" => 2,
                "GUILDFLOURISHPOINT" => 3,
                _ => -1,
            };
        }

        internal int GetDevelopment(int index) => _development[index];

        internal void AdjustDevelopment(int index, int change)
        {
            int next = (int)Math.Clamp((long)_development[index] + change, 0, int.MaxValue);
            if (_development[index] == next) return;
            _development[index] = next;
            NeedSave = true;
        }

        private void ReadDevelopment(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            if (stream.Length - stream.Position < sizeof(uint) + sizeof(int) * _development.Length) return;
            long start = stream.Position;
            if (reader.ReadUInt32() != DevelopmentMarker)
            {
                stream.Position = start;
                return;
            }
            for (int i = 0; i < _development.Length; i++)
                _development[i] = Math.Max(0, reader.ReadInt32());
        }

        private void WriteDevelopment(BinaryWriter writer)
        {
            if (_development.All(value => value == 0)) return;
            writer.Write(DevelopmentMarker);
            foreach (int value in _development) writer.Write(value);
        }
    }
}
