using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using Client.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private readonly Dictionary<ulong, (CustomItemTooltip Info, long Until)> _customItemTooltips = new();
        private readonly Queue<ulong> _tooltipRequests = new();
        private long _nextTooltipRequest;
        private UserItem _comparedTooltipItem;
        private (bool Inspect, bool HideDura, bool HideAdded, string ShopDescription) _tooltipFlags;

        private static readonly (Stat Stat, string Title)[] CompareStats =
        {
            (Stat.MinDC, "攻击下限"), (Stat.MaxDC, "攻击上限"), (Stat.MinMC, "魔法下限"), (Stat.MaxMC, "魔法上限"),
            (Stat.MinSC, "道术下限"), (Stat.MaxSC, "道术上限"), (Stat.MinAC, "防御下限"), (Stat.MaxAC, "防御上限"),
            (Stat.MinMAC, "魔防下限"), (Stat.MaxMAC, "魔防上限"), (Stat.HP, "生命上限"), (Stat.MP, "魔法值"),
            (Stat.Accuracy, "准确"), (Stat.Agility, "敏捷"), (Stat.AttackSpeed, "攻击速度"),
            (Stat.MaxDCRatePercent, "攻击比例"), (Stat.MaxMCRatePercent, "魔法比例"), (Stat.MaxSCRatePercent, "道术比例"),
            (Stat.HPRatePercent, "生命比例"), (Stat.MPRatePercent, "魔法值比例")
        };

        private CustomItemTooltip GetCustomTooltip(UserItem item)
        {
            if (item?.Info == null || item.UniqueID == 0 || item.Count != 1) return null;
            if (_customItemTooltips.TryGetValue(item.UniqueID, out var cached) && cached.Until > CMain.Time)
                return cached.Info?.ItemIndex == item.ItemIndex ? cached.Info : null;

            if (Network.SupportsCustomItemTooltip && _tooltipRequests.Count < 8 && !_tooltipRequests.Contains(item.UniqueID))
                _tooltipRequests.Enqueue(item.UniqueID);

            return null;
        }

        private void ProcessCustomTooltipRequests()
        {
            if (_tooltipRequests.Count == 0 || CMain.Time < _nextTooltipRequest) return;
            ulong id = _tooltipRequests.Dequeue();
            if (HoverItem?.UniqueID != id && _comparedTooltipItem?.UniqueID != id) return;

            _nextTooltipRequest = CMain.Time + 80;
            _customItemTooltips[id] = (null, CMain.Time + 5000);
            Network.Enqueue(new C.RequestCustomItemTooltip { ItemId = id });
        }

        private void ReceiveCustomTooltip(S.CustomItemTooltipInfo packet)
        {
            if (packet.ItemId == 0)
            {
                _customItemTooltips.Clear(); //身上装备变了，套装件数要重新问服务端
                UserObject equipped = packet.ForHero ? Hero : User;
                if (equipped == null) return;
                equipped.CustomEquipmentStats = packet.EquippedStats;
                equipped.EquipmentSetStats = packet.EquipmentSetStats;
                equipped.RefreshStats();
                return;
            }
            if (_customItemTooltips.Count >= 96 && !_customItemTooltips.ContainsKey(packet.ItemId))
                _customItemTooltips.Remove(_customItemTooltips.Keys.First());
            _customItemTooltips[packet.ItemId] = (packet.Tooltip, CMain.Time + 20_000);
            if (ItemLabel == null || ItemLabel.IsDisposed ||
                (HoverItem?.UniqueID != packet.ItemId && _comparedTooltipItem?.UniqueID != packet.ItemId)) return;

            UserItem current = HoverItem;
            var flags = _tooltipFlags;
            DisposeItemLabel();
            CreateItemLabel(current, flags.Inspect, flags.HideDura, flags.HideAdded, flags.ShopDescription);
        }

        private void AppendCustomTooltip(UserItem item, CustomItemTooltip custom, bool inspect, bool hideAdded)
        {
            if (hideAdded || item.Info.NeedIdentify && !item.Identified) return;

            if (custom?.Lines.Count > 0)
            {
                AddTooltipLine("自定义属性", Color.Gold);
                foreach (CustomEquipmentLine line in custom.Lines)
                {
                    string title = line.Name;
                    if (string.IsNullOrEmpty(title)) title = line.Binding is Stat stat ? StatTitle(stat) : $"属性 {line.Slot + 1}";
                    string value = line.Value.ToString("+#,0;-#,0;0") + (line.Percent ? "%" : string.Empty);
                    AddTooltipLine($"{title} {value}", line.Colour == 0 ? Color.Aquamarine : Color.FromArgb(line.Colour));
                }
            }

            if (!string.IsNullOrEmpty(custom?.Notes))
                foreach (string note in custom.Notes.Split('\n'))
                    AddTooltipLine(note, NoteColour(note, custom.NotesColour));

            _comparedTooltipItem = FindEquippedComparison(item);
            if (_comparedTooltipItem == null) return;

            CustomItemTooltip equipped = GetCustomTooltip(_comparedTooltipItem);
            Stats candidate = ComparisonValues(item, custom, inspect);
            Stats previous = ComparisonValues(_comparedTooltipItem, equipped, false);
            Stat[] keys = candidate.Values.Keys.Concat(previous.Values.Keys).Distinct().ToArray();
            var differences = keys.Select(stat => (Stat: stat, Delta: candidate[stat] - previous[stat]))
                .Where(value => value.Delta != 0).ToArray();
            if (differences.Length == 0) return;

            AddTooltipLine("对比已装备  " + _comparedTooltipItem.FriendlyName, Color.Gold);
            foreach (var entry in differences.Take(6))
            {
                string delta = entry.Delta.ToString("+#,0;-#,0");
                AddTooltipLine($"{StatTitle(entry.Stat)} {delta}", entry.Delta > 0 ? Color.LightGreen : Color.LightCoral);
            }
            if (differences.Length > 6) AddTooltipLine($"另有 {differences.Length - 6} 项变化", Color.Silver);
        }

        private static UserItem FindEquippedComparison(UserItem inspected)
        {
            var equipped = User?.Equipment;
            if (equipped == null || equipped.Any(item => item?.UniqueID == inspected.UniqueID)) return null;
            return equipped.FirstOrDefault(item => item?.Info != null && item.Info.Type == inspected.Info.Type &&
                (item.Info.Durability == 0 || item.CurrentDura > 0));
        }

        private Stats ComparisonValues(UserItem item, CustomItemTooltip info, bool inspect)
        {
            ushort level = inspect ? InspectDialog.Level : User.Level;
            MirClass job = inspect ? InspectDialog.Class : User.Class;
            ItemInfo baseItem = Functions.GetRealItem(item.Info, level, job, ItemInfoList);
            Stats total = new(baseItem.Stats);
            total.Add(item.AddedStats);
            total.Add(StrengthenTable.Current.GetBonus(item));
            info?.AddStats(total);
            return total;
        }

        private static string StatTitle(Stat stat)
        {
            foreach (var pair in CompareStats)
                if (pair.Stat == stat) return pair.Title;
            return NewStatInfo.GetName(stat) ?? stat.ToString();
        }

        //服务端给套装说明每行加了记号：◆套装名，●已穿上或已生效，○还没有
        private static Color NoteColour(string note, int colour) => note.Length == 0 ? Color.Silver : note[0] switch
        {
            '◆' => Color.Gold,
            '●' => Color.LightGreen,
            '○' => Color.Gray,
            _ => colour == 0 ? Color.Silver : Color.FromArgb(colour)
        };

        private void AddTooltipLine(string text, Color colour)
        {
            const int width = 25;
            for (int from = 0; from < text.Length; from += width)
            {
                if (ItemLabel.Size.Height + 26 >= Settings.ScreenHeight * 3) return;
                var label = new MirLabel
                {
                    AutoSize = true,
                    ForeColour = colour,
                    Location = new Point(4, ItemLabel.Size.Height + 2),
                    OutLine = true,
                    Parent = ItemLabel,
                    Text = text.Substring(from, Math.Min(width, text.Length - from)),
                    NotControl = true
                };
                ItemLabel.Size = new Size(Math.Max(ItemLabel.Size.Width, label.DisplayRectangle.Right + 6 - ItemLabel.DisplayLocation.X),
                    label.DisplayRectangle.Bottom + 2 - ItemLabel.DisplayLocation.Y);
            }
        }

        private sealed class CustomTooltipPanel : MirControl
        {
            public int[] Background;
            public MirLabel Title;
            public int ColumnWidth;

            protected override void DrawBorder()
            {
                // 零持久的红线是告警，始终保留在自制外框上。
                if (!Border || !ItemHintAppearance.Frame.Draw(DisplayRectangle) || BorderColour == Color.Red)
                    base.DrawBorder();
            }

            protected internal override void DrawControl()
            {
                if (!ItemHintAppearance.Background.Draw(DisplayRectangle, Opacity))
                    base.DrawControl();
                if (Title is { Visible: true } && ColumnWidth > 8)
                {
                    var area = Title.DisplayRectangle;
                    area.Inflate(0, 2);
                    area.Width = ColumnWidth - 8;
                    area.Intersect(DisplayRectangle);
                    ItemHintAppearance.Title.Draw(area);
                }
                if (Background == null || !Settings.Effect) return;

                for (int i = 0; i < Background.Length; i++)
                {
                    int frame = Background[i] switch
                    {
                        1 => 160,
                        2 => 290,
                        3 => 140,
                        _ => -1
                    };
                    if (frame < 0) continue;

                    frame += (int)((CMain.Time / 105) % 10);
                    Size size = Libraries.Magic.GetSize(frame);
                    Point point = new(8 + i * 20, 8 + i * 36);
                    int width = Math.Min(Size.Width - point.X - 4, size.Width);
                    int height = Math.Min(Size.Height - point.Y - 4, size.Height);
                    if (width > 0 && height > 0)
                        Libraries.Magic.Draw(frame, new Rectangle(0, 0, width, height),
                            DisplayLocation + new Size(point), Color.White, 0.32F);
                }
            }
        }
    }
}
