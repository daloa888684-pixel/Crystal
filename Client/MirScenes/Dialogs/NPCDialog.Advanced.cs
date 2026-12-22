using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using C = ClientPackets;

namespace Client.MirScenes.Dialogs
{
    public sealed partial class NPCDialog
    {
        private readonly Dictionary<string, MirTextBox> _formInputs = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FormItemCell> _formItems = new(StringComparer.OrdinalIgnoreCase);
        internal uint AdvancedVersion { private get; set; }

        private void ClearAdvancedControls()
        {
            _formInputs.Clear();
            _formItems.Clear();
        }

        internal void OpenNoticeLink(string link)
        {
            if (Visible && GameScene.NPCID != 0 && !string.IsNullOrWhiteSpace(link))
                ButtonClicked(link);
        }

        private void SubmitAdvanced(string link)
        {
            if (AdvancedVersion == 0 || link == null) return;

            Network.Enqueue(new C.NpcAdvancedSubmit
            {
                FormVersion = AdvancedVersion,
                NPCID = GameScene.NPCID,
                Page = "[" + link + "]",
                Variables = _formInputs.ToDictionary(pair => pair.Key, pair => pair.Value.Text),
                Items = _formItems.ToDictionary(pair => pair.Key, pair => pair.Value.UniqueId)
            });
        }

        private MirControl CreateAdvancedControl(NpcLayoutTag tag)
        {
            var point = new Point(Math.Clamp(tag.GetInt("x"), 0, 1000), Math.Clamp(tag.GetInt("y"), 0, 740));
            Color color = NpcLayout.ParseColour(tag.Get("color")) ?? Color.Gold;
            switch (tag.Type)
            {
                case "PROGRESSBAR":
                    {
                        int max = Math.Max(1, tag.GetInt("max", 100));
                        int value = Math.Clamp(tag.GetInt("value"), 0, max);
                        int width = Math.Clamp(tag.GetInt("width", 180), 20, 480);
                        int height = Math.Clamp(tag.GetInt("height", 18), 10, 40);
                        var bar = new MirControl
                        {
                            Parent = this, Location = point, Size = new Size(width, height), NotControl = true,
                            Border = true, BorderColour = Color.SaddleBrown, BackColour = Color.FromArgb(255, 28, 18, 12),
                            DrawControlTexture = true
                        };
                        int fillWidth = (int)((width - 2) * (long)value / max);
                        if (fillWidth > 0)
                            _ = new MirControl { Parent = bar, Location = new Point(1, 1),
                                Size = new Size(fillWidth, height - 2), NotControl = true,
                                BackColour = color, DrawControlTexture = true };
                        _ = new MirLabel
                        {
                            Parent = bar, Size = bar.Size, Text = $"{value}/{max}", ForeColour = Color.White,
                            OutLine = true, OutLineColour = Color.Black, NotControl = true,
                            DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                        };
                        return bar;
                    }
                case "COUNTDOWN":
                    {
                        int seconds = Math.Clamp(tag.GetInt("seconds", 10), 0, 86400);
                        long end = CMain.Time + seconds * 1000L;
                        string text = tag.Get("text", "剩余 %d 秒");
                        var label = new MirLabel
                        {
                            Parent = this, Location = point, ForeColour = color, AutoSize = true,
                            Font = new Font(Settings.FontName, 12F, FontStyle.Bold), NotControl = true
                        };
                        label.BeforeDraw += (_, _) =>
                        {
                            long remaining = Math.Max(0, (end - CMain.Time + 999) / 1000);
                            label.Text = text.Contains("%d") ? text.Replace("%d", remaining.ToString()) : $"{text} {remaining}";
                        };
                        return label;
                    }
                case "INPUTTEXT":
                    {
                        string id = tag.Get("id");
                        if (!NpcAdvancedLayout.ValidId(id) || _formInputs.ContainsKey(id) ||
                            _formInputs.Count >= NpcAdvancedLayout.MaxFields) return null;
                        var box = new MirTextBox
                        {
                            Parent = this, Location = point, Size = new Size(Math.Clamp(tag.GetInt("width", 130), 40, 360), 20),
                            MaxLength = Math.Clamp(tag.GetInt("max", 40), 1, NpcAdvancedLayout.MaxInputLength),
                            Text = tag.Get("default", "")
                        };
                        if (AdvancedVersion == 0) box.Enabled = false;
                        _formInputs.Add(id, box);
                        return box;
                    }
                case "USERITEM":
                    {
                        int slot = tag.GetInt("slot", -1);
                        if (slot < 0 || GameScene.User == null || slot >= GameScene.User.Equipment.Length) return null;
                        return new FormItemCell
                        {
                            Parent = this, Location = point,
                            EquipmentSlotIndex = slot, Editable = false
                        };
                    }
                case "MONSTER":
                    {
                        int image = tag.GetInt("image", -1);
                        int frame = Math.Clamp(tag.GetInt("frame"), 0, 4096);
                        if (Libraries.Monsters == null || image < 0 || image >= Libraries.Monsters.Length ||
                            Libraries.Monsters[image] == null) return null;
                        return new MirImageControl
                        {
                            Parent = this, Location = point, Index = frame,
                            Library = Libraries.Monsters[image], NotControl = true
                        };
                    }
                case "ITEMBOX":
                    {
                        string id = tag.Get("id");
                        if (!NpcAdvancedLayout.ValidId(id) || _formItems.ContainsKey(id) ||
                            _formItems.Count >= NpcAdvancedLayout.MaxItems) return null;
                        var box = new FormItemCell
                        {
                            Parent = this, Location = point,
                            Editable = AdvancedVersion != 0
                        };
                        _formItems.Add(id, box);
                        return box;
                    }
            }
            return null;
        }

        private sealed class FormItemCell : MirControl
        {
            internal ulong UniqueId;
            internal int EquipmentSlotIndex = -1;
            internal bool Editable;

            private UserItem CurrentItem => EquipmentSlotIndex >= 0
                ? GameScene.User?.Equipment[EquipmentSlotIndex]
                : UniqueId == 0 ? null : GameScene.User?.Inventory.FirstOrDefault(item => item?.UniqueID == UniqueId);

            internal FormItemCell()
            {
                Size = new Size(43, 43);
                Border = true;
                BorderColour = Color.Goldenrod;
                BackColour = Color.FromArgb(230, 25, 19, 11);
                DrawControlTexture = true;
                AfterDraw += (_, _) =>
                {
                    UserItem item = CurrentItem;
                    if (item?.Info == null) return;
                    Libraries.Items.Draw(item.Info.Image, DisplayLocation.Add(new Point(4, 4)), new Size(35, 35), Color.White);
                };
                MouseEnter += (_, _) =>
                {
                    if (CurrentItem != null) GameScene.Scene.CreateItemLabel(CurrentItem);
                };
                MouseLeave += (_, _) => GameScene.Scene.DisposeItemLabel();
            }

            public override void OnMouseClick(MouseEventArgs e)
            {
                if (!Editable)
                {
                    base.OnMouseClick(e);
                    return;
                }
                if (e.Button == MouseButtons.Right)
                {
                    UniqueId = 0;
                    GameScene.Scene.DisposeItemLabel();
                }
                else if (e.Button == MouseButtons.Left && GameScene.SelectedCell is { Item: { } item, GridType: MirGridType.Inventory })
                {
                    UniqueId = item.UniqueID;
                    GameScene.SelectedCell = null;
                }
            }
        }
    }
}
