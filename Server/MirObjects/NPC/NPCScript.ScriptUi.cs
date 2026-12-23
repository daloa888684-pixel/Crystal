namespace Server.MirObjects
{
    public partial class NPCScript
    {
        internal bool HasScriptUiPage(string key) =>
            NPCPages.Any(page => page.SegmentList.Count > 0 &&
                string.Equals(page.Key, key, StringComparison.OrdinalIgnoreCase));
    }
}
