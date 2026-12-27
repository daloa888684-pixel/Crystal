namespace Server
{
    public static class LogViewer
    {
        // 日志框太长时删掉最前面一段。只读的框不让删字，要先放开再锁回去。
        public static void Trim(RichTextBox viewer, int limit, int remove)
        {
            if (viewer.TextLength <= limit) return;
            int end = viewer.Text.IndexOf('\n', remove);
            bool locked = viewer.ReadOnly;
            viewer.ReadOnly = false;
            viewer.Select(0, end < 0 ? remove : end + 1);
            viewer.SelectedText = "";
            viewer.ReadOnly = locked;
        }
    }
}
