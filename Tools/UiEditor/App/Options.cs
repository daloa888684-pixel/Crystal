// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace UiEditor.App;

/// <summary>记住上次选的文件夹和开关。</summary>
internal sealed class Options
{
    public string DataFolder { get; set; } = "";
    public string PictureFolder { get; set; } = "";
    public string Database { get; set; } = "";
    public string Backdrop { get; set; } = "";
    public Size Screen { get; set; } = new(1024, 768);
    public bool Snap { get; set; } = true;
    public bool Grid { get; set; }

    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "雄哥界面编辑器");
    public static string Backups => Path.Combine(Folder, "备份");
    private static string FilePath => Path.Combine(Folder, "设置.json");

    public static Options Load()
    {
        try { return JsonSerializer.Deserialize<Options>(File.ReadAllText(FilePath)) ?? new Options(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new Options(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
