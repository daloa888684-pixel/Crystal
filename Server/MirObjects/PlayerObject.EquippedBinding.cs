using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private void ShowUseItemInfo(string[] parts, bool bind)
    {
        if (!RequireCommandGm()) return;
        if (parts.Length > 2)
        {
            if (bind && parts.Length == 4)
                BindEquippedItem(parts[1], parts[2], parts[3]);
            else
                CommandFeedback("用法：@BindUseItem [角色名] 或 @BindUseItem 角色名 装备位 账号|角色名|IP。");
            return;
        }

        PlayerObject target = parts.Length == 2 ? Envir.GetPlayer(parts[1]) : this;
        if (target == null)
        {
            CommandFeedback("指定角色不在线。");
            return;
        }
        var entries = target.Info.Equipment.Take(BagSlotTable.BaseIndex).Where(item => item != null)
            .Select(item => (Item: item, Binding: ItemInstanceStore.OwnerLabel(item, Envir)))
            .Where(entry => !bind || entry.Binding.Length != 0)
            .Select(entry => entry.Binding.Length == 0 ? entry.Item.FriendlyName : $"{entry.Item.FriendlyName}（{entry.Binding}）");
        string text = string.Join("、", entries);
        CommandFeedback(text.Length == 0 ? "没有可显示的装备。" : $"{target.Name}：{text}");
    }

    private void BindEquippedItem(string name, string position, string mode)
    {
        PlayerObject target = Envir.GetPlayer(name);
        int slot = StrengthenSystem.ParseSlot(position == "物品" ? "护身符" : position);
        if (target == null || slot < 0 || slot >= target.Info.Equipment.Length ||
            BagSlotTable.IsBagIndex(slot) || target.Info.Equipment[slot] is not UserItem item)
        {
            CommandFeedback("角色未在线或该位置没有穿戴装备。");
            return;
        }

        var previous = ItemInstanceStore.Read(item);
        var next = previous with { BoundCharacter = -1, BoundAccount = null, BoundAddress = null };
        switch (mode.ToUpperInvariant())
        {
            case "角色名":
            case "角色":
                next = next with { BoundCharacter = target.Info.Index };
                break;
            case "帐号":
            case "账号":
                next = next with { BoundAccount = target.Account.Index };
                break;
            case "IP":
                string address = target.Connection?.ItemBindingAddress;
                if (address == null)
                {
                    CommandFeedback("无法识别该角色当前的连接地址。");
                    return;
                }
                next = next with { BoundAddress = address };
                break;
            default:
                CommandFeedback("绑定类型填写账号、角色名或 IP。");
                return;
        }

        ItemInstanceStore.Set(item, next);
        target.Connection?.SendItemInstanceDetails(item, force: true);
        CommandFeedback($"已绑定 {target.Name} 的 {item.FriendlyName}，类型 {mode}。");
    }

    private void ReturnEquipmentWithOtherBinding()
    {
        for (int slot = 0; slot < Info.Equipment.Length; slot++)
        {
            UserItem item = Info.Equipment[slot];
            if (item == null || !ItemInstanceStore.AdditionalBindingMismatch(item, this)) continue;
            var mail = new MailInfo(Info.Index)
            {
                Sender = "系统",
                Message = "当前账号或连接地址与装备绑定不符。原件已放入邮件，符合绑定条件后可领取并穿戴。"
            };
            mail.Items.Add(item);
            mail.Send();
            Info.Equipment[slot] = null;
        }
    }
}
