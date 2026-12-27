using CustomFormControl;
using Server.Account;
using Server.Database;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirForms.Systems;
using Server.MirObjects;
using Server.Systems;
using System.Collections;

namespace Server
{
    public partial class SMain : Form
    {
        public static Envir Envir => Envir.Main;

        public static Envir EditEnvir => Envir.Edit;

        protected static MessageQueue MessageQueue => MessageQueue.Instance;

        public SMain()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            ApplyM2Layout();

            AutoResize();
        }

        private void AutoResize()
        {
            int columnCount = PlayersOnlineListView.Columns.Count;
            int availableWidth = PlayersOnlineListView.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            if (availableWidth <= 0) return;

            foreach (ColumnHeader column in PlayersOnlineListView.Columns)
            {
                column.Width = availableWidth / (columnCount - 1);
            }

            indexHeader.Width = 2;
        }

        public class ListViewItemComparer : IComparer // For Players Online tab level sorting
        {
            private int col;
            private SortOrder order;

            public ListViewItemComparer(int column, SortOrder order)
            {
                col = column;
                this.order = order;
            }

            public int Compare(object x, object y)
            {
                ListViewItem itemX = x as ListViewItem;
                ListViewItem itemY = y as ListViewItem;

                string stringX = itemX?.SubItems[col].Text ?? "";
                string stringY = itemY?.SubItems[col].Text ?? "";

                int result;

                if (col == 2)
                {
                    int intX = 0, intY = 0;
                    int.TryParse(stringX, out intX);
                    int.TryParse(stringY, out intY);

                    result = intX.CompareTo(intY);
                }
                else
                {
                    result = String.Compare(stringX, stringY);
                }

                if (order == SortOrder.Descending)
                    result = -result;

                return result;
            }
        }

        public static void Enqueue(Exception ex)
        {
            MessageQueue.Enqueue(ex);
        }

        public static void EnqueueDebugging(string msg)
        {
            MessageQueue.EnqueueDebugging(msg);
        }

        public static void EnqueueChat(string msg)
        {
            MessageQueue.EnqueueChat(msg);
        }

        public static void Enqueue(string msg)
        {
            MessageQueue.Enqueue(msg);
        }

        private void configToolStripMenuItem_Click(object sender, EventArgs e)
        {

        }

        private string _lastTickError;

        private void InterfaceTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                UpdateM2Status();
                UpdateConnectionPage();

                UpdateClassifiedLog();
                while (!MessageQueue.MessageLog.IsEmpty)
                {
                    string message;

                    if (!MessageQueue.MessageLog.TryDequeue(out message)) continue;

                    AppendLogLine(LogTextBox, message);
                }

                while (!MessageQueue.DebugLog.IsEmpty)
                {
                    string message;

                    if (!MessageQueue.DebugLog.TryDequeue(out message)) continue;

                    AppendLogLine(DebugLogTextBox, message);
                }

                while (!MessageQueue.ChatLog.IsEmpty)
                {
                    string message;

                    if (!MessageQueue.ChatLog.TryDequeue(out message)) continue;

                    AppendLogLine(ChatLogTextBox, message);
                }

