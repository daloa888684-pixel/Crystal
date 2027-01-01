using System.Globalization;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        /// <summary>排版标签里的 item=物品名：换成编号，并把物品资料先发给客户端，鼠标指上去才看得到属性。</summary>
        internal void SendNpcLayoutItems(S.NPCResponse response)
        {
            var items = new List<int>();
            for (int i = 0; i < response.Page.Count; i++)
                response.Page[i] = NpcLayoutExtras.ResolveItems(response.Page[i], FindLayoutItem, items);

            foreach (int index in items) Connection.CheckItemInfo(Envir.GetItemInfo(index));
        }

        private static int FindLayoutItem(string name)
        {
            var info = int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int index) ? Envir.GetItemInfo(index) : null;
            return (info ?? Envir.GetItemInfo(name, out _))?.Index ?? 0;
        }
    }
}
