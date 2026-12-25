namespace Server
{
    public partial class GameShop
    {
        private void ArrangeShopPages(TableLayoutPanel filters)
        {
            var tabs = new TabControl { Name = "GameShopPages" };
            var products = new TabPage("商品与价格") { Padding = new Padding(8) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var catalog = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            catalog.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            catalog.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            ShopItemsView.Dock = DockStyle.Fill;
            catalog.Controls.Add(filters, 0, 0);
            catalog.Controls.Add(ShopItemsView, 0, 1);
            layout.Controls.Add(catalog, 0, 0);

            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(5) };
            var editor = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2 };
            editor.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            editor.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var detailSize = ItemDetails_gb.Size;
            ItemDetails_gb.MinimumSize = detailSize;
            ItemDetails_gb.Dock = DockStyle.Top;
            groupBox3.Dock = DockStyle.Top;
            editor.Controls.Add(ItemDetails_gb, 0, 0);
            editor.Controls.Add(groupBox3, 0, 1);
            scroller.Controls.Add(editor);
            layout.Controls.Add(scroller, 1, 0);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            actions.Controls.AddRange([Add_Button, Remove_button, ExportButton, ServerLog_button]);
            layout.Controls.Add(actions, 0, 1);
            layout.SetColumnSpan(actions, 2);
            products.Controls.Add(layout);
            tabs.TabPages.Add(products);

            var tips = new ToolTip { ShowAlways = true };
            Disposed += (_, _) => tips.Dispose();
            var reference = new TabPage("外观与购买");
            M2OptionLayout.ArrangePage(reference,
                [M2OptionLayout.UnavailableGroup(tips, "商城专用外观", "特效起始编号", "特效图片数量"),
                 M2OptionLayout.UnavailableGroup(tips, "商城专用说明", "商品功能说明", "商品专属描述")],
                [BuildPurchaseSettings(), M2OptionLayout.Group("通用物品说明",
                    (null, new Label { Text = "物品通用说明在物品信息中维护。", AutoSize = true }))]);
            tabs.TabPages.Add(reference);

            Controls.Add(tabs);
            M2OptionLayout.ArrangeWindow(this, tabs, new Size(1120, 600), new Size(990, 515));
        }

        private Control BuildPurchaseSettings()
        {
            var seconds = new NumericUpDown { Name = "GameShopBuyIntervalSeconds", Maximum = 300, Value = Settings.GameShopBuyIntervalSeconds };
            var fixedPrices = new TextBox { Name = "GameShopFixedPriceIds", Text = Settings.GameShopFixedPriceIds };
            var save = new Button { Name = "SavePurchaseInterval", Text = "保存购买设置", AutoSize = true };
            var status = new Label { AutoSize = true };
            save.Click += (_, _) =>
            {
                try
                {
                    if (!Settings.TryReadShopFixedPriceIds(fixedPrices.Text, out var ids))
                    {
                        status.Text = "商品编号只能填写正整数，用逗号分隔。";
                        return;
                    }

                    Settings.ApplySetup(() =>
                    {
                        Settings.GameShopBuyIntervalSeconds = (int)seconds.Value;
                        Settings.GameShopFixedPriceIds = string.Join(",", ids.Order());
                    });
                    status.Text = "设置已保存，固定价格改动在重新登录后应用到商城列表。";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    status.Text = "保存失败：" + error.Message;
                }
            };
            return M2OptionLayout.Group("购买设置（默认值待调）", ("购买间隔秒数（0 无额外限制）", seconds),
                ("固定价商品编号（逗号分隔）", fixedPrices), (null, save), (null, status));
        }
    }
}
