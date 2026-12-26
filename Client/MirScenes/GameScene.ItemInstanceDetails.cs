using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private readonly Dictionary<ulong, S.ItemInstanceDetails> _itemInstanceDetails = new();

        private void ReceiveInstanceDetails(S.ItemInstanceDetails details)
        {
            if (details.ItemId == 0) return;
            short oldShape = _itemInstanceDetails.TryGetValue(details.ItemId, out var previous) ? previous.ShapeOverride : (short)0;
            if (details.DisplayName.Length == 0 && details.NameColor == 0 && details.BoundTo.Length == 0 &&
                details.Restrictions == S.InstanceItemRestrictions.None && details.DropSource.Length == 0 &&
                details.LooksOverride == 0 && details.ShapeOverride == 0 && !details.EtUpgradeCount.HasValue && details.MailRules == EtMailRule.None)
                _itemInstanceDetails.Remove(details.ItemId);
            else
                _itemInstanceDetails[details.ItemId] = details;

            if (oldShape != details.ShapeOverride &&
                User?.Equipment?.Any(item => item?.UniqueID == details.ItemId) == true)
                User.RefreshStats();
        }

        // 与服务端相同，收到同模板药品时不能把不同绑定规则的两叠合在一起。
        private bool CanStackInstances(UserItem item, UserItem other)
        {
            if (!item.CanStackWith(other)) return false;
            _itemInstanceDetails.TryGetValue(item.UniqueID, out var first);
            _itemInstanceDetails.TryGetValue(other.UniqueID, out var second);
            if (first == null || second == null) return first == second;
            return first.Restrictions == second.Restrictions && first.MailRules == second.MailRules &&
                first.BoundTo == second.BoundTo && first.DisplayName == second.DisplayName &&
                first.NameColor == second.NameColor && first.DropSource == second.DropSource &&
                first.LooksOverride == second.LooksOverride && first.ShapeOverride == second.ShapeOverride &&
                first.EtUpgradeCount == second.EtUpgradeCount;
        }

        internal ushort DisplayInstanceImage(UserItem item) =>
            _itemInstanceDetails.TryGetValue(item.UniqueID, out var details) && details.LooksOverride > 0
                ? details.LooksOverride : item.Image;

        internal short DisplayInstanceShape(UserItem item, short original) =>
            _itemInstanceDetails.TryGetValue(item.UniqueID, out var details) && details.ShapeOverride > 0
                ? details.ShapeOverride : original;

        private string DisplayInstanceName(UserItem item)
        {
            string original = StrengthenTable.Current.DisplayName(item);
            if (!_itemInstanceDetails.TryGetValue(item.UniqueID, out var details) || details.DisplayName.Length == 0)
                return original;

            return item.StrengthenLevel > 0 ? $"{details.DisplayName} +{item.StrengthenLevel}" : details.DisplayName;
        }

        private Color DisplayInstanceColor(UserItem item)
        {
            if (_itemInstanceDetails.TryGetValue(item.UniqueID, out var details) && details.NameColor != 0)
                return Color.FromArgb(details.NameColor);
            return GradeNameColor(item.Info.Grade);
        }

        private MirControl InstanceItemLabel(UserItem item)
        {
            if (!_itemInstanceDetails.TryGetValue(item.UniqueID, out var details)) return null;

            var lines = new List<string>();
            if (details.BoundTo.Length > 0) lines.Add($"绑定角色：{details.BoundTo}");
            var restrictions = new List<string>();
            if ((details.Restrictions & S.InstanceItemRestrictions.Drop) != 0) restrictions.Add("丢弃");
            if ((details.Restrictions & S.InstanceItemRestrictions.Trade) != 0) restrictions.Add("交易");
            if ((details.Restrictions & S.InstanceItemRestrictions.Store) != 0) restrictions.Add("存仓");
            if ((details.Restrictions & S.InstanceItemRestrictions.Recycle) != 0) restrictions.Add("回收");
            if (details.MailRules.HasFlag(EtMailRule.Repair)) restrictions.Add("修理");
            if (details.MailRules.HasFlag(EtMailRule.Sell)) restrictions.Add("出售");
            if (details.MailRules.HasFlag(EtMailRule.KeepOnDeath)) restrictions.Add("死亡掉落");
            if (details.MailRules.HasFlag(EtMailRule.Market)) restrictions.Add("摆摊或拍卖");
            if (restrictions.Count > 0) lines.Add($"禁止：{string.Join("、", restrictions)}");
            if (details.MailRules.HasFlag(EtMailRule.DestroyOnDrop) && !details.Restrictions.HasFlag(S.InstanceItemRestrictions.Drop))
                lines.Add("丢弃后消失");
            if (details.MailRules.HasFlag(EtMailRule.DropOnce) && !details.MailRules.HasFlag(EtMailRule.KeepOnDeath))
                lines.Add("死亡必掉一次，受禁掉和保护规则限制");
            if (details.DropSource.Length > 0) lines.Add($"来源：{details.DropSource}");
            if (details.EtUpgradeCount is byte stars) lines.Add($"脚本升级星数：{stars}");
            if (lines.Count == 0) return null;

            var label = new MirLabel
            {
                Location = new Point(4, ItemLabel.Size.Height),
                AutoSize = true,
                ForeColour = Color.PaleGoldenrod,
                OutLine = true,
                Parent = ItemLabel,
                Text = string.Join("\n", lines),
            };

            ItemLabel.Size = new Size(Math.Max(ItemLabel.Size.Width, label.Size.Width + 7),
                Math.Max(ItemLabel.Size.Height, label.Location.Y + label.Size.Height + 4));
            return label;
        }
    }
}
