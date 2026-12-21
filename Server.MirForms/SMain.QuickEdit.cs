using System.ComponentModel;
using System.Diagnostics;

namespace Server
{
    public partial class SMain
    {
        private ToolStrip CreateQuickEditBar()
        {
            var bar = new ToolStrip
            {
                Name = "QuickEditBar",
                AccessibleName = "快捷编辑区",
                Dock = DockStyle.Top,
                GripStyle = ToolStripGripStyle.Hidden,
                CanOverflow = true,
                ShowItemToolTips = true,
                Padding = new Padding(3, 2, 3, 3)
            };
            var refreshPaths = new List<Action>();

            void AddPath(string caption, params string[] candidates)
            {
                var button = new ToolStripButton(caption);
                string FindExistingPath() =>
                    candidates.FirstOrDefault(p => File.Exists(p) || Directory.Exists(p));

                void Refresh()
                {
                    string path = FindExistingPath();
                    button.Enabled = path != null;
                    button.ToolTipText = path == null ? "未找到：" + candidates[0] : Path.GetFullPath(path);
                }

                button.Click += (_, _) =>
                {
                    string path = FindExistingPath();
                    if (path == null)
                    {
                        Refresh();
                        return;
                    }

                    try
                    {
                        using var process = Process.Start(new ProcessStartInfo(Path.GetFullPath(path))
                        {
                            UseShellExecute = true
                        });
                    }
                    catch (Win32Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "无法打开" + caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };

                refreshPaths.Add(Refresh);
                bar.Items.Add(button);
            }

            ToolStripButton MenuButton(string label, ToolStripMenuItem source)
            {
                var button = new ToolStripButton(label);
                button.Click += (_, _) => source.PerformClick();
                return button;
            }

            string envir = Settings.EnvirPath;
            string scripts = Path.Combine(envir, "SystemScripts");
            bar.Items.Add(new ToolStripLabel("快捷编辑"));
            AddPath("Envir", envir);
            AddPath("Market", Path.Combine(envir, "Market_Def"), Path.Combine(envir, "Market"), Path.Combine(envir, "Market.txt"));
            AddPath("QManage", Path.Combine(envir, "MapQuest_def", "QManage.txt"),
                Path.Combine(scripts, "QManage.txt"), Path.Combine(envir, "QManage.txt"));
            AddPath("QFunction", Path.Combine(envir, "Market_Def", "QFunction-0.txt"),
                Path.Combine(envir, "Market_Def", "QFunction.txt"), Path.Combine(scripts, "QFunction.txt"),
                Path.Combine(envir, "QFunction.txt"));
            AddPath("NPC 脚本", Settings.NPCPath);
            AddPath("登录脚本", Path.Combine(scripts, Settings.DefaultNPCFilename, "Login.txt"));
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(MenuButton("爆率编辑", dropBuilderToolStripMenuItem));
            bar.Items.Add(MenuButton("怪物刷新", respawnsToolStripMenuItem));
            bar.Items.Add(MenuButton("商店", gameshopToolStripMenuItem));

            var settings = new ToolStripDropDownButton("设置");
            foreach (ToolStripMenuItem menu in configToolStripMenuItem1.DropDownItems.OfType<ToolStripMenuItem>())
            {
                var entry = new ToolStripMenuItem(menu.Text);
                if (menu.HasDropDownItems)
                {
                    foreach (ToolStripMenuItem child in menu.DropDownItems.OfType<ToolStripMenuItem>())
                        entry.DropDownItems.Add(new ToolStripMenuItem(child.Text, null, (_, _) => child.PerformClick()));
                }
                else
                    entry.Click += (_, _) => menu.PerformClick();

                settings.DropDownItems.Add(entry);
            }

            bar.Items.Add(settings);
            var reload = new ToolStripButton("重读脚本") { ToolTipText = "从磁盘重新加载 NPC 与系统脚本" };
            reload.Click += (_, _) =>
            {
                if (Envir.Running)
                    nPCsToolStripMenuItem.PerformClick();
                else
                    MessageBox.Show(this, "请先启动服务端。", "重读脚本", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            bar.Items.Add(reload);

            void RefreshPaths()
            {
                foreach (Action refresh in refreshPaths)
                    refresh();
            }

            Activated += (_, _) => RefreshPaths();
            bar.MouseEnter += (_, _) => RefreshPaths();
            RefreshPaths();
            return bar;
        }
    }
}
