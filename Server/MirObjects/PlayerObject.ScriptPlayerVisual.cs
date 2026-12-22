using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    internal ScriptWalkThroughFlags ScriptWalkThrough { get; private set; }

    internal void SetScriptWalkThrough(ScriptWalkThroughFlags mask, bool enabled)
    {
        if (Connection?.SupportsScriptPlayerState != true) return;

        var next = enabled ? ScriptWalkThrough | mask : ScriptWalkThrough & ~mask;
        if (ScriptWalkThrough == next) return;

        ScriptWalkThrough = next;
        Enqueue(new S.ScriptWalkThrough { Flags = next });
    }
}
