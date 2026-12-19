using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client.MirObjects
{
    /// <summary>
    /// 人物属性读写 + 自定义 BUFF 的客户端部分（claude/player-attr-buff）。
    /// 服务端发来：CustomBuffDefs（BUFF 名称/图标/说明）、PlayerAttrState（脚本加的属性合计 + 要显示的 BUFF）。
    /// 客户端自己算人物面板，所以要把这些属性加进 UserObject.RefreshStats。
    /// </summary>
    public static class PlayerAttrClient
    {
        public static readonly Dictionary<int, CustomBuffDef> Defs = new Dictionary<int, CustomBuffDef>();

        /// <summary>永久属性来源合计 + 不显示图标的 BUFF 属性（显示图标的 BUFF 属性走 BUFF 栏）。</summary>
        public static Stats AttrStats = new Stats();

        public static void Receive(S.CustomBuffDefs p)
        {
            Defs.Clear();
            foreach (CustomBuffDef def in p.Defs) Defs[def.Id] = def;
        }

        public static void Receive(S.PlayerAttrState p, BuffDialog dialog, UserObject user)
        {
            AttrStats = p.AttrStats ?? new Stats();

            if (dialog != null)
            {
                for (int i = dialog.Buffs.Count - 1; i >= 0; i--)
                {
                    if (dialog.Buffs[i].Type != BuffType.CustomBuff) continue;
                    dialog.RemoveBuff(i);
                    dialog.Buffs.RemoveAt(i);
                }

                foreach (CustomBuffState state in p.Buffs)
                {
                    var buff = new ClientBuff
                    {
                        Type = BuffType.CustomBuff,
                        Visible = false,
                        ObjectID = user?.ObjectID ?? 0,
                        Infinite = state.RemainMs < 0,
                        ExpireTime = state.RemainMs < 0 ? 0 : CMain.Time + state.RemainMs,
                        Stats = state.Stats ?? new Stats(),
                        Values = new[] { state.Id, state.Layers },
                    };
                    dialog.Buffs.Add(buff);
                    dialog.CreateBuff(buff);
                }
            }

            user?.RefreshStats();
        }

        public static CustomBuffDef GetDef(ClientBuff buff)
        {
            if (buff?.Values == null || buff.Values.Length == 0) return null;
            return Defs.TryGetValue(buff.Values[0], out CustomBuffDef def) ? def : null;
        }

        /// <summary>图号：配置里写的图标，没写用一个通用图标。</summary>
        public static int Icon(ClientBuff buff)
        {
            CustomBuffDef def = GetDef(buff);
            return def != null && def.Icon > 0 ? def.Icon : 166;
        }

        /// <summary>BUFF 提示的标题和说明（属性、剩余时间由 BuffDialog 照常接在后面）。</summary>
        public static string Title(ClientBuff buff)
        {
            CustomBuffDef def = GetDef(buff);
            int layers = buff?.Values != null && buff.Values.Length > 1 ? buff.Values[1] : 1;
            string text = def?.Name ?? ("BUFF" + (buff?.Values != null && buff.Values.Length > 0 ? buff.Values[0] : 0));
            if ((def != null && def.MaxLayer > 1) || layers > 1) text += string.Format("（{0} 层）", layers);
            text += "\n";
            if (!string.IsNullOrEmpty(def?.Desc)) text += def.Desc + "\n";
            return text;
        }

        /// <summary>换角色/退回选人时清掉。</summary>
        public static void Clear()
        {
            AttrStats = new Stats();
        }
    }
}
