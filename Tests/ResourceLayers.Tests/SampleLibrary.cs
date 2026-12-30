using System.IO.Compression;

static class SampleLibrary
{
    public static byte[] Record(int width, int height, byte colour, bool clear = false,
        bool mask = false, bool damaged = false, bool fullSize = false)
    {
        using var record = new MemoryStream();
        using var writer = new BinaryWriter(record);
        void Layer(int w, int h, byte value, bool second)
        {
            writer.Write((short)w);
            writer.Write((short)h);
            writer.Write((short)-value);
            writer.Write((short)value);
            if (!second)
            {
                writer.Write(0);
                writer.Write(mask ? (byte)128 : (byte)0);
            }
            using var packed = new MemoryStream();
            using (var zip = new GZipStream(packed, CompressionLevel.Fastest, true))
            {
                var pixels = new byte[w * h * 4];
                if (!clear)
                {
                    pixels[0] = value;
                    pixels[3] = 255;
                    if (fullSize) pixels[^1] = 255;
                }
                zip.Write(pixels);
            }
            byte[] body = packed.ToArray();
            if (damaged) body[0] = 0;
            writer.Write(body.Length);
            writer.Write(body);
        }
        Layer(width, height, colour, false);
        if (mask) Layer(1, 2, (byte)(colour + 1), true);
        return record.ToArray();
    }

    public static string Lib(string root, string key, int count, Dictionary<int, byte[]> records, int version = 3)
    {
        string path = Path.Combine(root, key + ".Lib");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var output = new BinaryWriter(File.Create(path));
        output.Write(version);
        output.Write(count);
        if (version == 3) output.Write(0);
        long table = output.BaseStream.Position;
        var index = new int[count];
        output.Write(new byte[count * 4]);
        for (int i = 0; i < count; i++)
        {
            index[i] = (int)output.BaseStream.Position;
            output.Write(records.GetValueOrDefault(i) ?? new byte[17]);
        }
        if (version == 3)
        {
            int tail = (int)output.BaseStream.Position;
            output.Write(0);
            output.BaseStream.Position = 8;
            output.Write(tail);
        }
        output.BaseStream.Position = table;
        foreach (int position in index) output.Write(position);
        return path;
    }

    public static string Wzl(string root, string name, params int[] indices)
    {
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, name + ".wzl");
        using var output = new BinaryWriter(File.Create(file));
        using var index = new BinaryWriter(File.Create(Path.ChangeExtension(file, ".wzx")));
        int count = indices.Max() + 1;
        output.Write(new byte[64]);
        index.Write(new byte[44]);
        index.Write(count);
        for (int i = 0; i < count; i++)
        {
            if (!indices.Contains(i)) { index.Write(0); continue; }
            index.Write((int)output.BaseStream.Position);
            output.Write(7);
            output.Write((short)4);
            output.Write((short)2);
            output.Write((short)-40);
            output.Write((short)40);
            output.Write(32);
            output.Write(new byte[16]);
            output.Write(new byte[] { (byte)i, 0, 0, 255 });
            output.Write(new byte[12]);
        }
        return file;
    }
}
