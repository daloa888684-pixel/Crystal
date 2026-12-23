namespace Server.MirObjects
{
    public partial class NPCScript
    {
        internal bool HasScriptUiPage(string key) =>
            NPCPages.Any(page => string.Equals(page.Key, key, StringComparison.OrdinalIgnoreCase));
    }
}
