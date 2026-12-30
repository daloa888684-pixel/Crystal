using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    // 只跟随这次在线的角色。换地图补发，重新登录时由登录脚本决定，角色档不保存。
    private S.ScriptHeadIcons _headIcons;
    private bool CanShowHeadIcons => !Observer && !Hidden && CurrentMap != null &&
        !CurrentMap.Info.NoNames && !MapParameters.FreeForAll(CurrentMap);

    internal void SetHeadIcon(HeadIconCommand change)
    {
        var slots = _headIcons?.Icons.ToList() ?? [];
        int previous = slots.FindIndex(i => i.Slot == change.Slot);
        if (previous >= 0)
        {
            if (slots[previous] == change) return;
            slots.RemoveAt(previous);
        }
        else if (change.Clear) return;
        if (!change.Clear) slots.Add(change);

        _headIcons = slots.Count == 0 ? null : new S.ScriptHeadIcons
        {
            ObjectId = ObjectID, Icons = slots.OrderBy(i => i.Slot).ToArray()
        };
        if (CanShowHeadIcons) SendHeadIcons();
    }

    private S.ScriptHeadIcons CurrentHeadIcons() => _headIcons != null && CanShowHeadIcons
        ? _headIcons : new S.ScriptHeadIcons { ObjectId = ObjectID };

    private void SendHeadIcons()
    {
        var packet = CurrentHeadIcons();
        Enqueue(packet);
        Broadcast(packet);
    }

    internal void HeadIconVisibilityChanged(bool selfOnly = false)
    {
        if (_headIcons == null) return;
        if (selfOnly) Enqueue(CurrentHeadIcons());
        else if (!Observer) SendHeadIcons();
    }
}
