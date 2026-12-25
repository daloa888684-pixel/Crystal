using System.Globalization;
using System.Text;

namespace Server
{
    public partial class SMain
    {
        private static readonly string[] MarketTemplate =
        {
            "; 商城价目表。保存后在 Market 菜单选择「应用价目表」。",
            "; 每行三个字段，用 Tab 分隔：商城商品编号、金币价格、元宝价格。",
            "; 商品编号可在「Market → 导出当前价目表」查看。空文件不会改变商城。",
            "; 示例：1\t1000\t20",
            "; 只更新列出的现有商品价格。购买方式、库存和商品本身由商城窗口配置。",
        };

        private void AddScriptAndMarketButtons(ToolStrip bar, List<Action> refreshPaths, string envir, string scripts)
        {
            string defaultScript = Path.Combine(Settings.NPCPath, Settings.DefaultNPCFilename + ".txt");
            string robotScript = Path.Combine(Settings.NPCPath, Settings.RobotNPCFilename + ".txt");
            string loginInclude = Path.Combine(scripts, Settings.DefaultNPCFilename, "Login.txt");
            string marketPath = Path.Combine(envir, "Market.txt");

            string LoginScript() => HasScriptPage(defaultScript, "[@_Login]") ? defaultScript : loginInclude;
            string StartupScript() =>
                HasScriptPage(robotScript, "[@Startup]", "[@_Startup]") ? robotScript :
                HasScriptPage(defaultScript, "[@Startup]", "[@_Startup]") ? defaultScript : robotScript;

            var market = new ToolStripSplitButton("Market");
            market.ButtonClick += (_, _) => OpenOrCreateQuickFile(marketPath, "Market", MarketTemplate);
            market.DropDownItems.Add("导出当前价目表", null, (_, _) => ExportQuickMarket());
            market.DropDownItems.Add("应用价目表", null, (_, _) => ApplyQuickMarket(marketPath));
            bar.Items.Add(market);

            var manage = new ToolStripSplitButton("QManage");
            void OpenLogin()
            {
                OpenOrCreateQuickFile(LoginScript(), "登录脚本", new[]
                {
                    "; 登录全局触发脚本。入口 [@_Login]，由默认 NPC 脚本 #INSERT 引入。",
                    "; 在此写登录触发前，确认 NPCs 的默认脚本包含这个文件。",
                    "; [@_Login]",
                    "; #ACT",
                    "; LOCALMESSAGE \"欢迎进入游戏\" Hint",
                });
            }

            manage.ButtonClick += (_, _) => OpenLogin();
            manage.DropDownItems.Add("登录触发 [@_Login]", null, (_, _) => OpenLogin());
            manage.DropDownItems.Add("开服触发 [@Startup]", null, (_, _) =>
                OpenOrCreateQuickFile(StartupScript(), "开服脚本", new[]
                {
                    "; 开服全局触发脚本。重读脚本可检查语法，开服页在下次启动时运行。",
                    "; [@Startup]",
                    "; #ACT",
                    "; SENDMSG 0 测试服已启动",
                }));
            bar.Items.Add(manage);

            var function = new ToolStripButton("QFunction");
            function.Click += (_, _) => OpenOrCreateQuickFile(defaultScript, "默认 NPC 脚本", new[]
            {
                "; 默认 NPC 脚本。可在此定义 [@_CustomCommand] 等全局脚本页面。",
                $"; 原版登录脚本引用示例：#INSERT [SystemScripts\\{Settings.DefaultNPCFilename}\\Login.txt] @Main",
                "; [@_CustomCommand(TestFunction)]",
                "; #ACT",
                "; LOCALMESSAGE \"已触发自定义命令\" System",
            });
            bar.Items.Add(function);

            var missing = new ToolStripLabel("点一下自动生成模板");
            bar.Items.Add(missing);
            refreshPaths.Add(() =>
            {
                bool marketExists = File.Exists(marketPath);
                bool loginExists = File.Exists(LoginScript());
                bool defaultExists = File.Exists(defaultScript);

                market.ToolTipText = TemplateTip(marketPath, marketExists);
                manage.ToolTipText = TemplateTip(LoginScript(), loginExists);
                function.ToolTipText = TemplateTip(defaultScript, defaultExists);
                missing.Visible = !marketExists || !loginExists || !defaultExists;
            });
        }

