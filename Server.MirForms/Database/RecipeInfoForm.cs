using Server.Database;
using System;
using System.IO;
using System.Windows.Forms;

namespace Server.Database
{
    public partial class RecipeInfoForm : Form
    {
        private readonly TextBox _recipeSearch;
        private string currentFilePath;
        private RecipeDocument document;
        private string[] recipeNames = Array.Empty<string>();
        private bool refreshingRecipeList;
        private bool isModified = false;
        private bool _ignoreItemSelectionEvent = false;
        private bool creating; // 点了新建，还没选成品

        public RecipeInfoForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);

            DatabaseEditorText.Format<string>(RecipeList, DatabaseEditorText.Item);
            foreach (var combo in new[] { ItemComboBox, Tool1ComboBox, Tool2ComboBox, Tool3ComboBox,
                IngredientName1ComboBox, IngredientName2ComboBox, IngredientName3ComboBox, IngredientName4ComboBox,
                IngredientName5ComboBox, IngredientName6ComboBox })
                DatabaseEditorText.Format<string>(combo, DatabaseEditorText.Item);

            foreach (var combo in new[] { Tool1ComboBox, Tool2ComboBox, Tool3ComboBox,
                IngredientName1ComboBox, IngredientName2ComboBox, IngredientName3ComboBox, IngredientName4ComboBox,
                IngredientName5ComboBox, IngredientName6ComboBox })
                combo.SelectionChangeCommitted += (_, _) => isModified = true;

            foreach (var input in new[] { CraftAmountTextBox, ChanceTextBox, GoldTextBox,
                IngredientAmount1TextBox, IngredientAmount2TextBox, IngredientAmount3TextBox,
                IngredientAmount4TextBox, IngredientAmount5TextBox, IngredientAmount6TextBox,
                IngredientDura1TextBox, IngredientDura2TextBox, IngredientDura3TextBox,
                IngredientDura4TextBox, IngredientDura5TextBox, IngredientDura6TextBox })
                input.TextChanged += (_, _) =>
                {
                    if (!_ignoreItemSelectionEvent) isModified = true;
                };

