using System.Text;

namespace Server.MirEnvir;

// 每个窗口单独记住打开时的内容。文件不存在与文件为空是两种状态。
public sealed class EditorFile
{
    private readonly string file;
    private byte[] original;

    public EditorFile(string path)
    {
        file = Path.GetFullPath(path);
        original = Read();
    }

    private byte[] Read()
    {
        try { return File.ReadAllBytes(file); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public string Text()
    {
        if (original == null) return "";
        using var reader = new StreamReader(new MemoryStream(original), new UTF8Encoding(false, true), true);
        return reader.ReadToEnd();
    }

    public void Check(string path)
    {
        byte[] current = Read();
        if (!string.Equals(file, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) ||
            (current == null) != (original == null) || !current.AsSpan().SequenceEqual(original))
            throw new IOException($"{Path.GetFileName(file)} 已被别处修改，未覆盖。请重新打开后再保存。");
    }

    public void Write(string path, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (original != null && original.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()))
            bytes = Encoding.UTF8.GetPreamble().Concat(bytes).ToArray();
        Write(path, bytes);
    }

    public void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            Check(path);
            File.Move(temp, file, overwrite: original != null);
            original = bytes;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
