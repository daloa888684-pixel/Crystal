using System.Reflection;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 登记一条老 GOM 命令。写在 NPCSegment 的方法上就生效，不用再改解析和执行的大段代码：
    ///   返回 bool 的是判断，签名 (PlayerObject player, string[] p, string[] raw)
    ///   返回 void 的是动作，签名相同。
    /// p[0] 是命令名，p[1] 起是取好值的参数；raw 是没取值的原样，要往变量里写结果时用。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    internal sealed class OldGomCommandAttribute : Attribute
    {
        public string Name { get; }
        public int Min { get; }
        public int Max { get; }
        public string Usage { get; }
        /// <summary>引擎已经有同名命令：参数个数对得上才接过来，其余写法照旧走原来的。</summary>
        public bool Shared { get; init; }
        /// <summary>这条动作自己会打开的页，空格隔开。脚本里没有链接指向它们，要登记了才会载入；登记不等于玩家能点。</summary>
        public string Pages { get; init; } = string.Empty;

        public OldGomCommandAttribute(string name, int min, int max, string usage) => (Name, Min, Max, Usage) = (name, min, max, usage);
    }

    public partial class NPCSegment
    {
        private delegate bool OldGomCheck(NPCSegment segment, PlayerObject player, string[] p, string[] raw);
        private delegate void OldGomAct(NPCSegment segment, PlayerObject player, string[] p, string[] raw);

        private static readonly Dictionary<string, (OldGomCommandAttribute Info, OldGomCheck Run)> OldGomChecks = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (OldGomCommandAttribute Info, OldGomAct Run)> OldGomActs = new(StringComparer.OrdinalIgnoreCase);

        static NPCSegment()
        {
            foreach (MethodInfo method in typeof(NPCSegment).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                foreach (var info in method.GetCustomAttributes<OldGomCommandAttribute>())
                    if (method.ReturnType == typeof(bool)) OldGomChecks.Add(info.Name, (info, method.CreateDelegate<OldGomCheck>()));
                    else OldGomActs.Add(info.Name, (info, method.CreateDelegate<OldGomAct>()));
        }

        /// <summary>null：不归这里管。否则是分好的参数；写错了只剩命令名，并已写日志。</summary>
        private string[] OldGomTokens(OldGomCommandAttribute info, string line)
        {
            string[] tokens = ParseArguments(ScriptLangTokens(line).ToArray());
            int count = tokens.Length - 1;
            if (count >= info.Min && count <= info.Max) return tokens;
            if (info.Shared) return null;
            ScriptPoint.Reject($"参数不对，应写 {info.Usage}");
            return new[] { "BAD" };
        }

        private bool ParseOldGomCheck(string command, string line)
        {
            if (!OldGomChecks.TryGetValue(command, out var entry) || OldGomTokens(entry.Info, line) is not { } tokens) return false;
            CheckList.Add(new NPCChecks(CheckType.OldGom, tokens)); //写错的也加进去，当作不成立
            return true;
        }

        private bool ParseOldGomAct(List<NPCActions> acts, string command, string line)
        {
            if (!OldGomActs.TryGetValue(command, out var entry) || OldGomTokens(entry.Info, line) is not { } tokens) return false;
            if (tokens[0] == "BAD") return true;
            foreach (string page in entry.Info.Pages.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Page.ExternalCallbacks.Add("[@" + page + "]");
            acts.Add(new NPCActions(ActionType.OldGom, tokens));
            return true;
        }

        private bool RunOldGomCheck(PlayerObject player, List<string> param, List<string> raw) =>
            OldGomChecks.TryGetValue(raw[0], out var entry) && entry.Run(this, player, OldGomValues(player, param), raw.ToArray());

        private void RunOldGomAct(PlayerObject player, List<string> param, List<string> raw)
        {
            if (OldGomActs.TryGetValue(raw[0], out var entry)) entry.Run(this, player, OldGomValues(player, param), raw.ToArray());
        }

        private static string[] OldGomValues(PlayerObject player, List<string> param) =>
            param.Select((value, i) => i == 0 ? value.ToUpperInvariant() : SLValue(player, value).Trim()).ToArray();
    }
}