            _recipeSearch = DatabaseEditorText.AddSearchBox(RecipeList);
            _recipeSearch.TextChanged += (_, _) => FindRecipe();
            _recipeSearch.AccessibleName = "配方搜索";
            _recipeSearch.PlaceholderText = "搜索配方";
            _recipeSearch.KeyDown += (_, args) =>
            {
                if (args.KeyCode != Keys.Enter || RecipeList.Items.Count == 0) return;
                RecipeList.SelectedIndex = 0;
                args.SuppressKeyPress = true;
            };
        }

        #region Form Load
        private void RecipeInfoForm_Load(object sender, EventArgs e)
        {
            ItemComboBox.SelectedIndex = -1;
            if (Directory.Exists(Settings.RecipePath))
                RefreshRecipes();
            else
                MessageBox.Show(UiLocalizer.T("The recipe directory does not exist."), UiLocalizer.T("Directory Error"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);

            LoadItemsIntoComboBox();
            UpdateRecipeCount();
        }

        private void RefreshRecipes()
        {
            recipeNames = Directory.EnumerateFiles(Settings.RecipePath, "*.txt")
                .Select(Path.GetFileNameWithoutExtension).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            FindRecipe();
        }

        private void FindRecipe()
        {
            refreshingRecipeList = true;
            RecipeList.BeginUpdate();
            try
            {
                string selected = Path.GetFileNameWithoutExtension(currentFilePath);
                string search = _recipeSearch.Text.Trim();
                RecipeList.Items.Clear();
                var matches = recipeNames.Where(name => DatabaseEditorText.Matches(DatabaseEditorText.Item(name), search));
                RecipeList.Items.AddRange(matches.Cast<object>().ToArray());
                if (selected != null && RecipeList.Items.Contains(selected)) RecipeList.SelectedItem = selected;
            }
            finally
            {
                RecipeList.EndUpdate();
                refreshingRecipeList = false;
            }
        }
        #endregion

        #region Recipe Count
        private void UpdateRecipeCount()
        {
            RecipeCountLabel.Text = UiLocalizer.F("Recipe Count: {0}", recipeNames.Length);
        }
        #endregion

        #region Recipe List Index Changed
        private void RecipeList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (refreshingRecipeList || RecipeList.SelectedItem is not string choice ||
                choice == Path.GetFileNameWithoutExtension(currentFilePath)) return;
            if (!SavePendingRecipe() || !LoadRecipe(choice)) FindRecipe();
        }
        #endregion

        #region Load Recipes
        private bool LoadRecipe(string recipeName)
        {
            string file = Path.GetFullPath(Path.Combine(Settings.RecipePath, recipeName + ".txt"));
            try
            {
                var loaded = new RecipeDocument(file);
                var tools = loaded.ReadEntries("Tools", 3);
                var ingredients = loaded.ReadEntries("Ingredients", 6);
                string amount = loaded.ReadSetting("Amount");
                string chance = loaded.ReadSetting("Chance");
                string gold = loaded.ReadSetting("Gold");

                _ignoreItemSelectionEvent = true;
                try
                {
                    CraftAmountTextBox.Text = amount;
                    ChanceTextBox.Text = chance;
                    GoldTextBox.Text = gold;
                    var toolFields = ToolFields();
                    for (int i = 0; i < toolFields.Length; i++)
                        SelectStoredItem(toolFields[i], i < tools.Length ? tools[i] : null, true);
                    var ingredientFields = IngredientFields();
                    for (int i = 0; i < ingredientFields.Length; i++)
                    {
                        var (name, count, durability) = ingredientFields[i];
                        string[] parts = i < ingredients.Length
                            ? ingredients[i].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
                        SelectStoredItem(name, parts.FirstOrDefault(), true);
                        count.Text = parts.Length >= 2 ? parts[1] : "";
                        durability.Text = parts.Length >= 3 ? parts[2] : "";
                    }
                    SelectStoredItem(ItemComboBox, recipeName, false);
                }
                finally
                {
                    _ignoreItemSelectionEvent = false;
                }
                currentFilePath = file;
                document = loaded;
                isModified = false;
                creating = false;
                SetFieldsEnabled(true);
                Text = $"配方信息 · {DatabaseEditorText.Item(recipeName)}" +
                    (SMain.EditEnvir.GetItemInfo(recipeName) != null ? "" : "（物品表里没有它，开服不会加载）");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                MessageBox.Show(this, ex.Message, "读取配方失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private static void SelectStoredItem(ComboBox field, string name, bool optional)
        {
            if (string.IsNullOrEmpty(name))
            {
                field.SelectedItem = optional ? "None" : null;
                return;
            }
            if (!field.Items.Contains(name)) field.Items.Add(name);
            field.SelectedItem = name;
        }
        #endregion

        private ComboBox[] ToolFields() => [Tool1ComboBox, Tool2ComboBox, Tool3ComboBox];

        private (ComboBox Name, TextBox Amount, TextBox Durability)[] IngredientFields() =>
        [
            (IngredientName1ComboBox, IngredientAmount1TextBox, IngredientDura1TextBox),
            (IngredientName2ComboBox, IngredientAmount2TextBox, IngredientDura2TextBox),
            (IngredientName3ComboBox, IngredientAmount3TextBox, IngredientDura3TextBox),
            (IngredientName4ComboBox, IngredientAmount4TextBox, IngredientDura4TextBox),
            (IngredientName5ComboBox, IngredientAmount5TextBox, IngredientDura5TextBox),
            (IngredientName6ComboBox, IngredientAmount6TextBox, IngredientDura6TextBox)
        ];

        #region Load Items
        private void LoadItemsIntoComboBox()
        {
            var names = SMain.EditEnvir.ItemInfoList.Select(item => item.Name)
                .Where(name => !string.IsNullOrEmpty(name)).Cast<object>().ToArray();
            foreach (var field in ToolFields().Concat(IngredientFields().Select(ingredient => ingredient.Name)))
            {
                field.Items.Add("None");
                field.Items.AddRange(names);
            }
            ItemComboBox.Items.AddRange(names);
        }
        #endregion

        private bool SavePendingRecipe() => document == null || !isModified || SaveRecipe(false);

        // 填错的数字存进去，下次开服这份配方就加载不了。
        private bool CheckNumbers()
        {
            var fields = new List<(TextBox Box, string Name, uint Least, uint Most)>
            {
                (CraftAmountTextBox, "成品数量", 1, ushort.MaxValue), (ChanceTextBox, "成功率", 0, 100), (GoldTextBox, "金币", 0, uint.MaxValue),
            };
            int number = 0;
            foreach (var (name, amount, durability) in IngredientFields())
            {
                number++;
                if (SelectedName(name) == null) continue;
                fields.Add((amount, $"第 {number} 种材料的数量", 1, ushort.MaxValue));
                fields.Add((durability, $"第 {number} 种材料的持久", 0, ushort.MaxValue));
                if (amount.Text.Trim().Length == 0 && durability.Text.Trim().Length != 0)
                    return Refuse(amount, $"第 {number} 种材料填了持久，数量也要填。");
            }
            foreach (var (box, name, least, most) in fields)
            {
                string text = box.Text.Trim();
                if (text.Length != 0 && (!uint.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint value) || value < least || value > most))
                    return Refuse(box, $"{name}「{text}」填错了，要填 {least} 到 {most} 的整数。配方没有保存。");
            }
            return true;

            bool Refuse(TextBox box, string text)
            {
                MessageBox.Show(this, text, "配方信息", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                box.Focus();
                box.SelectAll();
                return false;
            }
        }

        // 还没选成品的新配方只在窗口里，不写文件。
        private void SetFieldsEnabled(bool enabled)
        {
            foreach (Control field in ToolFields().Cast<Control>().Concat([CraftAmountTextBox, ChanceTextBox, GoldTextBox])
                         .Concat(IngredientFields().SelectMany(row => new Control[] { row.Name, row.Amount, row.Durability })))
                field.Enabled = enabled;
        }

        // 只提示新填的名称和数量。改持久、换行或保存旧配方不重复提醒。
        private string IngredientWarning(string[] materials)
        {
            static (string Name, ushort Count) Read(string row)
            {
                var parts = row.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return (parts[0], parts.Length > 1 && ushort.TryParse(parts[1], out var count) ? count : (ushort)1);
            }

            var previous = document.ReadEntries("Ingredients", 6).Select(Read).ToList();
            var notes = new List<string>();
            foreach (string row in materials)
            {
                var entry = Read(row);
                if (previous.Remove(entry)) continue;
                var item = SMain.EditEnvir.GetItemInfo(entry.Name);
                if (item != null && entry.Count > item.StackSize)
                    notes.Add($"材料「{entry.Name}」填了 {entry.Count} 个，超过堆叠上限，只会收 {item.StackSize} 个。");
            }
            return string.Join(Environment.NewLine, notes);
        }

        private bool SaveRecipe(bool showSuccess)
        {
            if (document == null)
            {
                if (showSuccess) MessageBox.Show(this, "先选一个成品，或者在左边选一份配方。", "配方信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return !isModified;
            }
            if (!CheckNumbers()) return false;
            try
            {
                var tools = ToolFields().Select(SelectedName).Where(name => name != null).ToArray();
                var materials = IngredientFields().Where(field => SelectedName(field.Name) != null)
                    .Select(field => $"{SelectedName(field.Name)} {field.Amount.Text.Trim()} {field.Durability.Text.Trim()}".Trim()).ToArray();
                string warning = IngredientWarning(materials);
                document.Save(currentFilePath,
                    [("Amount", CraftAmountTextBox.Text.Trim()), ("Chance", ChanceTextBox.Text.Trim()), ("Gold", GoldTextBox.Text.Trim())],
                    tools, materials);
                isModified = false;
                if (warning.Length != 0)
                    MessageBox.Show(this, "配方已保存。" + Environment.NewLine + warning, "配方信息", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else if (showSuccess)
                    MessageBox.Show(this, "配方已保存。", "配方信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.EncoderFallbackException)
            {
                MessageBox.Show(this, ex.Message, "保存配方失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private static string SelectedName(ComboBox field) =>
            field.SelectedItem is string name && name != "None" ? name : null;

        private void RecipeInfoForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (SavePendingRecipe()) return;
            e.Cancel = MessageBox.Show(this, "配方无法保存。是否放弃未保存的修改并关闭？", "关闭配方信息",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes;
        }

        #region New Recipe Button
        private void NewRecipeButton_Click(object sender, EventArgs e)
        {
            if (!SavePendingRecipe()) return;
            string directory = Settings.RecipePath;
            if (!Directory.Exists(directory)) return;

            currentFilePath = null;
            document = null;
            _ignoreItemSelectionEvent = true;
            try { ClearForm(); }
            finally { _ignoreItemSelectionEvent = false; }
            isModified = false;
            creating = true;
            SetFieldsEnabled(false);
            Text = "配方信息 · 新配方，先选成品";
            ItemComboBox.Focus();
        }

        private void CreateRecipe(string name)
        {
            try
            {
                if (SMain.EditEnvir.ItemInfoList.All(item => item.Name != name)) throw new IOException($"物品表里没有「{name}」。");
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException("成品内部名含有文件名不支持的字符。");
                string path = Path.Combine(Settings.RecipePath, name + ".txt");
                if (File.Exists(path)) throw new IOException($"「{DatabaseEditorText.Item(name)}」已经有配方了，在左边选它来改。");
                using (var stream = new FileStream(path, FileMode.CreateNew))
                using (var writer = new StreamWriter(stream))
                    writer.WriteLine("[Recipe]\r\n\r\n[Tools]\r\n\r\n[Ingredients]");
                _recipeSearch.Clear();
                if (LoadRecipe(name)) RefreshRecipes();
                UpdateRecipeCount();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _ignoreItemSelectionEvent = true;
                try { ItemComboBox.SelectedIndex = -1; }
                finally { _ignoreItemSelectionEvent = false; }
                MessageBox.Show(this, ex.Message, "新建配方失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        #endregion

        private void ItemComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_ignoreItemSelectionEvent || ItemComboBox.SelectedItem is not string newName) return;
            if (creating) { CreateRecipe(newName); return; }
            if (currentFilePath == null) return;
            string oldName = Path.GetFileNameWithoutExtension(currentFilePath);
            if (oldName.Equals(newName, StringComparison.OrdinalIgnoreCase)) return;

            try
            {
                if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new IOException("成品内部名含有文件名不支持的字符。");
                string destination = Path.GetFullPath(Path.Combine(Settings.RecipePath, newName + ".txt"));
                File.Move(currentFilePath, destination);
                currentFilePath = destination;
                Text = $"配方信息 · {DatabaseEditorText.Item(newName)}";
                _recipeSearch.Clear();
                RefreshRecipes();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _ignoreItemSelectionEvent = true;
                try { SelectStoredItem(ItemComboBox, oldName, false); }
                finally { _ignoreItemSelectionEvent = false; }
                MessageBox.Show(this, ex.Message, "配方改名失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        #region Open Recipe Button
        private void OpenRecipeButton_Click(object sender, EventArgs e)
        {
            // Check if a recipe has been selected from the RecipeList
            if (RecipeList.SelectedIndex == -1)
            {
                MessageBox.Show(UiLocalizer.T("Please select a recipe from the list."), UiLocalizer.T("No Recipe Selected"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Get the selected recipe file name
            string selectedRecipeName = RecipeList.SelectedItem.ToString();
            string directoryPath = Settings.RecipePath;
            string filePath = Path.Combine(directoryPath, selectedRecipeName + ".txt");

            // Check if the recipe file exists
            if (File.Exists(filePath))
            {
                try
                {
                    // Use Process.Start with the file path
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = filePath,
                        UseShellExecute = true // Use the default system shell to open
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(UiLocalizer.F("Error opening file: {0}", ex.Message), UiLocalizer.T("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                MessageBox.Show(UiLocalizer.T("The selected recipe file does not exist."), UiLocalizer.T("File Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        #endregion

        #region Save Button
        private void SaveButton_Click(object sender, EventArgs e)
        {
            SaveRecipe(true);
        }
        #endregion

        #region Delete Button
        private void DeleteButton_Click(object sender, EventArgs e)
        {
            // Check if a recipe is selected
            if (RecipeList.SelectedIndex == -1)
            {
                MessageBox.Show(UiLocalizer.T("Please select a recipe to delete."), UiLocalizer.T("No Recipe Selected"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Get the selected recipe name
            string selectedRecipeName = RecipeList.SelectedItem.ToString();
            string directoryPath = Settings.RecipePath;
            string filePath = Path.Combine(directoryPath, $"{selectedRecipeName}.txt");

            // Confirm deletion
            var result = MessageBox.Show(
                UiLocalizer.F("Are you sure you want to delete the recipe: {0}?", DatabaseEditorText.Item(selectedRecipeName)),
                UiLocalizer.T("Confirm Deletion"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (result != DialogResult.Yes) return;

            // Delete the file
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                    currentFilePath = null;
                    document = null;
                    _ignoreItemSelectionEvent = true;
                    try { ClearForm(); }
                    finally { _ignoreItemSelectionEvent = false; }
                    isModified = false;
                    Text = "配方信息";
                    RefreshRecipes();
                }
                else
                {
                    MessageBox.Show(UiLocalizer.T("The selected recipe file does not exist."), UiLocalizer.T("File Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(UiLocalizer.F("Failed to delete the recipe file. Error: {0}", ex.Message), UiLocalizer.T("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            // Update the recipe count
            UpdateRecipeCount();
        }

        private void ClearForm()
        {
            RecipeList.SelectedIndex = -1;
            ItemComboBox.SelectedIndex = -1;
            CraftAmountTextBox.Clear();
            ChanceTextBox.Clear();
            GoldTextBox.Clear();
            foreach (var tool in ToolFields()) SelectStoredItem(tool, null, true);
            foreach (var (name, amount, durability) in IngredientFields())
            {
                SelectStoredItem(name, null, true);
                amount.Clear();
                durability.Clear();
            }
        }

        #endregion
    }
}