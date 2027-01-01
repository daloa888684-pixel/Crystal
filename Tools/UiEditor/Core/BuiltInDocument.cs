// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using PatchConverter;

namespace UiEditor;

/// <summary>一份文件包含一个窗口的全部状态。沿用编辑器逐行撤销，解释和校验交给客户端的布局解析器。</summary>
public sealed class BuiltInDocument
{
    private readonly ScriptDocument _text;
    private readonly Func<string, Size?>? _imageSize;
    private LayoutFile _file;
    private string[] _saved;
    private byte[]? _disk;
    private string? _path;
    public BuiltInPanel Panel { get; }
    public string State { get; private set; }
    public bool SecondPage { get; private set; }
    public bool PatchPaged => _file.Find(BagLayouts.PatchState + "/窗口")?.Pages == 2;
    public bool Paged => Panel.Key == BagLayouts.File && (State == BagLayouts.State(BagLayoutKind.TwoPages)
        || State == BagLayouts.PatchState && PatchPaged);
    public bool IsDirty => !_text.Lines.SequenceEqual(_saved);
    public bool CanUndo => _text.CanUndo;
    public bool CanRedo => _text.CanRedo;
    public string Text => _text.Text;
    public IReadOnlyList<BuiltInPart> Parts { get; private set; } = [];
    public BuiltInPart Part(string key) => Parts.Single(p => p.Key == key);
    public BuiltInPart Default(string key) => Panel.Defaults(State, SecondPage, PatchPaged).Single(p => p.Key == key);
    public bool HasOverride(string key) => _file.Find($"{State}/{key}") != null;

    public BuiltInDocument(BuiltInPanel panel, string? folder = null, Func<string, Size?>? imageSize = null)
    {
        Panel = panel;
        State = panel.States[0];
        _imageSize = imageSize;
        if (folder != null) _path = Path.GetFullPath(Path.Combine(folder, panel.FileName));
        if (_path != null && File.Exists(_path))
        {
            if (new FileInfo(_path).Length > LayoutFile.MaximumBytes) throw new UserException($"{_path} 超过 256KB");
            _disk = File.ReadAllBytes(_path);
            _text = ScriptDocument.Open(_path);
            if (_text.WasGbk || _text.MixedLines.Count != 0 || _text.BrokenLines.Count != 0)
                throw new UserException($"{_path} 要用 UTF-8 保存，原文件未改动");
        }
        else
        {
            _text = ScriptDocument.FromText("\r\n");
            _text.Lines.Clear();
        }
        _saved = _text.Lines.ToArray();
        _file = Parse(_text.Lines);
        Refresh();
    }

    private LayoutFile Parse(IReadOnlyList<string> lines)
    {
        return LayoutFile.Parse(lines, (line, reason) => throw new UserException($"{Panel.FileName} 第 {line} 行，{reason}"));
    }

    public void Select(string state, bool secondPage = false)
    {
        if (!Panel.States.Contains(state)) throw new UserException("先选窗口状态");
        State = state;
        SecondPage = Paged && secondPage;
        Refresh();
    }

    public void Refresh()
    {
        _file = Parse(_text.Lines);
        if (!Paged) SecondPage = false;
        Parts = Resolve(State, SecondPage, _file);
    }

