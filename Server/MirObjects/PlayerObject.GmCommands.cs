using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private bool _viewWhisper;

        private void ForwardGmWhisper(PlayerObject recipient, string message)
        {
            foreach (PlayerObject viewer in Envir.Players)
            {
                if (!viewer._viewWhisper || viewer == this || viewer == recipient ||
                    !GmCommandConfig.CanViewWhisper(viewer)) continue;

                viewer.ReceiveChat($"[私聊] {Name} → {recipient.Name}：{message}", ChatType.Hint);
            }
        }

        private void SendGmAnnouncement(string message, List<ChatItem> linkedItems)
        {
            string announcement = ProcessChatItems($"(*){Name}:{message}", Envir.Players, linkedItems);
            Envir.Broadcast(new S.Chat { Message = announcement, Type = ChatType.Announcement });
        }

        private bool RequireCommandGm(bool allowTestServer = false)
        {
            if (IsGM || (allowTestServer && Settings.TestServer)) return true;

            CommandFeedback("你不是 GM。");
            return false;
        }

        private void CommandFeedback(string message) => ReceiveChat(message, ChatType.System);

        private void AmbiguousCommandName(string kind, string name, int matches) =>
            CommandFeedback($"{kind}中文名「{name}」匹配 {matches} 条，请使用英文内部名。");

        private static T FindCommandAlias<T>(IEnumerable<T> entries, string name, Func<T, string> alias, out int matches)
            where T : class
        {
            T result = null;
            matches = 0;
            foreach (T entry in entries)
            {
                if (!string.Equals(alias(entry), name, StringComparison.OrdinalIgnoreCase)) continue;

                result = entry;
                matches++;
            }

            return matches == 1 ? result : null;
        }

        private ItemInfo FindCommandItem(string name)
        {
            ItemInfo info = int.TryParse(name, out int index) ? Envir.GetItemInfo(index) : Envir.GetItemInfo(name);
            if (info != null) return info;

            info = GmDatabaseNameAliases.Item(Envir, name);
            if (info != null) return info;

            info = FindCommandAlias(Envir.ItemInfoList, name, item => DisplayNames.Item(item.Name, item.BaseName), out int matches);
            if (matches > 1) AmbiguousCommandName("物品", name, matches);
            else if (info == null) CommandFeedback($"物品不存在：{name}。");
            return info;
        }

        private MonsterInfo FindCommandMonster(string name)
        {
            MonsterInfo info = int.TryParse(name, out int index) ? Envir.GetMonsterInfo(index, false) : Envir.GetMonsterInfo(name);
            if (info != null) return info;

            info = GmDatabaseNameAliases.Monster(Envir, name);
            if (info != null) return info;

            info = FindCommandAlias(Envir.MonsterInfoList, name, monster => monster.GameName, out int matches);
            if (matches > 1) AmbiguousCommandName("怪物", name, matches);
            else if (info == null) CommandFeedback($"怪物不存在：{name}。");
            return info;
        }

        private Map FindCommandMap(string name, int instance)
        {
            Map map = Envir.GetMapByNameAndInstance(name, instance);
            if (map != null) return map;

            if (!Envir.MapList.Any(entry => string.Equals(entry.Info.FileName, name, StringComparison.CurrentCultureIgnoreCase)))
            {
                IEnumerable<MapInfo> maps = Envir.MapList.Select(entry => entry.Info)
                    .DistinctBy(entry => entry.FileName, StringComparer.CurrentCultureIgnoreCase);
                MapInfo info = FindCommandAlias(maps, name, entry => DisplayNames.Map(entry.FileName, entry.Title), out int matches);
                if (matches > 1)
                {
                    AmbiguousCommandName("地图", name, matches);
                    return null;
                }

                if (info != null) map = Envir.GetMapByNameAndInstance(info.FileName, instance);
            }

            if (map == null) CommandFeedback($"地图不存在：{name}（实例 {Math.Max(1, instance)}）。");
            return map;
        }

        private PlayerObject FindCommandPlayer(string name)
        {
            PlayerObject target = Envir.GetPlayer(name);
            if (target == null) CommandFeedback($"玩家不在线：{name}。");
            return target;
        }

        private void MakeCommandItem(string[] parts)
        {
            if (!RequireCommandGm(allowTestServer: true)) return;
            if (parts.Length < 2)
            {
                CommandFeedback("用法：@MAKE 物品名或编号 [数量]。");
                return;
            }

            ItemInfo info = FindCommandItem(parts[1]);
            if (info == null) return;

            ushort count = 1;
            if (parts.Length >= 3 && !ushort.TryParse(parts[2], out count)) count = 1;
            if (count == 0 || info.StackSize == 0)
            {
                CommandFeedback("物品数量或堆叠上限无效。");
                return;
            }

            int created = 0;
            while (created < count)
            {
                ushort stack = (ushort)Math.Min(info.StackSize, count - created);
                UserItem item = Envir.CreateDropItem(info);
                item.GMMade = true;
                item.Count = stack;

                string failure = !CanGainItem(item) ? "背包已满" :
                    (long)CurrentBagWeight + item.Weight > Stats[Stat.BagWeight] ? "负重不够" : null;
                if (failure != null)
                {
                    CommandFeedback(created == 0 ? $"{failure}。" : $"{failure}。已发放 {created}/{count} 个。");
                    break;
                }

                GainItem(item);
                created += stack;
            }

            if (created == 0) return;
            if (created == count)
                CommandFeedback(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemHasBeenCreated, info.FriendlyName, created));
            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerAttemptCreateItem, Name, info.FriendlyName, created));
        }
    }
}
