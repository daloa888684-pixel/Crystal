namespace Server.MirForms;

/// <summary>空壳：搬入时文件路径直接给，不弹选择窗口。</summary>
internal sealed class OpenFileDialog
{
    public string Filter = "", FileName = "";
    public string[] FileNames = [];
    public bool Multiselect;
    public void ShowDialog() => throw new NotSupportedException("搬入工具不弹窗口");
}

internal static class SMain
{
    public static void Enqueue(string text) => MessageQueue.Instance.Enqueue(text);
}
