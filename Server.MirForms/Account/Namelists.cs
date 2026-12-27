using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Server.MirEnvir;

namespace Server.Account
{
    public partial class Namelists : Form
    {
        // 提示行（没有名单、没找到）不带 Tag，点中了也不当成名单文件。
        private string SelectedFile => NamelistView.SelectedItems.Count == 0 ? null : NamelistView.SelectedItems[0].Tag as string;

        private static void Fail(string error) => MessageBox.Show(error, "名单", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        // 和脚本读名单用同一套，认得 UTF-8 和 GBK，存回去还是原来的编码。
        private static List<string> ReadPlayers(string file)
        {
            var lines = GomTextFiles.ReadLines(file, out string error);
            if (lines == null) Fail(error);
            return lines ?? new List<string>();
        }

        public Namelists()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            UpdateNamelists();
        }

        #region Update Name List
        private void UpdateNamelists()
        {
            // Define the directory path for the Namelists folder
            string namelistsPath = Settings.NameListPath;

            // Ensure the directory exists
            if (!Directory.Exists(namelistsPath))
            {
                NamelistView.Items.Clear();
                NamelistView.Items.Add("还没有名单文件夹。");
                NamelistCount.Text = UiLocalizer.F("Namelist Count: {0}", 0);
                TotalPlayerLabel.Text = UiLocalizer.F("Total Players: {0} (In all Namelists)", 0);
                TotalUniquePlayerLabel.Text = UiLocalizer.F("Total Unique Players: {0} (In all Namelists)", 0);
                return;
            }

            // Clear the NamelistView before updating
            NamelistView.Items.Clear();

            // Track the number of namelists, total players, and unique players
            int namelistCount = 0;
            int totalPlayerCount = 0;
            HashSet<string> uniquePlayers = new HashSet<string>();

            // Iterate over each text file in the directory and subdirectories
            foreach (string filePath in Directory.GetFiles(namelistsPath, "*.txt", SearchOption.AllDirectories))
            {
                // Get the relative path from the Namelists directory
                string relativePath = Path.GetRelativePath(namelistsPath, filePath);

                // Remove the .txt extension
                relativePath = Path.ChangeExtension(relativePath, null);

                // Add the relative path to the NamelistView
                NamelistView.Items.Add(new ListViewItem(relativePath) { Tag = filePath });

                // Increment the namelist count
                namelistCount++;

                // Count players in the current file and add to totalPlayerCount
                List<string> players = ReadPlayers(filePath);
                totalPlayerCount += players.Count;

                // Add each player to the HashSet to track unique players
                foreach (string player in players)
                {
                    uniquePlayers.Add(player);
                }
            }

            // Update the labels with the total and unique counts
            NamelistCount.Text = UiLocalizer.F("Namelist Count: {0}", namelistCount);
            TotalPlayerLabel.Text = UiLocalizer.F("Total Players: {0} (In all Namelists)", totalPlayerCount);
            TotalUniquePlayerLabel.Text = UiLocalizer.F("Total Unique Players: {0} (In all Namelists)", uniquePlayers.Count);
        }

        private void NamelistView_SelectedIndexChanged(object sender, EventArgs e)
        {
            // Clear the contents of the NamelistViewBox before updating
            NamelistViewBox.Items.Clear();

            // Check if any item is selected
            if (NamelistView.SelectedItems.Count == 0) return;

            string fullPath = SelectedFile;
            if (fullPath == null) return;

            // Check if the file exists
            if (File.Exists(fullPath))
            {
                // Read all lines from the file
                List<string> lines = ReadPlayers(fullPath);

                // Check if the file is empty and display "Empty" if so, otherwise display each line as a new item
                if (lines.Count == 0)
                {
                    NamelistViewBox.Items.Add("Empty");
                }
                else
                {
                    foreach (string line in lines)
                    {
                        NamelistViewBox.Items.Add(line);
                    }
                }
            }
            else
            {
                // Display a message if the file is not found
                NamelistViewBox.Items.Add("文件不在了。");
            }
        }
        #endregion

        #region Refresh Button
        private void RefreshButton_Click(object sender, EventArgs e)
        {
            // Define the directory path for the Namelists folder
            string namelistsPath = Settings.NameListPath;

            // Ensure the directory exists
            if (!Directory.Exists(namelistsPath))
            {
                NamelistView.Items.Clear();
                NamelistView.Items.Add("还没有名单文件夹。");
                NamelistCountLabel.Text = UiLocalizer.F("Found in: {0} Namelists", 0);
                return;
            }

            // Get the player's name from FindPlayerBox
            string playerName = FindPlayerBox.Text.Trim();

            // Clear the NamelistView before updating
            NamelistView.Items.Clear();

            // If the player name is empty, reload all namelists and reset the count label
            if (string.IsNullOrEmpty(playerName))
            {
                UpdateNamelists();
                NamelistCountLabel.Text = UiLocalizer.F("Found in: {0} Namelists", 0);
                return;
            }

            // Track the count of namelists containing the player's name
            int count = 0;

            // Iterate over each text file in the directory and subdirectories
            foreach (string filePath in Directory.GetFiles(namelistsPath, "*.txt", SearchOption.AllDirectories))
            {
                // Read all lines from the current file
                List<string> lines = ReadPlayers(filePath);

                // 按整行比，不能把名字里含这几个字的人也算进来。
                if (lines.Any(line => GomTextFiles.SameLine(line, playerName)))
                {
                    // Get the relative path from the Namelists directory
                    string relativePath = Path.GetRelativePath(namelistsPath, filePath);

                    // Remove the .txt extension
                    relativePath = Path.ChangeExtension(relativePath, null);

                    // Add the relative path to the NamelistView
                    NamelistView.Items.Add(new ListViewItem(relativePath) { Tag = filePath });

                    // Increment the count of namelists containing the player's name
                    count++;
                }
            }

            // Update the NamelistCountLabel with the count of namelists containing the player
            NamelistCountLabel.Text = UiLocalizer.F("Found in: {0} Namelists", count);

            // If no files contain the player's name, add a message to the NamelistView
            if (count == 0)
            {
                NamelistView.Items.Add("没有名单里有这个人。");
            }
        }
        #endregion

