using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class NPCSegment
    {
        private void ParseGomHashTableAct(List<NPCActions> actions, string command, string[] tokens, string line)
        {
            if (command == "GOMHASHTABLEGET")
            {
                int index = 2;
                var target = GomFileTarget(tokens, ref index);
                if (target != null && index == tokens.Length)
                {
                    if (GomNeedVars(command, line))
                        actions.Add(new NPCActions(ActionType.GomFile, command, tokens[1], target));
                    return;
                }
            }
            else
            {
                bool valid = command switch
                {
                    "GOMHASHTABLECREATE" => tokens.Length == 3,
                    "GOMHASHTABLEREMOVE" => tokens.Length == 2,
                    "GOMHASHTABLECLEAR" => tokens.Length == 1,
                    "GOMHASHTABLELOAD" => tokens.Length is 3 or 4,
                    "GOMHASHTABLELOADEX" => tokens.Length is 4 or 5,
                    _ => false,
                };
                if (valid)
                {
                    tokens[0] = command;
                    actions.Add(new NPCActions(ActionType.GomFile, tokens));
                    return;
                }
            }
            MessageQueue.Enqueue($"哈希表：页面 {Key} 的参数无效：{line}");
        }

        private void RunGomHashTableAct(PlayerObject player, IList<string> args)
        {
            string Value(int index) => index < args.Count ? SLValue(player, args[index]) : "";
            string error = null;
            switch (args[0])
            {
                case "GOMHASHTABLECREATE":
                    error = GomScriptHashTable.Write(Value(1), Value(2));
                    break;
                case "GOMHASHTABLEGET":
                    GomSet(player, args[2], GomScriptHashTable.Get(Value(1)));
                    break;
                case "GOMHASHTABLEREMOVE":
                    GomScriptHashTable.Remove(Value(1));
                    break;
                case "GOMHASHTABLECLEAR":
                    GomScriptHashTable.Clear();
                    break;
                case "GOMHASHTABLELOAD":
                    error = GomScriptHashTable.Load(Value(1), "", Value(2), Value(3));
                    break;
                case "GOMHASHTABLELOADEX":
                    error = GomScriptHashTable.Load(Value(1), Value(2).TrimStart(), Value(3), Value(4));
                    break;
            }

            if (error != null) GomWarn($"{args[0]}：{error}");
        }
    }
}