                ProcessPlayersOnlineTab(false);
                ProcessGuildViewTab(false);
                _lastTickError = null;
            }
            catch (Exception ex)
            {
                // 每秒都会再来一次，弹框会一个压一个。写进日志，同样的错只写一回。
                if (_lastTickError == ex.Message) return;
                _lastTickError = ex.Message;
                Enqueue(ex);
            }
        }

        private ListViewItem CreateListView(CharacterInfo character)
        {
            ListViewItem ListItem = new ListViewItem(character.Index.ToString()) { Tag = character };

            ListItem.SubItems.Add(character.Name);
            ListItem.SubItems.Add(character.Level.ToString());
            ListItem.SubItems.Add(UiLocalizer.T(character.Class.ToString()));
            ListItem.SubItems.Add(character.Gender == MirGender.Male ? "男" : "女");

            string mapName = MapInfo.GetMapTitleByIndex(character.CurrentMapIndex);
            ListItem.SubItems.Add($"{mapName}");

            return ListItem;
        }

        private void ProcessPlayersOnlineTab(bool forced = false)
        {
            // 主循环随时在加减在线的人，先抄一份。
            var online = Envir.Players.ToArray().Where(player => player?.Info != null).Select(player => player.Info).ToArray();
            if (!forced && PlayersOnlineListView.Items.Count == online.Length &&
                PlayersOnlineListView.Items.Cast<ListViewItem>().Select(row => row.Tag).ToHashSet().SetEquals(online)) return;

            PlayersOnlineListView.BeginUpdate();
            try
            {
                PlayersOnlineListView.Items.Clear();
                PlayersOnlineListView.Items.AddRange(online.Select(CreateListView).ToArray());
            }
            finally
            {
                PlayersOnlineListView.EndUpdate();
            }
        }

        private void startServerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Envir.Start();
        }

        // 开着服时先问一句。默认选「否」，误点不会停服。
        private bool ConfirmStop(string action) => !Envir.Running ||
            MessageBox.Show(this, $"当前在线 {Envir.Players.Count} 人，确定{action}？", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        private void stopServerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (!ConfirmStop("停止服务端")) return;
            Envir.Stop();
            Envir.MonsterCount = 0;
        }

        internal static bool ClosedByPerson { get; private set; } = true;

        private void SMain_FormClosing(object sender, FormClosingEventArgs e)
        {
            // 只有人点关闭才问（UserClosing）。系统关机、更新脚本、看门程序请窗口关闭时是别的原因，直接存盘停服。
            ClosedByPerson = e.CloseReason == CloseReason.UserClosing;
            if (ClosedByPerson && !ConfirmStop("停止服务端并退出"))
            {
                e.Cancel = true;
                return;
            }
            Envir.Stop();
        }

        private void closeServerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void itemInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ItemInfoForm form = new ItemInfoForm();

            form.ShowDialog();
        }

        private void monsterInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MonsterInfoForm form = new MonsterInfoForm();

            form.ShowDialog();
        }

        private void nPCInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            NPCInfoForm form = new NPCInfoForm();

            form.ShowDialog();
        }

        private void balanceConfigToolStripMenuItem_Click(object sender, EventArgs e)
        {
            BalanceConfigForm form = new BalanceConfigForm();

            form.ShowDialog();
        }

        private void questInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            QuestInfoForm form = new QuestInfoForm();

            form.ShowDialog();
        }

        private void serverToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ConfigForm form = new ConfigForm();

            form.ShowDialog();
        }

        private void balanceToolStripMenuItem_Click(object sender, EventArgs e)
        {
            BalanceConfigForm form = new BalanceConfigForm();

            form.ShowDialog();
        }

        private void accountToolStripMenuItem_Click(object sender, EventArgs e)
        {
            AccountInfoForm form = new AccountInfoForm();

            form.ShowDialog();
        }

        private void mapInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MapInfoForm form = new MapInfoForm();

            form.ShowDialog();
        }

        private void itemInfoToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            ItemInfoForm form = new ItemInfoForm();

            form.ShowDialog();
        }

        private void monsterInfoToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            MonsterInfoForm form = new MonsterInfoForm();

            form.ShowDialog();
        }

        private void nPCInfoToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            NPCInfoForm form = new NPCInfoForm();

            form.ShowDialog();
        }

        private void questInfoToolStripMenuItem_Click_1(object sender, EventArgs e)
        {
            QuestInfoForm form = new QuestInfoForm();

            form.ShowDialog();
        }

        private void dragonSystemToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DragonInfoForm form = new DragonInfoForm();

            form.ShowDialog();
        }

        private void miningToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MiningInfoForm form = new MiningInfoForm();

            form.ShowDialog();
        }

        private void guildsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            GuildInfoForm form = new GuildInfoForm();

            form.ShowDialog();
        }

        private void fishingToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(0);

            form.ShowDialog();
        }

        private void GlobalMessageButton_Click(object sender, EventArgs e)
        {
            if (GlobalMessageTextBox.Text.Length < 1) return;

            string text = GlobalMessageTextBox.Text;
            MainLoop.Run(this, "全服公告", () =>
            {
                foreach (var player in Envir.Players) player.ReceiveChat(text, ChatType.Announcement);
            });

            EnqueueChat(GlobalMessageTextBox.Text);
            GlobalMessageTextBox.Text = string.Empty;
        }

        private void PlayersOnlineListView_DoubleClick(object sender, EventArgs e)
        {
            CustomFormControl.ListViewNF list = (CustomFormControl.ListViewNF)sender;

            if (list.SelectedItems.Count > 0)
            {
                ListViewItem item = list.SelectedItems[0];
                string index = item.SubItems[0].Text;

                if (Envir.GetPlayer(Convert.ToUInt32(index)) == null)
                {
                    MessageBox.Show(this, "这个人已经下线了。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                PlayerInfoForm form = new PlayerInfoForm(Convert.ToUInt32(index));

                if (!form.IsDisposed) form.ShowDialog();
            }
        }

        private void PlayersOnlineListView_ColumnWidthChanging(object sender, ColumnWidthChangingEventArgs e)
        {
            e.Cancel = true;
            e.NewWidth = PlayersOnlineListView.Columns[e.ColumnIndex].Width;
        }

        private void mailToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(1);

            form.ShowDialog();
        }

        private void goodsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(2);

            form.ShowDialog();
        }

        private void relationshipToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(4);

            form.ShowDialog();
        }

        private void refiningToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(3);

            form.ShowDialog();
        }

        private void mentorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(5);

            form.ShowDialog();
        }

        private void magicInfoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MagicInfoForm form = new MagicInfoForm();
            form.ShowDialog();
        }

        private void SMain_Load(object sender, EventArgs e)
        {
            var loaded = EditEnvir.LoadDB();

            if (loaded)
            {
                Envir.Start();
            }

            AutoResize();
        }

        private void gemToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(6);

            form.ShowDialog();
        }

        private void conquestToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ConquestInfoForm form = new ConquestInfoForm();

            form.ShowDialog();
        }

        private void rebootServerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (ConfirmStop("重启服务端")) Envir.Reboot();
        }

        private void respawnsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(7);

            form.ShowDialog();
        }

        private void monsterTunerToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (!SMain.Envir.Running)
            {
                MessageBox.Show("需先启动服务端才能调整怪物。", "怪物调整",
                MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
                return;
            }

            MonsterTunerForm form = new MonsterTunerForm();

            form.ShowDialog();
        }

        private void gameshopToolStripMenuItem_Click(object sender, EventArgs e)
        {
            GameShop form = new GameShop();
            form.ShowDialog();
        }

        private void itemNEWToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ItemInfoFormNew form = new ItemInfoFormNew();

            form.ShowDialog();
        }

        private void monsterExperimentalToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MonsterInfoFormNew form = new MonsterInfoFormNew();

            form.ShowDialog();
        }

        private void dropBuilderToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MirForms.DropBuilder.DropGenForm GenForm = new MirForms.DropBuilder.DropGenForm();

            GenForm.ShowDialog();
        }

        private void clearBlockedIPsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Envir.ClearAddressRestrictions();
        }

        private void nPCsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MainLoop.Run(this, "重读脚本", Envir.ReloadNPCs);
        }

        private void dropsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MainLoop.Run(this, "重读爆率", Envir.ReloadDrops);
        }

        private void lineMessageToolStripMenuItem_Click(object sender, EventArgs e)
        {
            MainLoop.Run(this, "重读公告", () =>
            {
                Envir.ReloadLineMessages();
                SmallGameConfigs.ReloadNotices();
            });
        }

        #region Guild View Tab
        public void ProcessGuildViewTab(bool forced = false)
        {
            if (GuildListView.Items.Count != Envir.GuildList.Count || forced == true)
            {
                GuildListView.Items.Clear();

                foreach (GuildInfo guild in Envir.GuildList.ToArray())
                {
                    ListViewItem tempItem = new ListViewItem(guild.GuildIndex.ToString()) { Tag = this };

                    tempItem.SubItems.Add(guild.Name);

                    if (guild.Ranks.Count > 0 && guild.Ranks[0].Members.Count > 0)
                    {
                        tempItem.SubItems.Add(guild.Ranks[0].Members[0].Name);
                    }
                    else
                    {
                        tempItem.SubItems.Add("已删除");
                        tempItem.ForeColor = Color.Red;
                    }

                    tempItem.SubItems.Add($"{guild.Membercount}/{guild.MemberCap}");
                    tempItem.SubItems.Add(guild.Level.ToString());
                    tempItem.SubItems.Add($"{guild.Gold}");
                    tempItem.SubItems.Add(guild.HasGT ? guild.GTRent.ToString() : "无");

                    GuildListView.Items.Add(tempItem);
                }
            }
        }

        private void GuildListView_DoubleClick(object sender, EventArgs e)
        {
            ListViewNF list = (ListViewNF)sender;

            if (list.SelectedItems.Count <= 0) return;

            ListViewItem item = list.SelectedItems[0];
            int index = Int32.Parse(item.Text);

            GuildObject Guild = Envir.GetGuild(index);
            if (Guild == null)
            {
                MessageBox.Show(this, "这个行会已经不在了。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            GuildItemForm form = new GuildItemForm
            {
                GuildName = Guild.Name,
                Guild = Guild,
                main = this,
            };

            form.SetMemberCount(Guild.Info.Membercount, Guild.Info.MemberCap);
            form.SetGuildNotice(Guild.Info.Notice);
            form.SetBuffList(Guild.Info.BuffList, Settings.Guild_BuffList);
            form.SetGuildPoints(Guild.Info.SparePoints);
            form.SetGuildExperience(Guild.Info.Experience);

            foreach (var i in Guild.StoredItems)
            {
                if (i == null) continue;
                ListViewItem tempItem = new ListViewItem(i.Item.UniqueID.ToString()) { Tag = this };

                CharacterInfo character = Envir.GetCharacterInfo((int)i.UserId);
                if (character != null)
                    tempItem.SubItems.Add(character.Name);
                else if (i.UserId == -1)
                    tempItem.SubItems.Add("Server");
                else
                    tempItem.SubItems.Add("Unknown");

                tempItem.SubItems.Add(i.Item.FriendlyName);
                tempItem.SubItems.Add(i.Item.Count.ToString());
                tempItem.SubItems.Add(i.Item.CurrentDura + "/" + i.Item.MaxDura);

                form.GuildItemListView.Items.Add(tempItem);
            }

            foreach (var r in Guild.Ranks)
                foreach (var m in r.Members)
                {
                    ListViewItem tempItem = new ListViewItem(m.Name) { Tag = this };
                    tempItem.SubItems.Add(r.Name);
                    form.MemberListView.Items.Add(tempItem);
                }
            form.SetGuildRanks(Guild.Ranks);

            form.ShowDialog();
        }
        #endregion

        private void MainTabs_SelectedIndexChanged(object sender, EventArgs e)
        {
            ProcessPlayersOnlineTab(true);
            ProcessGuildViewTab(true);
        }

        private void heroesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SystemInfoForm form = new SystemInfoForm(8);

            form.ShowDialog();
        }

        private void CharacterToolStripMenuItem_Click(object sender, EventArgs e)
        {
            CharacterInfoForm form = new CharacterInfoForm();

            form.ShowDialog();
        }

        private void recipeToolStripMenuItem_Click(object sender, EventArgs e)
        {
            RecipeInfoForm form = new RecipeInfoForm();

            form.ShowDialog();
        }

        private void accountsToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            AccountInfoForm form = new AccountInfoForm();

            form.ShowDialog();
        }

        private void marketToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Market form = new Market();

            form.ShowDialog();
        }

        private void namelistsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Namelists form = new Namelists();

            form.ShowDialog();
        }

        private int sortColumn = -1;
        private void PlayersOnlineListView_ColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (e.Column != sortColumn)
            {
                sortColumn = e.Column;
                PlayersOnlineListView.Sorting = SortOrder.Ascending;
            }
            else
            {
                PlayersOnlineListView.Sorting =
                    PlayersOnlineListView.Sorting == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            }

            PlayersOnlineListView.ListViewItemSorter = new ListViewItemComparer(sortColumn, PlayersOnlineListView.Sorting);

            PlayersOnlineListView.Sort();
        }
    }
}
