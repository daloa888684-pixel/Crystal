namespace Server.MirObjects;

public partial class NPCSegment
{
    private bool ParseEtInputAct(List<NPCActions> actions, string[] parts)
    {
        if (!parts[0].Equals("ETOPENINPUTBOX", StringComparison.OrdinalIgnoreCase)) return false;
        if (parts.Length == 2 && NPCScript.TryEtInputPage(parts[1], out _, out _, out _))
            actions.Add(new NPCActions(ActionType.EtNpcInput, parts[1]));
        else
            MessageQueue.Enqueue($"ETOPENINPUTBOX 用法：ETOPENINPUTBOX @@InputString编号（页面 {Key}）");
        return true;
    }
}