        private static string TemplateTip(string path, bool exists) =>
            exists ? Path.GetFullPath(path) : "点一下自动生成模板：" + Path.GetFullPath(path);

        private static bool HasScriptPage(string path, params string[] pages)
        {
            if (!File.Exists(path)) return false;

            try
            {
                return File.ReadLines(path).Any(line => pages.Contains(line.Trim(), StringComparer.OrdinalIgnoreCase));
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void OpenOrCreateQuickFile(string path, string caption, IEnumerable<string> template)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    using var writer = new StreamWriter(file, new UTF8Encoding(false));
                    foreach (string line in template)
                        writer.WriteLine(line);
                }
            }
            catch (IOException ex) when (!File.Exists(path))
            {
                MessageBox.Show(this, ex.Message, "无法创建" + caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            catch (IOException)
            {
                // A file created after the existence check belongs to the other writer.
            }
            catch (UnauthorizedAccessException ex)
            {
                MessageBox.Show(this, ex.Message, "无法创建" + caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            OpenQuickEditPath(path, caption);
        }

        private void ExportQuickMarket()
        {
            using var dialog = new SaveFileDialog
            {
                Title = "导出当前商城价目表",
                Filter = "文本文件 (*.txt)|*.txt",
                FileName = "Market.txt",
                InitialDirectory = Path.GetFullPath(Settings.EnvirPath),
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var lines = MarketTemplate.Concat(EditEnvir.GameShopList.Select(item =>
                    FormattableString.Invariant($"{item.GIndex}\t{item.GoldPrice}\t{item.CreditPrice}")));
                File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, ex.Message, "导出失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyQuickMarket(string path)
        {
            try
            {
                var changes = ReadQuickMarket(path)
                    .Where(change => change.Item.GoldPrice != change.Gold || change.Item.CreditPrice != change.Credit)
                    .ToArray();
                if (changes.Length == 0)
                {
                    MessageBox.Show(this, "价目表没有需要应用的价格。", "商城价目表");
                    return;
                }

                var previous = changes.Select(change => (change.Item, change.Item.GoldPrice, change.Item.CreditPrice)).ToArray();
                foreach (var change in changes)
                {
                    change.Item.GoldPrice = change.Gold;
                    change.Item.CreditPrice = change.Credit;
                }

                try
                {
                    EditEnvir.SaveDB();
                }
                catch
                {
                    foreach (var prior in previous)
                    {
                        prior.Item.GoldPrice = prior.GoldPrice;
                        prior.Item.CreditPrice = prior.CreditPrice;
                    }

                    throw;
                }

                MessageBox.Show(this, $"已保存 {changes.Length} 个商品的价格。下次开服时生效。", "商城价目表");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
            {
                MessageBox.Show(this, ex.Message, "无法应用价目表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static IEnumerable<(GameShopItem Item, uint Gold, uint Credit)> ReadQuickMarket(string path)
        {
            var seen = new HashSet<int>();
            int lineNumber = 0;
            foreach (string line in File.ReadLines(path))
            {
                lineNumber++;
                string row = line.Trim();
                if (row.Length == 0 || row.StartsWith(';') || row.StartsWith('#')) continue;

                string[] fields = row.Split('\t', StringSplitOptions.TrimEntries);
                if (fields.Length != 3 ||
                    !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                    !uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint gold) ||
                    !uint.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint credit))
                    throw new FormatException($"第 {lineNumber} 行应填写商品编号、金币价格、元宝价格，以 Tab 分隔。");
                if (!seen.Add(index))
                    throw new FormatException($"第 {lineNumber} 行的商品编号 {index} 重复。");

                var item = EditEnvir.GameShopList.FirstOrDefault(entry => entry.GIndex == index);
                if (item == null)
                    throw new FormatException($"第 {lineNumber} 行的商品编号 {index} 不存在。");

                yield return (item, gold, credit);
            }
        }
    }
}
