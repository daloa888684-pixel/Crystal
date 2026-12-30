using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirEnvir
{
    internal static class GomMessageCommands
    {
        private static readonly ConditionalWeakTable<PlayerObject, PlayerOptions> Options = new();

        private sealed class PlayerOptions
        {
            public bool FilterGlobal;
            public readonly HashSet<(GomPanel, byte)> VisibleButtons = new();
            public long NextClick;
        }

        public static bool Parse(List<NPCActions> actions, string[] parts, string line)
        {
            string command = parts[0].ToUpperInvariant();
            int minimum = command switch
            {
                "GUILDNOTICEMSG" or "CHANGEHEARMSGCOLOR" => 4,
                "FILTERGLOBALMSG" or "OPENCLIENTDLG" or "SETCLIPBOARDTEXT" or "SENDHUMVARTOCLIENT" => 2,
                "OPENEMAILDLG" or "OPENSTORAGEVIEW" or "OPENSNDASHOPDLG" => 1,
                "SETITEMBAGBUTTONINFO" or "ETOPENCLIENTDLG" => 3,
                _ => 0,
            };
            if (minimum == 0) return false;
            if (parts.Length < minimum)
            {
                MessageQueue.Instance.Enqueue($"消息脚本命令参数不足：{line}");
                return true;
            }

            int textStart = command switch
            {
                "GUILDNOTICEMSG" => 3,
                "SETCLIPBOARDTEXT" => 1,
                "SETITEMBAGBUTTONINFO" => IsPanel(parts[1]) ? 6 : 5,
                _ => parts.Length,
            };
            var args = new List<string> { command };
            args.AddRange(parts.Skip(1).Take(textStart - 1));
            if (textStart < parts.Length)
                args.Add(string.Join(" ", parts.Skip(textStart)).Trim('"'));
            actions.Add(new NPCActions(ActionType.GomMessage, args.ToArray()));
            return true;
        }

        public static void Run(PlayerObject player, List<string> args, string page)
        {
            if (args[0] == "GUILDNOTICEMSG")
            {
                if (TryColour(args[1], out int foreground) && TryColour(args[2], out int background))
                    Envir.Main.Broadcast(new S.GomNotice { Message = Limit(args[3]), Foreground = foreground, Background = background });
                else
                    BadArguments(args, page);
                return;
            }

            if (player == null || player.Node == null) return;
            if (args[0] != "FILTERGLOBALMSG" && !player.Connection.SupportsGomMessages) return;

            switch (args[0])
            {
                case "CHANGEHEARMSGCOLOR":
                    if (TryEnum(args[1], out ChatType chatType) &&
                        TryColour(args[2], out int foreground) && TryColour(args[3], out int background))
                        player.Enqueue(new S.GomClientAction
                        {
                            Kind = GomClientActionKind.ChatColour, ChatType = chatType,
                            Foreground = foreground, Background = background,
                        });
                    else
                        BadArguments(args, page);
                    break;
                case "FILTERGLOBALMSG":
                    if (TrySwitch(args[1], out bool filter))
                        Options.GetOrCreateValue(player).FilterGlobal = filter;
                    else
                        BadArguments(args, page);
                    break;
                case "ETOPENCLIENTDLG":
                    if (player.Dead || player.Connection.ScriptUiVersion < C.ClientVersion.EtDialogVersion) break;
                    if (!EtDialogRequest.TryParse(args, out var request))
                    {
                        if (args[1] is "12" or "14" or "22" or "27" or "28" or "32")
                            player.ReceiveChat($"本客户端暂未提供 {args[1]} 号独立窗口。", ChatType.System);
                        else
                            BadArguments(args, page);
                        break;
                    }
                    GameFeature feature = request.Id switch
                    {
                        EtDialogId.Ranking => GameFeature.Ranking,
                        EtDialogId.Title => GameFeature.Appearance | GameFeature.Titles,
                        EtDialogId.Fashion => GameFeature.Appearance | GameFeature.Fashion,
                        _ => GameFeature.None
                    };
                    if (request.Mode != EtDialogMode.Hide && player.RefuseClosed(feature)) break;
                    if (request.Id == EtDialogId.Trade && player.TradePartner == null)
                    {
                        if (request.Mode != EtDialogMode.Hide)
                            player.ReceiveChat("双方同意交易后才能打开交易窗口。", ChatType.System);
                        break;
                    }
                    if (request.Id is EtDialogId.Fashion or EtDialogId.Title && request.Mode != EtDialogMode.Hide)
                        player.SendUserExtraInfo(false);
                    player.Enqueue(new S.GomClientAction { Kind = GomClientActionKind.EtDialog, EtDialog = request });
                    break;
                case "OPENCLIENTDLG":
                    if (TryEnum(args[1], out GomClientWindow window))
                        OpenWindow(player, window);
                    else
                        BadArguments(args, page);
                    break;
                case "OPENEMAILDLG":
                    OpenWindow(player, GomClientWindow.Mail);
                    break;
                case "OPENSTORAGEVIEW":
                    OpenWindow(player, GomClientWindow.Storage);
                    break;
                case "OPENSNDASHOPDLG":
                    OpenWindow(player, GomClientWindow.Shop);
                    break;
                case "SETCLIPBOARDTEXT":
                    player.Enqueue(new S.GomClientAction { Kind = GomClientActionKind.CopyText, Text = Limit(args[1]) });
                    break;
                case "SENDHUMVARTOCLIENT":
                    SendVariable(player, args, page);
                    break;
                case "SETITEMBAGBUTTONINFO":
                    SetButton(player, args, page);
                    break;
            }
        }

        private static void OpenWindow(PlayerObject player, GomClientWindow window)
        {
            if (player.Dead) return;
            if (window == GomClientWindow.Storage)
            {
                player.ResetStorageUnlock();
                player.SendStorage();
            }
            player.Enqueue(new S.GomClientAction { Kind = GomClientActionKind.OpenWindow, Window = window });
        }

        private static void SendVariable(PlayerObject player, List<string> args, string page)
        {
            string key = args[1];
            string spec = args.Count > 2 && ScriptVars.TryParseScope(key, out _) ? $"{key} {args[2]}" : key;
            if (spec.Length > 48 || !ScriptVars.TryGetOtherVar(player.Info.Index, spec, out ScriptVars.VarRef variable))
            {
                BadArguments(args, page);
                return;
            }

            player.Enqueue(new S.GomClientAction
            {
                Kind = GomClientActionKind.PublishVariable,
                Key = spec,
                Text = Limit(ScriptVars.GetString(player, variable)),
            });
        }

        private static void SetButton(PlayerObject player, List<string> args, string page)
        {
            GomPanel panel = GomPanel.Bag;
            int offset = 1;
            if (IsPanel(args[1]))
            {
                panel = args[1].Equals("BAG", StringComparison.OrdinalIgnoreCase) ? GomPanel.Bag : GomPanel.Equipment;
                offset++;
            }

            if (args.Count < offset + 2 || !byte.TryParse(args[offset], out byte slot) ||
                slot is < 1 or > 5 || !TrySwitch(args[offset + 1], out bool visible))
            {
                BadArguments(args, page);
                return;
            }

            short x = 0, y = 0;
            if (visible && (args.Count < offset + 4 || !short.TryParse(args[offset + 2], out x) ||
                !short.TryParse(args[offset + 3], out y) || x is < 0 or > 400 || y is < 0 or > 400))
            {
                BadArguments(args, page);
                return;
            }

            PlayerOptions options = Options.GetOrCreateValue(player);
            if (visible) options.VisibleButtons.Add((panel, slot));
            else options.VisibleButtons.Remove((panel, slot));
            player.Enqueue(new S.GomClientAction
            {
                Kind = GomClientActionKind.PanelButton,
                Panel = panel,
                Slot = slot,
                Visible = visible,
                X = x,
                Y = y,
                Text = args.Count > offset + 4 ? Limit(args[offset + 4], 48) : slot.ToString(CultureInfo.InvariantCulture),
            });
        }

        public static void Click(PlayerObject player, C.GomPanelButtonClick packet)
        {
            if (player.Node == null || player.Dead || !Options.TryGetValue(player, out PlayerOptions options) ||
                !options.VisibleButtons.Contains((packet.Panel, packet.Slot)) || Envir.Main.Time < options.NextClick) return;
            options.NextClick = Envir.Main.Time + MainButtons.ClickCooldown;

            NPCScript script = Envir.Main.DefaultNPC;
            string prefix = packet.Panel == GomPanel.Equipment ? "ItemEquipButtonClick" : "ItemBagButtonClick";
            string page = $"[@{prefix}{packet.Slot}]";
            if (script == null || !script.NPCPages.Any(p => string.Equals(p.Key, page, StringComparison.OrdinalIgnoreCase)))
                return;

            player.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Main.Time, script.LoadedObjectID, script.ScriptID, page));
            player.Enqueue(new S.NPCUpdate { NPCID = script.LoadedObjectID });
        }

        public static void Broadcast(IReadOnlyList<PlayerObject> players, Packet packet)
        {
            for (int i = 0; i < players.Count; i++)
            {
                PlayerObject player = players[i];
                if (Options.TryGetValue(player, out PlayerOptions options) && options.FilterGlobal) continue;
                if (packet is S.GomNotice notice && !player.Connection.SupportsGomMessages)
                    player.Enqueue(new S.Chat { Message = notice.Message, Type = ChatType.LineMessage });
                else
                    player.Enqueue(packet);
            }
        }

        private static bool IsPanel(string value) =>
            value.Equals("BAG", StringComparison.OrdinalIgnoreCase) || value.Equals("EQUIP", StringComparison.OrdinalIgnoreCase);

        private static bool TrySwitch(string value, out bool enabled)
        {
            enabled = value == "1";
            return value is "0" or "1";
        }

        private static bool TryEnum<T>(string value, out T result) where T : struct, Enum =>
            Enum.TryParse(value, true, out result) && Enum.IsDefined(result);

        private static bool TryColour(string value, out int colour)
        {
            if (value.Length == 7 && value[0] == '#' &&
                int.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                colour = unchecked((int)0xff000000) | rgb;
                return true;
            }
            if (byte.TryParse(value, out byte shade))
            {
                colour = Color.FromArgb(shade, shade, shade).ToArgb();
                return true;
            }
            colour = 0;
            return false;
        }

        private static string Limit(string value, int maximum = 512) =>
            value.Length <= maximum ? value : value[..maximum];

        private static void BadArguments(IEnumerable<string> args, string page) =>
            MessageQueue.Instance.Enqueue($"消息脚本参数无效 {page}：{string.Join(" ", args)}");
    }
}
