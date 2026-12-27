using Server.MirDatabase;
using Server.MirEnvir;
using System.Data;

namespace Server.Database
{
    public partial class Market : Form
    {
        public Market()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            LoadMarket();
        }

        #region Load Market
        private void LoadMarket()
        {
            // 单子一直在变，到主循环里抄一份再显示。
            AuctionInfo[] listings = [];
            MainLoop.Run(this, Text, () => listings = Envir.Main.Auctions.Where(a => !a.Expired && !a.Sold).ToArray(), () => ShowListings(listings));
        }

        private void ShowListings(AuctionInfo[] activeAuctions)
        {
            // Clear existing items in the MarketListing
            MarketListing.Items.Clear();

            // Update the TotalItemsLabel with the count of active items
            TotalItemsLabel.Text = UiLocalizer.F("Total Items: {0}", activeAuctions.Length);

            // Retrieve search keyword from SearchBox and convert to lowercase for case-insensitive search
            string searchKeyword = SearchBox.Text.Trim().ToLower();
            bool filterByPlayer = FilterByPlayer.Checked;

            // Variables to track filtered player name and count
            string filteredPlayerName = string.Empty;
            int filteredPlayerItemCount = 0;

            // Apply filters based on checkboxes and search keyword
            var filteredAuctions = activeAuctions.Where(a =>
            {
                bool matchesSearch = string.IsNullOrEmpty(searchKeyword) ||
                                     (FilterByItem.Checked && a.Item?.Info?.FriendlyName.ToLower().Contains(searchKeyword) == true) ||
                                     (filterByPlayer && a.SellerInfo?.Name.ToLower().Contains(searchKeyword) == true);

                // Count items by the filtered player if the player filter is applied
                if (filterByPlayer && a.SellerInfo?.Name.ToLower() == searchKeyword)
                {
                    filteredPlayerName = a.SellerInfo.Name; // Capture exact player name for label
                    filteredPlayerItemCount++;
                }

                return matchesSearch;
            }).ToList();

            // Update TotalItemsOwnedLabel based on the player filter results
            if (filterByPlayer && !string.IsNullOrEmpty(filteredPlayerName))
            {
                TotalItemsOwnedLabel.Text = UiLocalizer.F("Total Items owned by: {0} ({1})", filteredPlayerName, filteredPlayerItemCount);
            }
            else
            {
                TotalItemsOwnedLabel.Text = UiLocalizer.T("Total Items owned by: ");
            }

            // Iterate over each filtered auction listing and add it to the MarketListing
            foreach (var listing in filteredAuctions)
            {
                // Create a new ListViewItem with the item's name or "Unknown Item" as a fallback
                ListViewItem item = new ListViewItem(listing.Item?.Info?.FriendlyName ?? "Unknown Item");

                // Add sub-items for UID, Price, Seller, and Expiry
                item.SubItems.Add(listing.AuctionID.ToString()); // Auction ID
                item.SubItems.Add(listing.Price.ToString("N0")); // Gold Price
                item.SubItems.Add(listing.SellerInfo?.Name ?? "Unknown Seller"); // Seller Name
                item.SubItems.Add(listing.ConsignmentDate.AddDays(Globals.ConsignmentLength).ToString("g"));

                // Add the item to the MarketListing
                MarketListing.Items.Add(item);
            }
        }
        #endregion

        #region Refresh Listings Button
        private void RefreshListings_Click(object sender, EventArgs e)
        {
            LoadMarket();
        }
        #endregion

        #region Expire Listings Button
        private void ExpireListingButton_Click(object sender, EventArgs e)
        {
            // Ensure an item is selected in the MarketListing
            if (MarketListing.SelectedItems.Count == 0)
            {
                MessageBox.Show("先选一单。");
                return;
            }

            // Get the selected auction ID from the ListView
            var selectedItem = MarketListing.SelectedItems[0];
            if (!ulong.TryParse(selectedItem.SubItems[1].Text, out ulong auctionId))
            {
                MessageBox.Show("这一行没有单号，请刷新。");
                return;
            }

            // Mark the listing as expired
            MainLoop.Run(this, "寄售下架", () => Envir.Main.ExpireListing(auctionId), () =>
            {
                // Refresh the MarketListing to reflect the update
                LoadMarket();

                MessageBox.Show("已下架。寄售和拍卖由卖家自己取回，个人摊位的东西已寄回给卖家。");
            });
        }
        #endregion

        #region Delete Listings Button
        private void DeleteListingButton_Click(object sender, EventArgs e)
        {
            if (MarketListing.SelectedItems.Count == 0)
            {
                MessageBox.Show("先选一单。");
                return;
            }

            var selectedItem = MarketListing.SelectedItems[0];
            if (!ulong.TryParse(selectedItem.SubItems[1].Text, out ulong auctionId))
            {
                MessageBox.Show("这一行没有单号，请刷新。");
                return;
            }

            var confirmResult = MessageBox.Show(
                "确认删除这一单？\n\n" +
                "删了不能恢复，东西和钱都不会还给卖家。已经有人出价的，会把钱寄还给出价的人。",
                "删除寄售",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            );

            if (confirmResult != DialogResult.Yes) return;

            string reason = ReasonTextBox.Text.Trim();
            MainLoop.Run(this, "删除寄售", () => Envir.Main.DeleteListing(auctionId, reason), () =>
            {
                LoadMarket();

                MessageBox.Show("寄售已删除。");
            });
        }
        #endregion
    }
}
