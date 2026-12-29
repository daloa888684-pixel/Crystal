using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 主界面常驻按钮（feature: claude/main-buttons）。
    /// 服务端配置一组常驻在玩家主界面上的按钮（活动、排行、签到、充值这类入口），点了跑默认 NPC 脚本（00Default）里的页面。
    /// 脚本能按玩家或全服显示/隐藏按钮、改文字、加角标、闪烁、挂倒计时。
    /// 配置：Configs\MainButtons.ini（不存在时自动生成一份带中文说明的默认配置）。GM 命令 @重载主界面按钮 不用重启。
    ///
    /// 状态分三层，后面的盖前面的：配置文件 → 全服状态（脚本命令带“全服”）→ 个人状态（脚本命令不带“全服”）。
    /// 全服状态和个人状态只在内存里：重启服务端清掉全服状态，玩家下线清掉个人状态（要长期保留请在 [@_Login] 里按变量重新设）。
    /// </summary>
    public static class MainButtons
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;
        private static Envir Envir => Envir.Main;

        public const int MaxButtons = 50;

        public static string IniPath => Path.Combine(Settings.ConfigPath, "MainButtons.ini");

        #region 配置

        private class ButtonConfig
        {
            public string Name = string.Empty;
            public string Text = string.Empty;
            public string Hint = string.Empty;
            public string Library = "Prguse";
            public int Index = -1, HoverIndex = -1, PressIndex = -1;
            public bool HasPos;
            public short X, Y, Width, Height;
            public int TextColour = Color.White.ToArgb();
            public int BackColour = Color.FromArgb(255, 70, 50, 26).ToArgb();
            public bool Show = true;
            public string Page = string.Empty;   //[@_xxx] 形式，空 = [@_MainButton(名字)]
            public string Chat = string.Empty;   //点了以后当成玩家在聊天框输入（只认 @ 开头的命令）
            public bool AllowDead;
            public int Order;
        }

        public static bool Enabled = true;
        public static int ClickCooldown = 500;   //毫秒
        private static MainButtonLayout _layout = new MainButtonLayout();
        private static List<ButtonConfig> _buttons = new List<ButtonConfig>();
        private static Dictionary<string, ButtonConfig> _byName = new Dictionary<string, ButtonConfig>(StringComparer.OrdinalIgnoreCase);

        public static void Load()
        {
            try
            {
                if (!Directory.Exists(Settings.ConfigPath)) Directory.CreateDirectory(Settings.ConfigPath);
                if (!File.Exists(IniPath)) File.WriteAllText(IniPath, DefaultIni(), new UTF8Encoding(false));

                var ini = ReadIni(IniPath);
                MainButtonLayout layout = new MainButtonLayout();

                bool enabled = GetBool(ini, "MainButtons", "Enabled", true);
                int cooldown = Math.Clamp(GetInt(ini, "MainButtons", "ClickCooldown", 500), 0, 60000);
                layout.Anchor = ParseAnchor(Get(ini, "MainButtons", "Anchor"));
                layout.OffsetX = (short)Math.Clamp(GetInt(ini, "MainButtons", "OffsetX", 0), -4000, 4000);
                layout.OffsetY = (short)Math.Clamp(GetInt(ini, "MainButtons", "OffsetY", 0), -4000, 4000);
                layout.PerLine = (byte)Math.Clamp(GetInt(ini, "MainButtons", "PerLine", 6), 1, 50);
                layout.Spacing = (byte)Math.Clamp(GetInt(ini, "MainButtons", "Spacing", 4), 0, 100);
                layout.Width = (short)Math.Clamp(GetInt(ini, "MainButtons", "Width", 48), 8, 400);
                layout.Height = (short)Math.Clamp(GetInt(ini, "MainButtons", "Height", 48), 8, 400);
                layout.Vertical = GetBool(ini, "MainButtons", "Vertical", false);

                List<ButtonConfig> buttons = new List<ButtonConfig>();
                Dictionary<string, ButtonConfig> byName = new Dictionary<string, ButtonConfig>(StringComparer.OrdinalIgnoreCase);
                List<string> problems = new List<string>();

                for (int i = 1; i <= MaxButtons; i++)
                {
                    string section = "Button" + i;
                    if (!ini.ContainsKey(section)) continue;
                    if (!GetBool(ini, section, "Enabled", true)) continue;

                    ButtonConfig b = new ButtonConfig { Order = i };
                    b.Name = (Get(ini, section, "Name") ?? string.Empty).Trim();
                    if (b.Name.Length == 0 || b.Name.Contains(' '))
                    {
                        problems.Add(section + " 没写 Name 或 Name 里有空格");
                        continue;
                    }
                    if (byName.ContainsKey(b.Name))
                    {
                        problems.Add(section + " 的 Name=" + b.Name + " 和前面的按钮重名");
                        continue;
                    }

                    b.Text = Get(ini, section, "Text") ?? string.Empty;
                    b.Hint = Get(ini, section, "Hint") ?? string.Empty;
                    b.Library = (Get(ini, section, "Library") ?? "Prguse").Trim();
                    b.Index = GetInt(ini, section, "Image", -1);
                    b.HoverIndex = GetInt(ini, section, "HoverImage", -1);
                    b.PressIndex = GetInt(ini, section, "PressImage", -1);
                    b.Width = (short)Math.Clamp(GetInt(ini, section, "Width", 0), 0, 400);
                    b.Height = (short)Math.Clamp(GetInt(ini, section, "Height", 0), 0, 400);

                    string x = Get(ini, section, "X"), y = Get(ini, section, "Y");
                    if (!string.IsNullOrWhiteSpace(x) && !string.IsNullOrWhiteSpace(y)
                        && int.TryParse(x.Trim(), out int px) && int.TryParse(y.Trim(), out int py))
                    {
                        b.HasPos = true;
                        b.X = (short)Math.Clamp(px, -4000, 4000);
                        b.Y = (short)Math.Clamp(py, -4000, 4000);
                    }

                    b.TextColour = ParseColour(Get(ini, section, "TextColor"), b.TextColour);
                    b.BackColour = ParseColour(Get(ini, section, "BackColor"), b.BackColour);
                    b.Show = GetBool(ini, section, "Show", true);
                    b.AllowDead = GetBool(ini, section, "AllowDead", false);
                    b.Order = GetInt(ini, section, "Order", i);

                    string page = (Get(ini, section, "Page") ?? string.Empty).Trim();
                    b.Page = page.Length == 0 ? "[@_MainButton(" + b.Name + ")]" : NormalisePage(page);

                    string chat = (Get(ini, section, "Chat") ?? string.Empty).Trim();
                    if (chat.Length > 0 && !chat.StartsWith("@"))
                        problems.Add(section + " 的 Chat 只能写 @ 开头的命令，已忽略：" + chat);
                    else
                        b.Chat = chat;

                    if (b.Index < 0 && b.Text.Length == 0)
                        b.Text = b.Name;

                    buttons.Add(b);
                    byName[b.Name] = b;
                }

                buttons = buttons.OrderBy(b => b.Order).ToList();

                Enabled = enabled;
                ClickCooldown = cooldown;
                _layout = layout;
                _buttons = buttons;
                _byName = byName;
                _version++;

                MessageQueue.Enqueue(string.Format("主界面常驻按钮：{0}，配置了 {1} 个按钮。", Enabled ? "已开启" : "已关闭", buttons.Count));
                foreach (string problem in problems)
                    MessageQueue.Enqueue("主界面常驻按钮：" + problem);
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("主界面常驻按钮配置读取失败（Configs\\MainButtons.ini）：" + ex.Message);
            }
        }

        private static string NormalisePage(string page)
        {
            page = page.Trim();
            if (page.StartsWith("[") && page.EndsWith("]")) page = page.Substring(1, page.Length - 2).Trim();
            if (page.StartsWith("@")) page = page.Substring(1);
            //00Default 只加载 [@_ 开头的页面，所以自动补上下划线：@活动 → [@_活动]
            if (!page.StartsWith("_")) page = "_" + page;
            return "[@" + page + "]";
        }

        private static byte ParseAnchor(string text)
        {
            switch ((text ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "1": case "LEFTBOTTOM": case "左下": return 1;
                case "2": case "RIGHTTOP": case "右上": return 2;
                case "3": case "LEFTTOP": case "左上": return 3;
                case "4": case "TOPCENTER": case "TOP": case "上中": case "上方居中": return 4;
                default: return 0; //右下
            }
        }

        private static readonly Dictionary<string, Color> ChineseColours = new Dictionary<string, Color>
        {
            ["白"] = Color.White, ["白色"] = Color.White,
            ["红"] = Color.Red, ["红色"] = Color.Red,
            ["黄"] = Color.Yellow, ["黄色"] = Color.Yellow,
            ["金"] = Color.Gold, ["金色"] = Color.Gold,
            ["绿"] = Color.Lime, ["绿色"] = Color.Lime,
            ["蓝"] = Color.DeepSkyBlue, ["蓝色"] = Color.DeepSkyBlue,
            ["紫"] = Color.Violet, ["紫色"] = Color.Violet,
            ["橙"] = Color.Orange, ["橙色"] = Color.Orange,
            ["灰"] = Color.Gray, ["灰色"] = Color.Gray,
            ["黑"] = Color.Black, ["黑色"] = Color.Black,
        };

        /// <summary>颜色：#RRGGBB、#AARRGGBB、英文颜色名（Gold）、中文（金/红/绿…）。认不出就用默认。</summary>
        public static int ParseColour(string text, int def)
        {
            if (string.IsNullOrWhiteSpace(text)) return def;
            text = text.Trim();

            if (ChineseColours.TryGetValue(text, out Color cn)) return cn.ToArgb();

            if (text.StartsWith("#")) text = text.Substring(1);
            if ((text.Length == 6 || text.Length == 8) && uint.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out uint hex))
                return text.Length == 6 ? unchecked((int)(0xFF000000u | hex)) : unchecked((int)hex);

            Color named = Color.FromName(text);
            return named.IsKnownColor ? named.ToArgb() : def;
        }

        #endregion

        #region 状态（全服 / 个人）

        /// <summary>脚本改过的东西。null = 没改过，跟上一层走。</summary>
        private class ButtonState
        {
            public bool? Show;
            public string Text, Badge;
            public bool? Flash;
            public long TimeEnd = -2;   //-2 = 没改过；-1 = 清掉倒计时；其他 = Envir.Time 到这个时刻结束
            public bool HideOnEnd;

            public bool Empty => Show == null && Text == null && Badge == null && Flash == null && TimeEnd == -2;
        }

        private class PlayerState
        {
            public Dictionary<string, ButtonState> Buttons = new Dictionary<string, ButtonState>(StringComparer.OrdinalIgnoreCase);
            public int SentVersion = -1;
            public bool Dirty = true;
            public long NextClick;
        }

        private static readonly Dictionary<string, ButtonState> _global = new Dictionary<string, ButtonState>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConditionalWeakTable<PlayerObject, PlayerState> _players = new ConditionalWeakTable<PlayerObject, PlayerState>();
        private static int _version = 1;
        private static long _nextExpiryCheck;

        private static ButtonState GetState(Dictionary<string, ButtonState> dict, string name)
        {
            if (!dict.TryGetValue(name, out ButtonState state))
                dict[name] = state = new ButtonState();
            return state;
        }

        /// <summary>合并三层，算出这个玩家眼里这个按钮现在的样子。返回 null = 不显示。</summary>
        private static MainButtonInfo Resolve(ButtonConfig cfg, PlayerState ps)
        {
            bool show = cfg.Show;
            string text = cfg.Text, badge = string.Empty;
            bool flash = false;
            long timeEnd = -1;
            bool hideOnEnd = false;

            void Apply(ButtonState s)
            {
                if (s == null) return;
                if (s.Show.HasValue) show = s.Show.Value;
                if (s.Text != null) text = s.Text;
                if (s.Badge != null) badge = s.Badge;
                if (s.Flash.HasValue) flash = s.Flash.Value;
                if (s.TimeEnd != -2) { timeEnd = s.TimeEnd; hideOnEnd = s.HideOnEnd; }
            }

            _global.TryGetValue(cfg.Name, out ButtonState g);
            Apply(g);
            ButtonState p = null;
            ps?.Buttons.TryGetValue(cfg.Name, out p);
            Apply(p);

            int seconds = -1;
            if (timeEnd >= 0)
            {
                long left = timeEnd - Envir.Time;
                if (left <= 0)
                {
                    if (hideOnEnd) return null;
                }
                else
                    seconds = (int)Math.Min(int.MaxValue, (left + 999) / 1000);
            }

            if (!show) return null;

            return new MainButtonInfo
            {
                Name = cfg.Name,
                Text = text ?? string.Empty,
                Hint = cfg.Hint,
                Library = cfg.Library,
                Index = cfg.Index,
                HoverIndex = cfg.HoverIndex,
                PressIndex = cfg.PressIndex,
                HasPos = cfg.HasPos,
                X = cfg.X,
                Y = cfg.Y,
                Width = cfg.Width,
                Height = cfg.Height,
                TextColour = cfg.TextColour,
                BackColour = cfg.BackColour,
                Badge = badge ?? string.Empty,
                Flash = flash,
                Seconds = seconds,
                HideOnEnd = hideOnEnd,
            };
        }

        /// <summary>这个按钮对这个玩家现在显示不显示（CHECKMAINBUTTON 用）。</summary>
        public static bool IsVisible(PlayerObject player, string name)
        {
            if (!Enabled || player == null || string.IsNullOrWhiteSpace(name)) return false;
            if (!_byName.TryGetValue(name.Trim(), out ButtonConfig cfg)) return false;
            return Resolve(cfg, _players.GetOrCreateValue(player)) != null;
        }

        private static void MarkAllDirty() => _version++;

        private static void MarkDirty(PlayerObject player) => _players.GetOrCreateValue(player).Dirty = true;

        #endregion

        #region 发给客户端

        /// <summary>每次 PlayerObject.Process 调一次：登录、重载、全服或个人状态变了就整张重发。</summary>
        public static void Process(PlayerObject player)
        {
            if (player == null || player.Node == null) return;

            //全服倒计时到点了而且要“结束后隐藏”：发一次新表（客户端自己也会藏，这里是防客户端时间不准）
            if (Envir.Time >= _nextExpiryCheck)
            {
                _nextExpiryCheck = Envir.Time + 1000;
                CheckExpired();
            }

            PlayerState ps = _players.GetOrCreateValue(player);
            if (!ps.Dirty && ps.SentVersion == _version) return;

            ps.Dirty = false;
            ps.SentVersion = _version;
            Send(player, ps);
        }

        private static void CheckExpired()
        {
            bool changed = false;
            foreach (var pair in _global)
            {
                ButtonState s = pair.Value;
                if (s.TimeEnd >= 0 && s.TimeEnd <= Envir.Time)
                {
                    if (s.HideOnEnd) s.Show = false;
                    s.TimeEnd = -1;
                    s.HideOnEnd = false;
                    changed = true;
                }
            }
            if (changed) MarkAllDirty();
        }

        private static void Send(PlayerObject player, PlayerState ps)
        {
            S.MainButtonList packet = new S.MainButtonList { Enabled = Enabled, Layout = _layout };

            if (Enabled)
            {
                foreach (ButtonConfig cfg in _buttons)
                {
                    MainButtonInfo info = Resolve(cfg, ps);
                    if (info != null) packet.Buttons.Add(info);
                }
            }

            player.Enqueue(packet);
        }

        #endregion

        #region 点按钮

        public static void Click(PlayerObject player, string name)
        {
            if (player == null || player.Node == null || !Enabled || string.IsNullOrWhiteSpace(name) || name.Length > 40) return;

            PlayerState ps = _players.GetOrCreateValue(player);
            if (Envir.Time < ps.NextClick) return;
            ps.NextClick = Envir.Time + ClickCooldown;

            if (!_byName.TryGetValue(name.Trim(), out ButtonConfig cfg) || Resolve(cfg, ps) == null)
            {
                ps.Dirty = true; //客户端的表旧了，重发一次
                return;
            }

            if (player.Dead && !cfg.AllowDead)
            {
                player.ReceiveChat("死亡状态不能使用这个按钮。", ChatType.System);
                return;
            }

            if (cfg.Chat.Length > 0)
            {
                if (player.Dead)
                {
                    using var run = ScriptRun.Begin(player);
                    player.Chat(cfg.Chat);
                }
                else player.Chat(cfg.Chat);
                return;
            }

            NPCScript script = Envir.DefaultNPC;
            if (script == null) return;

            if (!script.NPCPages.Any(x => string.Equals(x.Key, cfg.Page, StringComparison.OrdinalIgnoreCase)))
            {
                MessageQueue.Enqueue(string.Format("主界面常驻按钮：按钮 {0} 要跑的页面 {1} 在 00Default 里没找到。", cfg.Name, cfg.Page));
                if (player.IsGM) player.ReceiveChat(string.Format("[GM] 按钮 {0} 的脚本页面 {1} 没写（Envir\\NPCs\\00Default.txt）。", cfg.Name, cfg.Page), ChatType.System);
                return;
            }

            //和 PlayerObject.CallDefaultNPC 一样：排队到下一帧，用默认 NPC 打开这个页面（页面里有 #SAY 就弹对话框）
            player.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Time, script.LoadedObjectID, script.ScriptID, cfg.Page)
                { AllowDeadNpc = player.Dead && cfg.AllowDead });
            player.Enqueue(new S.NPCUpdate { NPCID = script.LoadedObjectID });
        }

        #endregion

        #region 脚本

        //#ACT 参数（NPCSegment.MainButtons.cs 解析后）：
        //  SHOW 名字 [全服] / HIDE 名字 [全服]
        //  TEXT 名字 文字... [全服]
        //  BADGE 名字 角标 [全服]
        //  FLASH 名字 1/0 [全服]
        //  TIME 名字 秒数 [隐藏] [全服]
        //  RESET 名字 [全服]

        private static bool IsGlobalWord(string s) =>
            string.Equals(s, "全服", StringComparison.Ordinal) || string.Equals(s, "ALL", StringComparison.OrdinalIgnoreCase);

        private static bool IsHideWord(string s) =>
            string.Equals(s, "隐藏", StringComparison.Ordinal) || string.Equals(s, "HIDE", StringComparison.OrdinalIgnoreCase);

        private static bool IsAllButtons(string s) =>
            string.Equals(s, "全部", StringComparison.Ordinal) || string.Equals(s, "*", StringComparison.Ordinal);

        /// <summary>
        /// 执行脚本命令。player 为 null（全局脚本、定时器）时一律按“全服”处理。
        /// param[0]=子命令，param[1]=按钮名，后面是参数；参数里的空格已经被拆开，这里重新按空格拆一次再拼。
        /// </summary>
        public static void Act(PlayerObject player, IList<string> param, string pageKey)
        {
            if (param == null || param.Count < 2) return;

            List<string> words = new List<string> { param[0] };
            for (int i = 1; i < param.Count; i++)
                words.AddRange((param[i] ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (words.Count < 2) return;

            string sub = words[0];
            string name = words[1];

            bool global = player == null;
            if (words.Count > 2 && IsGlobalWord(words[^1]))
            {
                global = true;
                words.RemoveAt(words.Count - 1);
            }

            List<string> targets;
            if (IsAllButtons(name))
                targets = _buttons.Select(b => b.Name).ToList();
            else if (_byName.ContainsKey(name))
                targets = new List<string> { _byName[name].Name };
            else
            {
                MessageQueue.Enqueue(string.Format("主界面常驻按钮：脚本里的按钮 {0} 在 MainButtons.ini 里没有，页面 {1}", name, pageKey));
                return;
            }

            Dictionary<string, ButtonState> dict = global ? _global : _players.GetOrCreateValue(player).Buttons;

            foreach (string target in targets)
            {
                switch (sub)
                {
                    case "SHOW":
                        {
                            var s = GetState(dict, target);
                            // 个人到期状态只在合成按钮时判定，显式重开时移除已经结束的旧计时。
                            if (s.TimeEnd >= 0 && s.TimeEnd <= Envir.Time)
                            {
                                s.TimeEnd = -1;
                                s.HideOnEnd = false;
                            }
                            s.Show = true;
                        }
                        break;
                    case "HIDE":
                        GetState(dict, target).Show = false;
                        break;
                    case "TEXT":
                        GetState(dict, target).Text = words.Count > 2 ? string.Join(" ", words.Skip(2)) : string.Empty;
                        break;
                    case "BADGE":
                        {
                            string badge = words.Count > 2 ? string.Join(" ", words.Skip(2)) : string.Empty;
                            if (badge == "0" || badge == "-" || badge == "无" || badge == "清除") badge = string.Empty;
                            GetState(dict, target).Badge = badge;
                        }
                        break;
                    case "FLASH":
                        {
                            string v = words.Count > 2 ? words[2] : "1";
                            switch (v.ToUpperInvariant())
                            {
                                case "1": case "TRUE": case "ON": case "开": case "是":
                                    GetState(dict, target).Flash = true;
                                    break;
                                case "0": case "FALSE": case "OFF": case "关": case "否":
                                    GetState(dict, target).Flash = false;
                                    break;
                                default: return;
                            }
                        }
                        break;
                    case "TIME":
                        {
                            if (words.Count < 3 || !long.TryParse(words[2], out long seconds) || seconds < 0) return;
                            ButtonState s = GetState(dict, target);
                            if (seconds == 0)
                            {
                                s.TimeEnd = -1;
                                s.HideOnEnd = false;
                            }
                            else
                            {
                                s.TimeEnd = Envir.Time + Math.Min(seconds, 365L * 24 * 3600) * 1000;
                                s.HideOnEnd = words.Count > 3 && IsHideWord(words[3]);
                            }
                        }
                        break;
                    case "RESET":
                        dict.Remove(target);
                        break;
                    default:
                        MessageQueue.Enqueue("主界面常驻按钮：不认识的脚本子命令 " + sub + "，页面 " + pageKey);
                        return;
                }

                if (dict.TryGetValue(target, out ButtonState left) && left.Empty) dict.Remove(target);
            }

            if (global) MarkAllDirty();
            else MarkDirty(player);
        }

        #endregion

        #region GM 命令

        public static bool ProcessCommand(PlayerObject player, string[] parts)
        {
            if (player == null || parts == null || parts.Length == 0) return false;

            switch (parts[0].ToUpper())
            {
                case "重载主界面按钮":
                case "RELOADMAINBUTTON":
                    if (!player.IsGM) return false;
                    Load();
                    player.ReceiveChat(string.Format("主界面常驻按钮配置已重载（{0}，{1} 个按钮），在线玩家会自动收到新按钮。全服和个人状态保留。", Enabled ? "开启" : "关闭", _buttons.Count), ChatType.System);
                    return true;

                case "清除主界面按钮状态":
                case "RESETMAINBUTTONSTATE":
                    if (!player.IsGM) return false;
                    _global.Clear();
                    MarkAllDirty();
                    player.ReceiveChat("主界面常驻按钮的全服状态已清除（回到配置文件的样子；个人状态不动）。", ChatType.System);
                    return true;
            }

            return false;
        }

        #endregion

        #region ini

        /// <summary>很简单的 ini：[节] 和 键=值，; # // 开头是注释，键不分大小写。</summary>
        private static Dictionary<string, Dictionary<string, string>> ReadIni(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> current = null;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("//")) continue;

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (!result.TryGetValue(name, out current))
                    {
                        current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        result[name] = current;
                    }
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0 || current == null) continue;
                current[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            return result;
        }

        private static string Get(Dictionary<string, Dictionary<string, string>> ini, string section, string key)
        {
            if (ini.TryGetValue(section, out var s) && s.TryGetValue(key, out string v)) return v;
            return null;
        }

        private static int GetInt(Dictionary<string, Dictionary<string, string>> ini, string section, string key, int def)
        {
            string v = Get(ini, section, key);
            if (string.IsNullOrWhiteSpace(v)) return def;
            return int.TryParse(v.Trim(), out int result) ? result : ConfigReport.Bad(IniPath, section, key, ConfigReport.Integer, def);
        }

        private static bool GetBool(Dictionary<string, Dictionary<string, string>> ini, string section, string key, bool def)
        {
            string v = Get(ini, section, key);
            if (string.IsNullOrWhiteSpace(v)) return def;
            v = v.Trim();
            if (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "是" || v == "开") return true;
            if (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "否" || v == "关") return false;
            return string.IsNullOrWhiteSpace(v) ? def : ConfigReport.Bad(IniPath, section, key, ConfigReport.Switch, def);
        }

        private static string DefaultIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; ==========================================================");
            sb.AppendLine("; 主界面常驻按钮配置（Configs\\MainButtons.ini）");
            sb.AppendLine("; 在玩家主界面上常驻一组按钮（活动、排行、签到、充值这类入口），点了跑默认 NPC 脚本（Envir\\NPCs\\00Default.txt）里的页面。");
            sb.AppendLine("; 改完在游戏里用 GM 命令 @重载主界面按钮 生效，不用重启。");
            sb.AppendLine("; 注释写在单独一行，用 ; 开头。");
            sb.AppendLine("; ==========================================================");
            sb.AppendLine();
            sb.AppendLine("[MainButtons]");
            sb.AppendLine("; 总开关。关掉后所有按钮都不显示，点了也没用。");
            sb.AppendLine("Enabled=true");
            sb.AppendLine("; 按钮条放哪：右下（主界面上方靠右，默认）、左下（主界面上方靠左）、右上、左上、上中");
            sb.AppendLine("Anchor=右下");
            sb.AppendLine("; 整条再挪一点：OffsetX 正数往右、负数往左；OffsetY 正数往下、负数往上（像素）");
            sb.AppendLine("OffsetX=0");
            sb.AppendLine("OffsetY=0");
            sb.AppendLine("; 一行放几个，放满了换一行（右下/左下往上换行，右上/左上/上中往下换行）");
            sb.AppendLine("PerLine=6");
            sb.AppendLine("; true = 竖着排（先排满一列再换列，PerLine 就是一列几个）");
            sb.AppendLine("Vertical=false");
            sb.AppendLine("; 按钮之间空几像素");
            sb.AppendLine("Spacing=4");
            sb.AppendLine("; 按钮默认大小（文字按钮用；图片按钮默认用图片本身的大小）");
            sb.AppendLine("Width=48");
            sb.AppendLine("Height=48");
            sb.AppendLine("; 同一个玩家两次点击最少隔多少毫秒（防连点刷脚本）");
            sb.AppendLine("ClickCooldown=500");
            sb.AppendLine();
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine("; 每个按钮一节：[Button1] 到 [Button50]。没写的节 = 没有这个按钮。");
            sb.AppendLine("; Name=按钮名（必填，不能有空格，不能重名；脚本命令靠它认按钮）");
            sb.AppendLine("; Text=按钮上的字（文字按钮不写就显示 Name；图片按钮可以不写）");
            sb.AppendLine("; Hint=鼠标停在按钮上显示的提示");
            sb.AppendLine("; Library=图库名（Prguse、Prguse2、Prguse3、UI_32bit、BuffIcon、Items、MagIcon、MagIcon2、Title、Help）");
            sb.AppendLine("; Image=图片编号（不写或 -1 = 文字按钮）  HoverImage=鼠标停上去换的图  PressImage=按下去换的图");
            sb.AppendLine("; Width / Height=这个按钮的大小（不写用上面的默认大小或图片大小）");
            sb.AppendLine("; X / Y=这个按钮单独放在屏幕哪个坐标，不参加自动排列。负数 = 从屏幕右边/下边往回数，比如 X=-60 Y=200");
            sb.AppendLine("; TextColor / BackColor=文字颜色 / 文字按钮底色：#RRGGBB、#AARRGGBB、Gold 这种英文名，或 金/红/绿/蓝/紫/橙/白/黄/灰/黑");
            sb.AppendLine("; Show=开服时默认显示不显示（脚本可以按玩家或全服改）");
            sb.AppendLine("; Page=点了跑 00Default 里哪个页面。00Default 只认 [@_ 开头的页面，所以 Page=@_活动入口 就是 [@_活动入口]；少写下划线也会自动补上。不写就是 [@_MainButton(按钮名)]");
            sb.AppendLine("; Chat=点了以后当成玩家自己在聊天框输入这条命令（只认 @ 开头，比如 @BOSS）。写了 Chat 就不跑 Page");
            sb.AppendLine("; AllowDead=死了能不能点（默认不能）");
            sb.AppendLine("; Order=排列顺序，小的在前（不写就按节号）");
            sb.AppendLine("; Enabled=false 可以临时去掉这个按钮");
            sb.AppendLine("; ----------------------------------------------------------");
            sb.AppendLine();
            sb.AppendLine("[Button1]");
            sb.AppendLine("Name=活动");
            sb.AppendLine("Text=活动");
            sb.AppendLine("Hint=今日活动");
            sb.AppendLine("TextColor=金");
            sb.AppendLine("Page=@_主界面_活动");
            sb.AppendLine();
            sb.AppendLine("[Button2]");
            sb.AppendLine("Name=签到");
            sb.AppendLine("Text=签到");
            sb.AppendLine("Hint=每日签到领奖励");
            sb.AppendLine("Page=@_主界面_签到");
            sb.AppendLine();
            sb.AppendLine("[Button3]");
            sb.AppendLine("Name=BOSS");
            sb.AppendLine("Text=BOSS");
            sb.AppendLine("Hint=BOSS 刷新时间");
            sb.AppendLine("Chat=@BOSS");
            sb.AppendLine();
            sb.AppendLine("[Button4]");
            sb.AppendLine("Name=排行");
            sb.AppendLine("Text=排行");
            sb.AppendLine("Hint=排行榜");
            sb.AppendLine("Page=@_主界面_排行");
            sb.AppendLine();
            sb.AppendLine("[Button5]");
            sb.AppendLine("Name=充值");
            sb.AppendLine("Text=充值");
            sb.AppendLine("Hint=充值");
            sb.AppendLine("TextColor=#FFD700");
            sb.AppendLine("BackColor=#8B1A1A");
            sb.AppendLine("; 默认不显示，等脚本 SHOWMAINBUTTON 充值 全服 打开");
            sb.AppendLine("Show=false");
            sb.AppendLine("Page=@_主界面_充值");
            sb.AppendLine();
            sb.AppendLine("; 图片按钮的写法（把 Enabled 改成 true 试试，图片编号按自己的图库改）：");
            sb.AppendLine("[Button6]");
            sb.AppendLine("Enabled=false");
            sb.AppendLine("Name=商城");
            sb.AppendLine("Hint=商城");
            sb.AppendLine("Library=Prguse");
            sb.AppendLine("Image=1903");
            sb.AppendLine("HoverImage=1904");
            sb.AppendLine("PressImage=1905");
            sb.AppendLine("Page=@_主界面_商城");
            return sb.ToString();
        }

        #endregion
    }
}
