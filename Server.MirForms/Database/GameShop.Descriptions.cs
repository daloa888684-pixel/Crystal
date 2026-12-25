using System.Text.Json;
using Server.MirEnvir;

namespace Server;

public partial class GameShop
{
    private Control BuildDescriptionSettings(TabPage page)
    {
        GameShopDescriptions.Load();
        var enabled = new CheckBox { Name = "EnableProductDescriptions", Text = "启用商品专属说明", AutoSize = true, Checked = GameShopDescriptions.Enabled };
        var items = new ComboBox { Name = "DescriptionProduct", DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        var description = new TextBox
        {
            Name = "DescriptionText", Width = 260, Height = 72, MaxLength = GameShopDescriptions.MaxLength,
            Multiline = true, ScrollBars = ScrollBars.Vertical
        };
        var save = new Button { Name = "SaveProductDescription", Text = "保存说明", AutoSize = true };
        var status = new Label { AutoSize = true, MaximumSize = new Size(350, 0) };

        GameShopItem Selected() => (items.SelectedItem as DescriptionProduct)?.Item;

        void ListProducts()
        {
            var selected = Selected();
            var options = Envir.GameShopList.OrderBy(item => item.GIndex).Select(item => new DescriptionProduct(item)).ToArray();
            items.Items.Clear();
            items.Items.AddRange(options);
            if (options.Length > 0)
            {
                int index = Array.FindIndex(options, option => option.Item == selected);
                items.SelectedIndex = Math.Max(0, index);
            }
        }

        page.Enter += (_, _) => ListProducts();
        items.SelectedIndexChanged += (_, _) =>
        {
            var item = Selected();
            description.Enabled = item != null;
            description.Text = GameShopDescriptions.Get(item, includeDisabled: true);
        };
        save.Click += (_, _) =>
        {
            try
            {
                GameShopDescriptions.Update(enabled.Checked, Selected(), description.Text);
                status.Text = "已保存。角色重新登录后读取新说明。";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or JsonException)
            {
                status.Text = $"商品说明未保存。{error.Message}";
            }
        };
        ListProducts();
        description.Enabled = Selected() != null;
        return M2OptionLayout.Group("商城专用说明（默认值待调）",
            (null, enabled), ("商品", items), ("商品说明", description), (null, save), (null, status));
    }

    private sealed record DescriptionProduct(GameShopItem Item)
    {
        public override string ToString() => $"{Item.GIndex} {Item.Info?.FriendlyName ?? Item.ItemIndex.ToString()}";
    }
}
