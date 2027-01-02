// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace GomImportCheck;

public sealed partial class ScriptConverter
{
    private readonly Dictionary<int, string> _approvedSocketGems = [];

    private void ReadApprovedSocketGems(string? server)
    {
        if (string.IsNullOrEmpty(server)) return;
        string path = Path.Combine(server, "Configs", "EtSocketGems.txt");
        if (!File.Exists(path) || _result.Database.ItemTables.Count != 1) return;
        var source = _result.Database.ItemTables[0];
        int idField = source.Column("Idx", "ID", "编号");
        int nameField = source.Column("Name", "ItemName", "名称");
        if (idField < 0 || nameField < 0) return;

        var entries = File.ReadLines(path).Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(words => words.Length == 2 && int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
                words[1].Length > 0 && !words[1].Any(c => char.IsControl(c) || c is '"' or '<' or '>' or ';' or '%'))
            .Select(words => (Id: int.Parse(words[0], CultureInfo.InvariantCulture), Name: words[1])).ToList();
        foreach (var entry in entries)
        {
            if (entries.Count(other => other.Id == entry.Id || other.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)) != 1)
                continue;
            string id = entry.Id.ToString(CultureInfo.InvariantCulture);
            var matches = source.Rows.Where(row => row[idField].Trim() == id ||
                row[nameField].Trim().Equals(entry.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 1 && matches[0][idField].Trim() == id &&
                matches[0][nameField].Trim().Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                _approvedSocketGems.Add(entry.Id, entry.Name);
        }
    }

    private static readonly Regex SocketNotice = new(
        """^(?:SENDMSG\s+6\s+[^<>"$%\\;]+|LOCALMESSAGE\s+"[^<>"$%\\;]+"\s+SYSTEM)$""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // 收/镶或拆/发之间只可有不读取状态的个人提示。收费、变量或跨页操作仍须单独核对。
    private (string Move, int Peer)? SocketPair(ScriptPage page, int index, string first)
    {
        if (_approvedSocketGems.Count == 0 || index + 1 >= page.Lines.Count ||
            First(first).ToUpperInvariant() is not ("TAKE" or "SOCKETABLEITEM")) return null;
        var directions = page.Lines.Select(line => TextFile.StripComment(Constant(line.Text)).Trim()).ToArray();
        int act = Array.FindIndex(directions, text => text.Equals("#ACT", StringComparison.OrdinalIgnoreCase));
        if (act != index - 1 || directions.Count(text => text.Equals("#ACT", StringComparison.OrdinalIgnoreCase)) != 1)
            return null;
        int peer = index + 1;
        while (peer < directions.Length && (TextFile.Skip(directions[peer]) || SocketNotice.IsMatch(directions[peer])))
            peer++;
        if (peer >= directions.Length ||
            directions.Take(act).Any(text => text.StartsWith("#CALL", StringComparison.OrdinalIgnoreCase)) ||
            directions.Skip(peer + 1).Any(text => text.Length > 0 && text is not ("{" or "}") &&
                !text.StartsWith("#SAY", StringComparison.OrdinalIgnoreCase))) return null;
        var a = TextFile.Columns(TextFile.StripComment(first));
        var b = TextFile.Columns(directions[peer]);
        bool insert = a.Length == 3 && a[0].Equals("TAKE", StringComparison.OrdinalIgnoreCase);
        bool remove = a.Length == 11 && a[0].Equals("SOCKETABLEITEM", StringComparison.OrdinalIgnoreCase);
        if (!insert && !remove) return null;
        var socket = insert ? b : a;
        var item = insert ? a : b;
        if (item.Length != 3 || item[2] != "1" ||
            !item[0].Equals(insert ? "TAKE" : "GIVE", StringComparison.OrdinalIgnoreCase) ||
            socket.Length != 11 || !socket[0].Equals("SOCKETABLEITEM", StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(socket[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int position) ||
            position is < -1 or > 18 ||
            !int.TryParse(socket[6], NumberStyles.None, CultureInfo.InvariantCulture, out int hole) || hole > 4 ||
            !int.TryParse(socket[9], NumberStyles.None, CultureInfo.InvariantCulture, out int encoded))
            return null;

        string name = item[1].Trim('"');
        if (insert && (encoded == 0 || !_approvedSocketGems.TryGetValue(encoded - 1, out var gem) ||
                !gem.Equals(name, StringComparison.OrdinalIgnoreCase)) ||
            remove && (encoded != 0 || !_approvedSocketGems.Values.Contains(name, StringComparer.OrdinalIgnoreCase)))
            return null;

        return ($"ETSOCKETMOVE {(insert ? "IN" : "OUT")} {position} {hole} \"{name}\"", peer);
    }
}
