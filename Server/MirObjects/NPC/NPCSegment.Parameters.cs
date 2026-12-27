using System.Globalization;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool FileFields(string line, int count, out string[] fields, bool emptyLast = false)
    {
        fields = ScriptLangTokens(line).Skip(1).ToArray();
        if (fields.Length != count) return ScriptPoint.Reject($"需要 {count} 个参数，含空格的参数请用双引号括起");
        for (int i = 0; i < fields.Length; i++)
        {
            string field = fields[i];
            if (field.Length >= 2 && field[0] == '"' && field[^1] == '"') field = field[1..^1];
            if (field.Contains('"')) return ScriptPoint.Reject($"第 {i + 1} 个参数的引号不配对");
            fields[i] = field;
        }
        ParseArguments(fields);
        for (int i = 0; i < fields.Length; i++)
            if (string.IsNullOrWhiteSpace(fields[i]) && !(emptyLast && i == count - 1))
                return ScriptPoint.Reject($"第 {i + 1} 个参数不能为空，请核对文件名、段名、键名及变量");
        return true;
    }

    private static string DataFile(string directory, string name, bool create)
    {
        string path = Path.Combine(directory, name);
        if (string.IsNullOrWhiteSpace(Path.GetFileName(path)) || Directory.Exists(path))
            throw new InvalidDataException("文件名为空或指向目录");
        if (create)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path)) File.Open(path, FileMode.OpenOrCreate, FileAccess.Write).Dispose();
        }
        return path;
    }

    /// <summary>名单和文本命令用同一套读写：最后一行没有换行也不会接在一起，GBK 的老名单照原来的编码写回。读不了、写不了就停下这一页。</summary>
    private static bool InNameList(string path, string name) =>
        (GomTextFiles.PeekLines(path, out string error) ?? throw new IOException(error)).Any(line => GomTextFiles.SameLine(line, name));

    private static void EditNameList(string path, string name, bool add)
    {
        if (!(add ? GomTextFiles.AddLine(path, name, out string error, atomic: true) : GomTextFiles.DelLine(path, name, out error, atomic: true)))
            throw new IOException(error);
    }

    /// <summary>RANDOM n：n 次里中一次。0 照旧算中，负数按不成立。</summary>
    private static bool DrawOne(int sides) =>
        sides < 0 ? ScriptPoint.Reject("RANDOM 后面不能是负数") : Envir.Random.Next(0, sides) == 0;

    private static bool CheckCalculation(List<string> parts)
    {
        const NumberStyles number = NumberStyles.AllowDecimalPoint | NumberStyles.Integer;
        string left = parts[0], op = parts[1], right = parts[2];
        if (op is not ("=" or "==" or "<>" or "!=" or "<" or ">" or "<=" or ">="))
            return ScriptPoint.Reject("比较运算符无效");
        if (decimal.TryParse(left, number, CultureInfo.InvariantCulture, out var a) &&
            decimal.TryParse(right, number, CultureInfo.InvariantCulture, out var b))
            return Compare(op, a, b);
        if (op is "=" or "==" or "<>" or "!=") return Compare(op, left, right);
        return ScriptPoint.Reject("比较大小时两边都必须是有效的十进制数");
    }
}