        #region Delete Player Button
        private void DeletePlayerButton_Click(object sender, EventArgs e)
        {
            // Ensure an item is selected in NamelistViewBox
            if (NamelistViewBox.SelectedItems.Count == 0) return;

            // Get the selected player's name
            string playerToDelete = NamelistViewBox.SelectedItems[0].Text;

            string fullPath = SelectedFile;
            if (fullPath == null) return;

            // Read all lines from the file and remove the selected player's name
            var lines = GomTextFiles.ReadLines(fullPath, out string error);
            if (lines == null) { Fail(error); return; }
            bool removed = lines.Remove(playerToDelete);

            if (removed)
            {
                // Write updated lines back to the file
                if (!GomTextFiles.WriteLines(fullPath, lines, out error, atomic: true)) { Fail(error); return; }

                // Remove the player from the ListView display
                NamelistViewBox.Items.Remove(NamelistViewBox.SelectedItems[0]);

                // If the file becomes empty, display "Empty"
                if (lines.Count == 0)
                {
                    NamelistViewBox.Items.Add("Empty");
                }
            }
        }
        #endregion

        #region Add Player Button
        private void AddPlayerButton_Click(object sender, EventArgs e)
        {
            // Ensure a namelist is selected in NamelistView
            string fullPath = SelectedFile;
            if (fullPath == null)
            {
                MessageBox.Show("先选一份名单。");
                return;
            }

            // Prompt for the player's name
            string playerName = Microsoft.VisualBasic.Interaction.InputBox("角色名：", "加人", "");

            // Check if the input was empty
            if (string.IsNullOrWhiteSpace(playerName))
            {
                MessageBox.Show("角色名不能空。");
                return;
            }

            playerName = playerName.Trim();

            // Read all lines from the file to check if the player is already listed
            var lines = GomTextFiles.ReadLines(fullPath, out string error);
            if (lines == null) { Fail(error); return; }
            if (lines.Any(line => GomTextFiles.SameLine(line, playerName)))
            {
                MessageBox.Show("这个人已经在名单里。");
                return;
            }

            // Add the player to the file and update the ListView display
            lines.Add(playerName);
            if (!GomTextFiles.WriteLines(fullPath, lines, out error, atomic: true)) { Fail(error); return; }

            // Refresh NamelistViewBox to display the new player if the current namelist is selected
            if (NamelistViewBox.Items.Count == 1 && NamelistViewBox.Items[0].Text == "Empty")
            {
                NamelistViewBox.Items.Clear();
            }
            NamelistViewBox.Items.Add(playerName);
        }
        #endregion

        #region Create Namelist Button
        private void CreateNamelistButton_Click(object sender, EventArgs e)
        {
            // Prompt for the namelist name
            string namelistName = Microsoft.VisualBasic.Interaction.InputBox("新名单的名字：", "新建名单", "");

            // Check if the input was empty
            if (string.IsNullOrWhiteSpace(namelistName))
            {
                MessageBox.Show("名单名字不能空。");
                return;
            }

            namelistName = namelistName.Trim();
            if (namelistName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || namelistName.StartsWith('.'))
            {
                MessageBox.Show("名单名字里不能有 \\ / : * ? \" < > | 这些字符，也不能用点开头。");
                return;
            }

            // Define the full path for the new namelist file
            string namelistsPath = Settings.NameListPath;
            string fullPath = Path.Combine(namelistsPath, namelistName + ".txt");

            // Check if the file already exists
            if (File.Exists(fullPath))
            {
                MessageBox.Show("已经有同名的名单。");
                return;
            }

            // Create the new namelist file
            try
            {
                Directory.CreateDirectory(namelistsPath);
                using (new FileStream(fullPath, FileMode.CreateNew)) { }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Fail(error.Message);
                return;
            }

            // Update the NamelistView to include the new namelist
            UpdateNamelists();
        }
        #endregion

        #region Delete Namelist Button
        private void DeleteNamelistButton_Click(object sender, EventArgs e)
        {
            // Ensure a namelist is selected in NamelistView
            string fullPath = SelectedFile;
            if (fullPath == null)
            {
                MessageBox.Show("先选要删的名单。");
                return;
            }

            // Get the selected namelist's relative path
            string relativePath = NamelistView.SelectedItems[0].Text;

            // Confirm deletion
            var confirmResult = MessageBox.Show($"确认删掉名单「{relativePath}」？",
                                                 "删除名单",
                                                 MessageBoxButtons.YesNo,
                                                 MessageBoxIcon.Warning);

            if (confirmResult == DialogResult.Yes)
            {
                // Check if the file exists before attempting to delete
                if (File.Exists(fullPath))
                {
                    try { File.Delete(fullPath); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Fail(error.Message); return; }
                    UpdateNamelists(); // Refresh the NamelistView to reflect deletion
                }
                else
                {
                    MessageBox.Show("名单文件不在了。");
                }
            }
        }
        #endregion
    }
}