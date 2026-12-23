using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static partial class ScriptUiRuntime
{
    private static bool CreateHud(PlayerObject player,NPCScript script,ushort id,List<string> args,out Window window)
    {
        window = null;
        if (!Number(player,args[2],32,640,out int width) || !Number(player,args[3],24,320,out int height) ||
            !Enum.TryParse(ScriptVars.ResolveValue(player,args[4]),true,out ScriptUiAnchor anchor) ||
            !Enum.IsDefined(anchor) || !Number(player,args[5],-4096,4096,out int x) ||
            !Number(player,args[6],-4096,4096,out int y)) return false;
        window = new Window
        {
            Script=script, Map=player.CurrentMap, RequiredVersion=4, Hud=true, Persistent=true, Layer=10,
            Frame=new S.ScriptUiFrame
            {
                Open=true, Window=id, Width=(ushort)width, Height=(ushort)height,
                Anchor=anchor, X=(short)x, Y=(short)y
            }
        };
        return true;
    }

    private static bool SetStyle(PlayerObject player,Window window,List<string> args)
    {
        if (window.Hud) return false;
        if (args[0].Equals("UIPERSIST",StringComparison.OrdinalIgnoreCase))
        {
            if (window.Script != Envir.Main.DefaultNPC || !Number(player,args[2],0,1,out int persistent))
                return false;
            window.Persistent = persistent != 0;
        }
        else
        {
            if (!Number(player,args[2],-20,20,out int layer) || !Number(player,args[3],0,1,out int drag) ||
                !Number(player,args[4],0,1,out int esc)) return false;
            window.Layer = (sbyte)layer;
            window.Drag = drag != 0;
            window.Escape = esc != 0;
        }
        window.RequiredVersion = 4;
        return true;
    }
}