    private IReadOnlyList<BuiltInPart> Resolve(string state, bool second, LayoutFile file)
    {
        bool patchPaged = file.Find(BagLayouts.PatchState + "/窗口")?.Pages == 2;
        bool paged = state == BagLayouts.State(BagLayoutKind.TwoPages) || state == BagLayouts.PatchState && patchPaged;
        var parts = Panel.Defaults(state, second, patchPaged).ToArray();
        // 与 LayoutStore 相同，通配段和单格段按文件中的出现顺序叠加。
        string prefix = state + "/";
        foreach (var (sectionName, section) in file.Sections)
        {
            if (!sectionName.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string target = sectionName[prefix.Length..];
            bool group = target.EndsWith("[*]", StringComparison.Ordinal);
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Lock != null) continue;
                int index = -1;
                if (group)
                {
                    if (!part.Key.StartsWith(target[..^2], StringComparison.Ordinal) ||
                        !int.TryParse(part.Key.AsSpan((target.Length - 2)..^1), out index)) continue;
                }
                else if (target != part.Key) continue;
                var area = part.Bounds;
                if (part.CanChangeImage && section.Images != null)
                {
                    var numbers = section.Images.Concat(part.Images.Skip(section.Images.Length)).ToArray();
                    part = part with { Library = section.Library, Images = numbers };
                    if (section.Size == null && _imageSize?.Invoke($"{section.Library}/{numbers[0]}") is { } size)
                        area.Size = size;
                }
                if (section.Size.HasValue) area.Size = section.Size.Value;
                if (index >= 0 && section.GridOrigin.HasValue) area.Location = section.GridCell(paged ? index % 40 : index);
                else if (part.Movable && section.Location.HasValue) area.Location = section.Location.Value;
                parts[i] = part with { Bounds = area };
            }
        }
        return parts;
    }

    public void Edit(string key, Point? position = null, Size? size = null, string? image = null)
    {
        var part = Part(key);
        if (part.Lock != null) throw new UserException(part.Lock);
        if (position.HasValue && !part.Movable) throw new UserException("窗口位置由游戏或玩家决定");
        if (image != null && !part.CanChangeImage) throw new UserException(part.PictureLock ?? "这个控件不用图");
        var original = Default(key);
        var lines = new List<string>(_text.Lines);
        string section = $"{State}/{key}";
        bool grouped = key.Contains('[') && HasOverride(key[..key.IndexOf('[')] + "[*]");
        if (position is { } point && point != part.Bounds.Location)
            Set(lines, section, "位置", point == original.Bounds.Location && !grouped ? null : $"{point.X},{point.Y}");
        if (size is { } extent && extent != part.Bounds.Size)
            Set(lines, section, "大小", extent == original.Bounds.Size && !grouped && !HasPictureChange(key, image) ? null : $"{extent.Width},{extent.Height}");
        if (image != null && image != part.ImageValue)
        {
            string? value = image.Trim().Replace('，', ',');
            if (string.IsNullOrEmpty(value) || value == original.ImageValue) value = null;
            else
            {
                if (value.IndexOfAny(['\r', '\n', ';', '；']) >= 0) throw new UserException("图号里不能带换行或注释");
                var picture = Parse(["[图号]", "图=" + value]).Find("图号");
                if (!ImageStore.ClientNames.ContainsKey(picture.Library))
                    throw new UserException($"客户端没有「{picture.Library}」这个图库");
                if (picture.Images[0] < 0) throw new UserException("平常的图要写图号，-1 只能写在悬停、按下和禁用那几张");
                if (!part.Button && picture.Images.Length > 1) throw new UserException("只有按钮能填悬停、按下和禁用图");
                value = picture.Library + "," + string.Join(",", picture.Images);
            }
            Set(lines, section, "图", value);
        }
        Commit(lines, key, position == part.Bounds.Location ? null : position, size == part.Bounds.Size ? null : size);
    }

    private bool HasPictureChange(string key, string? image) =>
        image != null ? image != Default(key).ImageValue : _file.Find($"{State}/{key}")?.Images != null;

    public void Reset(string key)
    {
        if (Part(key).Lock is { } reason) throw new UserException(reason);
        var lines = new List<string>(_text.Lines);
        foreach (string field in new[] { "位置", "大小", "图" }) Set(lines, $"{State}/{key}", field, null);
        Commit(lines);
    }

    public void SetPages(bool paged)
    {
        if (Panel.Key != BagLayouts.File || State != BagLayouts.PatchState) throw new UserException("只有自带背包能选页数");
        var lines = new List<string>(_text.Lines);
        Set(lines, $"{State}/窗口", "页数", paged ? "2" : null);
        Commit(lines);
    }

    public void ArrangeCells(Point start, int columns, Size step)
    {
        if (Panel.Key != BagLayouts.File) throw new UserException("请打开背包");
        string target = State == BagLayouts.QuestState ? "QuestGrid[*]" : "Grid[*]";
        var lines = new List<string>(_text.Lines);
        Set(lines, $"{State}/{target}", "起点", $"{start.X},{start.Y}");
        Set(lines, $"{State}/{target}", "每行", columns.ToString());
        Set(lines, $"{State}/{target}", "间距", $"{step.Width},{step.Height}");
        Commit(lines);
    }

    private void Commit(List<string> lines, string? key = null, Point? position = null, Size? size = null)
    {
        if (lines.SequenceEqual(_text.Lines)) return;
        var file = Parse(lines);
        if (key != null)
        {
            var bounds = Resolve(State, SecondPage, file).Single(p => p.Key == key).Bounds;
            if (position.HasValue && bounds.Location != position || size.HasValue && bounds.Size != size)
                throw new UserException("后面的整组排列覆盖了这个控件，请把单格段放到整组段后面");
        }
        _text.Checkpoint();
        _text.Lines.Clear();
        _text.Lines.AddRange(lines);
        Refresh();
    }

    // 只换正在改的值，保留手写的全角等号、缩进、行末注释和别的状态。
    private static void Set(List<string> lines, string section, string field, string? value)
    {
        int start = -1, end = lines.Count;
        static string Data(string s)
        {
            int at = s.IndexOfAny([';', '；']);
            return at >= 0 ? s[..at] : s;
        }
        for (int i = 0; i < lines.Count; i++)
        {
            string line = Data(lines[i]).Trim();
            if (!line.StartsWith('[')) continue;
            if (start >= 0) { end = i; break; }
            if (line[1..^1].Trim() == section) start = i;
        }
        if (start < 0)
        {
            if (value == null) return;
            lines.Add($"[{section}]");
            lines.Add($"{field}={value}");
            return;
        }
        for (int i = start + 1; i < end; i++)
        {
            var data = Data(lines[i]);
            int split = data.IndexOfAny(['=', '＝']);
            if (split < 0 || data[..split].Trim() != field) continue;
            if (value != null)
            {
                int first = data.Length - data[(split + 1)..].TrimStart().Length;
                lines[i] = data[..first] + value + lines[i][data.TrimEnd().Length..];
                return;
            }
            if (lines[i].Length > data.Length) lines[i] = lines[i][data.Length..];
            else { lines.RemoveAt(i); end--; }
            if (lines.Skip(start + 1).Take(end - start - 1).All(l => string.IsNullOrWhiteSpace(Data(l))))
            {
                int cut = Data(lines[start]).Length;
                if (cut == lines[start].Length) lines.RemoveAt(start);
                else lines[start] = lines[start][cut..];
            }
            return;
        }
        if (value != null) lines.Insert(end, $"{field}={value}");
    }

    public void Undo() { _text.Undo(); Refresh(); }
    public void Redo() { _text.Redo(); Refresh(); }

    public void Validate(Size screen)
    {
        foreach (var state in Panel.States)
        {
            if (!_file.Sections.Keys.Any(k => k.StartsWith(state + "/", StringComparison.Ordinal))) continue;
            var parts = Resolve(state, false, _file);
            var area = parts[0].Bounds;
            if (area.Width > screen.Width || area.Height > screen.Height)
                throw new UserException($"「{state}」窗口超过 {screen.Width}×{screen.Height} 屏幕");
            foreach (var p in parts)
            {
                if ((!p.Button && !p.IsCell && p.Key != "ChatTextBox") || p.Lock != null || p.Key == "ItemButton2" && !p.Visible) continue;
                var b = p.Bounds;
                if (b.Width > area.Width || b.Height > area.Height || !area.Contains(b.X + b.Width / 2, b.Y + b.Height / 2))
                    throw new UserException($"「{state}」的「{p.Caption}」超出窗口，游戏里点不到");
            }
        }
    }

    public string Save(string folder, Size screen)
    {
        Validate(screen);
        var encoding = new UTF8Encoding(_text.HasBom);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(Text)];
        if (bytes.Length > LayoutFile.MaximumBytes) throw new UserException("布局文件超过 256KB");
        string path = Path.GetFullPath(Path.Combine(folder, Panel.FileName));
        bool same = string.Equals(_path, path, StringComparison.OrdinalIgnoreCase);
        if (File.Exists(path))
        {
            if (!same || _disk == null || new FileInfo(path).Length != _disk.Length || !File.ReadAllBytes(path).AsSpan().SequenceEqual(_disk))
                throw new UserException($"{path} 已存在或已被其他程序修改。请先打开它，或另选空文件夹");
            if (!IsDirty) return path;
            string folderName = Path.Combine(folder, "布局备份");
            Directory.CreateDirectory(folderName);
            string backup = Path.Combine(folderName, $"{Panel.Key}_{DateTime.Now:yyyyMMdd_HHmmss_fffffff}.txt");
            File.Copy(path, backup);
            File.WriteAllText(backup + ".tsv", $"{path}\t{_disk.Length}\t{Convert.ToHexString(SHA256.HashData(_disk))}\n");
        }
        else if (same && _disk != null) throw new UserException("原布局已被移走，请重新打开或另存");
        Directory.CreateDirectory(folder);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, same && _disk != null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        _disk = bytes;
        _path = path;
        _saved = _text.Lines.ToArray();
        return path;
    }
}
