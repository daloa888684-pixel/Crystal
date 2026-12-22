using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal bool ScriptFashionShown { get; private set; } = true;
    internal bool ConvenienceReady;

    internal void SetScriptFashion(bool visible)
    {
        if (ScriptFashionShown != visible)
        {
            ScriptFashionShown = visible;
            RefreshStats();
            Enqueue(GetUpdateInfo());
        }
        if (Connection.SupportsClientConvenience)
            Enqueue(new S.ClientConvenience { Action = ConvenienceAction.Fashion, Value = visible ? 1 : 0 });
    }
}
