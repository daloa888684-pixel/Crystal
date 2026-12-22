using Server.MirEnvir;

namespace Server;

public partial class SMain
{
    private ToolStripMenuItem CreateDatabaseReloadMenu()
    {
        var menu = new ToolStripMenuItem("数据库热重载");
        Add("重载物品", DatabaseCatalog.Items);
        Add("重载怪物", DatabaseCatalog.Monsters);
        Add("重载技能", DatabaseCatalog.Skills);
        menu.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripItem entry in menu.DropDownItems)
                entry.Enabled = Envir.NetworkListening;
        };
        return menu;

        void Add(string caption, DatabaseCatalog catalog)
        {
            var item = new ToolStripMenuItem(caption);
            item.Click += async (_, _) =>
            {
                item.Enabled = false;
                try
                {
                    string result = await Envir.ReloadDatabaseCatalog(catalog, EditEnvir);
                    if (!IsDisposed) MessageBox.Show(this, result, caption);
                }
                catch (Exception ex)
                {
                    if (!IsDisposed) MessageBox.Show(this, ex.Message, caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                finally
                {
                    if (!item.IsDisposed) item.Enabled = Envir.NetworkListening;
                }
            };
            menu.DropDownItems.Add(item);
        }
    }
}
