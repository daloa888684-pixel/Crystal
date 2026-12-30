using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using System.Text.RegularExpressions;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class NPCScript
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public static NPCScript Get(int index)
        {
            return Envir.Scripts[index];
        }

        public static NPCScript GetOrAdd(uint loadedObjectID, string fileName, NPCScriptType type)
        {
            var script = Envir.Scripts.SingleOrDefault(x => x.Value.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase) && x.Value.LoadedObjectID == loadedObjectID).Value;

            if (script != null)
            {
                return script;
            }

            return new NPCScript(loadedObjectID, fileName, type);
        }

        public readonly int ScriptID;
        public readonly uint LoadedObjectID;
        public readonly NPCScriptType Type;
        public readonly string FileName;
        private HashSet<(string File, int Line, string Key)> _missingLinks;

        public const string
            MainKey = "[@MAIN]",
            BuyKey = "[@BUY]",
            SellKey = "[@SELL]",
            BuySellKey = "[@BUYSELL]",
            RepairKey = "[@REPAIR]",
            SRepairKey = "[@SREPAIR]",
            RefineKey = "[@REFINE]",
            RefineCheckKey = "[@REFINECHECK]",
            RefineCollectKey = "[@REFINECOLLECT]",
            ReplaceWedRingKey = "[@REPLACEWEDDINGRING]",
            BuyBackKey = "[@BUYBACK]",
            StorageKey = "[@STORAGE]",
            ConsignKey = "[@CONSIGN]",
            MarketKey = "[@MARKET]",
            CraftKey = "[@CRAFT]",

            GuildCreateKey = "[@CREATEGUILD]",
            RequestWarKey = "[@REQUESTWAR]",
            SendParcelKey = "[@SENDPARCEL]",
            CollectParcelKey = "[@COLLECTPARCEL]",
            AwakeningKey = "[@AWAKENING]",
            DisassembleKey = "[@DISASSEMBLE]",
            DowngradeKey = "[@DOWNGRADE]",
            ResetKey = "[@RESET]",
            PearlBuyKey = "[@PEARLBUY]",
            BuyUsedKey = "[@BUYUSED]",
            BuyNewKey = "[@BUYNEW]",
            BuySellNewKey = "[@BUYSELLNEW]",
            HeroCreateKey = "[@CREATEHERO]",
            HeroManageKey = "[@MANAGEHERO]",

            TradeKey = "[TRADE]",
            RecipeKey = "[RECIPE]",
            TypeKey = "[TYPES]",
            UsedTypeKey = "[USEDTYPES]",
            QuestKey = "[QUESTS]",
            SpeechKey = "[SPEECH]",
            GuildTerritoryKey = "[@GUILDTERRITORY]";


        public List<ItemType> Types = new List<ItemType>();
        public List<ItemType> UsedTypes = new List<ItemType>();
        public List<UserItem> Goods = new List<UserItem>();
        public List<RecipeInfo> CraftGoods = new List<RecipeInfo>();

        public List<NPCPage> NPCSections = new List<NPCPage>();
        public List<NPCPage> NPCPages = new List<NPCPage>();

        private NPCScript(uint loadedObjectID, string fileName, NPCScriptType type)
        {
            ScriptID = ++Envir.ScriptIndex;

            LoadedObjectID = loadedObjectID;
            FileName = fileName;
            Type = type;

            Envir.Scripts.Add(ScriptID, this);
            try
            {
                Compile(reload: false, readGoods: true);
            }
            catch
            {
                Envir.Scripts.Remove(ScriptID);
                throw;
            }
        }

        public void Load() => Compile(reload: true, readGoods: true);

        internal void ReloadFunctionPages() => Compile(reload: true, readGoods: false);

        internal void ReloadLoginPage()
        {
            const string key = "[@_LOGIN]";
            string path = Path.Combine(Settings.NPCPath, FileName + ".txt");
            List<string> lines = ReadScriptLines(path, requireReferences: true);
            if (!lines.Any(line => line.Equals(key, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("默认脚本及其引用中没有 [@_Login] 页面。");

            Stage(reload: true, next => next.NPCPages = next.ParsePages(lines, key), next =>
            {
                var replaced = next.NPCPages.Select(page => page.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                NPCPages = NPCPages.Where(page => !replaced.Contains(page.Key)).Concat(next.NPCPages).ToList();
            });
        }

        public float PriceRate(PlayerObject player, bool baseRate = false)
        {
            var callingNPC = Envir.NPCs.SingleOrDefault(x => x.ObjectID == player.NPCObjectID);

            if (callingNPC == null)
            {
                return 1F;
            }

            if (callingNPC.Conq == null || baseRate)
            {
                return callingNPC.Info.Rate / 100F;
            }

            if (player.MyGuild != null && player.MyGuild.Guildindex == callingNPC.Conq.GuildInfo.Owner)
            {
                return callingNPC.Info.Rate / 100F;
            }
            else
            {
                return (((callingNPC.Info.Rate / 100F) * callingNPC.Conq.GuildInfo.NPCRate) + callingNPC.Info.Rate) / 100F;
            }
        }


        private float GoldShopRate(PlayerObject player, bool baseRate = false) =>
            PriceRate(player, baseRate) * (Settings.GoodsBuyPercent / 100F);

        private static bool HasTaxLimit => CastleFinance.DailyTaxLimit > 0 || CastleFinance.TreasuryLimit > 0;

        private bool ShowTaxNotice(PlayerObject player, string key)
        {
            if (!HasTaxLimit) return false;
            bool taxable = key.ToUpperInvariant() switch
            {
                RepairKey or SRepairKey => true,
                BuyKey or BuySellKey or BuyNewKey or BuySellNewKey => Settings.GoodsBuyPercent > 0,
                BuyBackKey or BuyUsedKey => Settings.GoodsOn && Settings.GoodsBuyPercent > 0,
                _ => false
            };
            // 比较含税和免税两档，普通商店调价、城主行会免税都不提示。
            return taxable && PriceRate(player) > PriceRate(player, true);
        }

        // 一个窗口只有一个倍率。满额时报免税价，还能收一部分时无法用同一倍率表示每件物品的实扣。
        private float QuoteRate(PlayerObject player, bool shop)
        {
            bool full = HasTaxLimit && NPCObject.Get(player.NPCObjectID)?.Conq?.GuildInfo.AcceptableTax(1) == 0;
            return shop ? GoldShopRate(player, full) : PriceRate(player, full);
        }

        public void LoadInfo() => Compile(reload: true, readGoods: false);

        private List<string> ReadScriptLines(string path, bool requireReferences = false)
        {
            var lines = ParseInclude(ParseInsert(new ScriptLines(path, File.ReadLines(path)), requireReferences), requireReferences);
            // Board notes must not change positional shop item IDs or the layout of script segments.
            lines.Exclude(line => line.StartsWith("; 底板说明｜", StringComparison.Ordinal));
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].StartsWith("; 失效引用｜", StringComparison.Ordinal)) lines[i] = string.Empty;
            ScriptLayout.Align(lines);
            GomFlowFiles.ExpandDefinitions(lines);
            return lines;
        }
        public void ClearInfo()
        {
            etFlowLines = null;
            etFlowPages.Clear();
            Goods = new List<UserItem>();
            Types = new List<ItemType>();
            UsedTypes = new List<ItemType>();
            NPCPages = new List<NPCPage>();
            CraftGoods = new List<RecipeInfo>();

            if (Type == NPCScriptType.AutoPlayer)
            {
                Envir.CustomCommands.Clear();
            }
        }
        public void LoadGoods()
        {
            var loadedNPC = NPCObject.Get(LoadedObjectID);
            if (loadedNPC == null) return;
            string path = Path.Combine(Settings.GoodsPath, loadedNPC.Info.Index + ".msd");
            var goods = File.Exists(path) ? ReadGoods(path).Where(item => Envir.BindItem(item)).ToList() : [];
            loadedNPC.UsedGoods.Clear();
            loadedNPC.UsedGoods.AddRange(goods);
        }

        internal static List<UserItem> ReadGoods(string path) => DurableStore.ReadFile(path, reader =>
        {
            var (version, custom, count) = ReadUsedGoodsHeader(reader, Envir.LoadVersion, Envir.LoadCustomVersion);
            var goods = new List<UserItem>();
            for (int i = 0; i < count; ++i) goods.Add(new UserItem(reader, version, custom));
            return goods;
        });

        internal static (int Version, int CustomVersion, int Count) ReadUsedGoodsHeader(
            BinaryReader reader, int defaultVersion, int defaultCustomVersion)
        {
            int markerOrCount = reader.ReadInt32();
            if (markerOrCount == 9999)
            {
                int version = reader.ReadInt32(), custom = reader.ReadInt32();
                DurableStore.CheckVersion(version, custom);
                return (version, custom, DurableStore.Count(reader));
            }
            // 旧货单没有文件头，物品格式与该区旧库一致。
            if (markerOrCount < 0 || markerOrCount > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException("旧货单记录数与长度不符");
            return (defaultVersion, defaultCustomVersion, markerOrCount);
        }


        private void ParseScript(IList<string> lines)
        {
            NPCPages.AddRange(ParsePages(lines));

            ParseGoods(lines);
            ParseTypes(lines);
            ParseQuests(lines);
            ParseCrafting(lines);
            ParseSpeech(lines);
        }

        private ScriptLines ParseInsert(ScriptLines lines, bool requireReferences)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith("#INSERT")) continue;
                using var location = lines.Origin(i).Enter(lines[i]);
                string[] split = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (split.Length < 2 || split[1].Length < 3)
                {
                    ScriptPoint.Reject("缺少有效的引用文件路径");
                    if (requireReferences) throw new InvalidDataException("#INSERT 引用格式错误。");
                    continue;
                }
                string path = Path.Combine(Settings.EnvirPath, split[1].Substring(1, split[1].Length - 2));

                if (!File.Exists(path))
                {
                    ScriptPoint.Reject($"引用文件不存在：{path}");
                    if (requireReferences) throw new FileNotFoundException("找不到 #INSERT 引用。", path);
                    continue;
                }
                var inserted = lines.Reference(i, path, requireReferences);
                if (inserted != null) lines.InsertRows(lines.Count, inserted);
            }

            lines.Exclude(str => str.ToUpper().StartsWith("#INSERT"));

            return lines;
        }

        private ScriptLines ParseInclude(ScriptLines lines, bool requireReferences)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith("#INCLUDE")) continue;
                using var location = lines.Origin(i).Enter(lines[i]);
                string[] split = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (split.Length < 3 || split[1].Length < 3)
                {
                    ScriptPoint.Reject("引用路径或页名不完整");
                    if (requireReferences) throw new InvalidDataException("#INCLUDE 引用格式错误。");
                    continue;
                }

                string path = Path.Combine(Settings.EnvirPath, split[1].Substring(1, split[1].Length - 2));
                string page = ("[" + split[2] + "]").ToUpper();

                bool start = false, finish = false;

                var parsedLines = new ScriptLines();

                if (!File.Exists(path))
                {
                    ScriptPoint.Reject($"引用文件不存在：{path}");
                    if (requireReferences) throw new FileNotFoundException("找不到 #INCLUDE 引用。", path);
                    continue; //只少这一段，其余内容照常载入
                }

                var extLines = lines.Reference(i, path, requireReferences);
                if (extLines == null) continue;

                for (int j = 0; j < extLines.Count; j++)
                {
                    if (!extLines[j].ToUpper().StartsWith(page)) continue;

                    for (int x = j + 1; x < extLines.Count; x++)
                    {
                        if (extLines[x].Trim() == ("{"))
                        {
                            start = true;
                            continue;
                        }

                        if (extLines[x].Trim() == ("}"))
                        {
                            finish = true;
                            break;
                        }

                        parsedLines.Append(extLines[x], extLines.Origin(x));
                    }
                }

                if (start && finish)
                {
                    lines.InsertRows(i + 1, parsedLines);
                }
                else
                {
                    ScriptPoint.Reject($"引用的脚本页不完整：{path} {page}");
                    if (requireReferences) throw new InvalidDataException($"#INCLUDE 引用的脚本页不完整：{path} {page}");
                }
            }

            lines.Exclude(str => str.ToUpper().StartsWith("#INCLUDE"));

            return lines;
        }


        private List<NPCPage> ParsePages(IList<string> lines, string key = MainKey, bool literalKey = false)
        {
            List<NPCPage> pages = new List<NPCPage>();
            List<string> buttons = new List<string>();

            NPCPage page = ParsePage(lines, key, literalKey);
            pages.Add(page);

            buttons.AddRange(page.Buttons);
            buttons.AddRange(page.ExternalCallbacks);
            buttons.AddRange(page.ProgressPages);

            for (int i = 0; i < buttons.Count; i++)
            {
                string section = buttons[i];
                if (TryEtInputPage(section, out string input, out _) &&
                    lines.Contains(input, StringComparer.OrdinalIgnoreCase) &&
                    !buttons.Contains(input, StringComparer.OrdinalIgnoreCase)) buttons.Add(input);
                if (section.Contains(',') && !section.Contains('(') && TryFlowTarget(section, true, out var link))
                    section = link.Key;

                bool match = pages.Any(t => t.Key.ToUpper() == section.ToUpper());

                if (match) continue;

                page = ParsePage(lines, section);
                //GOM 的 <名字/@页(1,2)> 跳到 [@页]，这一页可能只有带参数的按钮指过来（claude/gom-cmd3-values）
                if (page.SegmentList.Count == 0 && section.Contains('(') && TryFlowTarget(section, false, out var called)) buttons.Add(called.Key);
                buttons.AddRange(page.Buttons);
                buttons.AddRange(page.ExternalCallbacks);
                buttons.AddRange(page.ProgressPages);

                pages.Add(page);
            }

            return pages;
        }

        private NPCPage ParsePage(IList<string> scriptLines, string sectionName, bool literalKey = false)
        {
            bool nextPage = false, nextSection = false;

            var lines = ScriptLines.PageLines(scriptLines, Path.Combine(Settings.NPCPath, FileName + ".txt"));

            NPCPage Page = new NPCPage(sectionName);

            //Cleans arguments out of search page name
            string tempSectionName = literalKey ? sectionName : Page.ArgumentParse(sectionName);

            //parse all individual pages in a script, defined by sectionName
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];

                if (line.StartsWith(";")) continue;

                if (!lines[i].ToUpper().StartsWith(tempSectionName.ToUpper())) continue;

                var segmentLines = new ScriptLines();

                nextPage = false;

                //Found a page, now process that page and split it into segments
                for (int j = i + 1; j < lines.Count; j++)
                {
                    string nextLine = lines[j];

                    if (j < lines.Count - 1)
                        nextLine = lines[j + 1];
                    else
                        nextLine = "";

                    if (nextLine.StartsWith("[") && nextLine.TrimEnd().EndsWith("]"))
                    {
                        nextPage = true;
                    }

                    else if (nextLine.StartsWith("#IF", StringComparison.OrdinalIgnoreCase))
                    {
                        nextSection = true;
                    }
                    else if (nextLine.ToUpper().StartsWith("#OR")) //#OR 也开一个新段（claude/gom-check-flow）
                    {
                        nextSection = true;
                    }

                    if (nextSection || nextPage)
                    {
                        segmentLines.Append(lines[j], lines.Origin(j));

                        //end of segment, so need to parse it and put into the segment list within the page
                        if (segmentLines.Count > 0)
                        {
                            NPCSegment segment = ParseSegment(Page, segmentLines);

                            List<string> currentButtons = new List<string>();
                            currentButtons.AddRange(segment.Buttons);
                            currentButtons.AddRange(segment.ElseButtons);
                            currentButtons.AddRange(segment.GotoButtons);

                            Page.Buttons.AddRange(currentButtons);
                            Page.SegmentList.Add(segment);
                            segmentLines.ClearRows();

                            nextSection = false;
                        }

                        if (nextPage) break;

                        continue;
                    }

                    segmentLines.Append(lines[j], lines.Origin(j));
                }

                //bottom of script reached, add all lines found to new segment
                if (segmentLines.Count > 0)
                {
                    NPCSegment segment = ParseSegment(Page, segmentLines);

                    List<string> currentButtons = new List<string>();
                    currentButtons.AddRange(segment.Buttons);
                    currentButtons.AddRange(segment.ElseButtons);
                    currentButtons.AddRange(segment.GotoButtons);

                    Page.Buttons.AddRange(currentButtons);
                    Page.SegmentList.Add(segment);
                }                

                AddItemBoxPages(Page, lines); //claude/gom-cmd4-bag
                return Page;
            }

            return Page;
        }

        private NPCSegment ParseSegment(NPCPage page, ScriptLines lines)
        {
            List<string>
                checks = new List<string>(),
                acts = new List<string>(),
                say = new List<string>(),
                buttons = new List<string>(),
                elseSay = new List<string>(),
                elseActs = new List<string>(),
                elseButtons = new List<string>(),
                gotoButtons = new List<string>();

            var checkSources = new List<ScriptPoint>();
            var actSources = new List<ScriptPoint>();
            var elseSources = new List<ScriptPoint>();
            int sayBoxes = 0, elseBoxes = 0;
            Dictionary<(bool Passed, string Link), ScriptPoint> linkSources = null;
            List<string> currentSay = say, currentButtons = buttons;
            int checkNeed = 0; //#OR = 1，#IF(n) = n（claude/gom-check-flow）

            Regex regex = new Regex(@"<.*?/(\@.*?)>");

            for (int i = 0; i < lines.Count; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;

                if (lines[i].StartsWith(";")) continue;

                if (lines[i].StartsWith("#CALLEX ", StringComparison.OrdinalIgnoreCase))
                {
                    string call = lines[i][1..];
                    bool alternate = currentSay == elseActs || currentSay == elseSay;
                    (alternate ? elseActs : acts).Add(call);
                    (alternate ? elseSources : actSources).Add(lines.Origin(i));
                    var callTokens = NPCSegment.FlowCallTokens(call);
                    if (callTokens.Count == 2 && TryFlowTarget(callTokens[1], false, out var calledPage))
                        gotoButtons.Add(calledPage.Key);
                    continue;
                }
                if (lines[i].StartsWith("#"))
                {
                    string[] action = lines[i].Remove(0, 1).ToUpper().Trim().Split(' ');
                    switch (action[0])
                    {
                        case "IF":
                            currentSay = checks;
                            currentButtons = null;
                            continue;
                        case "SAY":
                            currentSay = say;
                            currentButtons = buttons;
                            continue;
                        case "ACT":
                            currentSay = acts;
                            currentButtons = gotoButtons;
                            continue;
                        case "ELSESAY":
                            currentSay = elseSay;
                            currentButtons = elseButtons;
                            continue;
                        case "ELSEACT":
                            currentSay = elseActs;
                            currentButtons = gotoButtons;
                            continue;
                        case "OR": //#OR：下面的条件满足任意一个就成立（claude/gom-check-flow）
                            currentSay = checks;
                            currentButtons = null;
                            checkNeed = 1;
                            continue;
                        default:
                            //#IF(n)：下面的条件满足任意 n 个就成立（claude/gom-check-flow）
                            if (action[0].StartsWith("IF(") && action[0].EndsWith(")") && int.TryParse(action[0].Substring(3, action[0].Length - 4), out int need))
                            {
                                currentSay = checks;
                                currentButtons = null;
                                if (need < 0)
                                {
                                    using var location = lines.Origin(i).Enter(lines[i]);
                                    ScriptPoint.Reject("需要满足的条件数不能为负数");
                                }
                                checkNeed = Math.Max(0, need);
                                continue;
                            }
                            using (lines.Origin(i).Enter(lines[i]))
                                ScriptPoint.Reject("段落指令未知或参数格式错误");
                            throw new InvalidDataException($"脚本段落错误：{lines.Origin(i).File} 第 {lines.Origin(i).Number} 行");
                    }
                }

                if (lines[i].StartsWith("[") && lines[i].TrimEnd().EndsWith("]")) break;

                if (currentButtons != null)
                {
                    int firstLink = currentButtons.Count;
                    Match match = regex.Match(lines[i]);

                    while (match.Success)
                    {
                        string argu = match.Groups[1].Captures[0].Value;
                        argu = argu.Split('/')[0];

                        currentButtons.Add(string.Format("[{0}]", argu));
                        match = match.NextMatch();
                    }

                    //排版标签 <Text|..|link=@页面> <Button|..> <Img|..> <Layout|..> 能点去的页面也算这一页的按钮（claude/npc-text-layout）
                    currentButtons.AddRange(NpcLayout.GetLinks(lines[i]));
                    if (NpcAdvancedLayout.HasRichText(lines[i]))
                    {
                        var richButtons = currentSay == elseActs || currentSay == elseSay ? elseButtons : buttons;
                        foreach (var span in NpcAdvancedLayout.RichSpans(lines[i]))
                            if (span.Link != null) richButtons.Add($"[{span.Link}]");
                    }

                    // 只有对话正文中的链接由玩家点选。保留展开前的来源，分开记录成功和失败两支。
                    if (currentSay == say || currentSay == elseSay)
                        for (int index = firstLink; index < currentButtons.Count; index++)
                        {
                            linkSources ??= new();
                            linkSources.TryAdd((currentSay == say, currentButtons[index]), lines.Origin(i));
                        }

                    //Check if line has a goto command
                    var parts = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parts.Count() > 1)
                        switch (parts[0].ToUpper())
                        {
                            case "CALLEX":
                                var callTokens = NPCSegment.FlowCallTokens(lines[i]);
                                if (callTokens.Count == 2 && TryFlowTarget(callTokens[1], false, out var calledPage))
                                    gotoButtons.Add(calledPage.Key);
                                break;
                            case "GOTO":
                                var jump = NPCSegment.FlowCallTokens(lines[i]);
                                if (jump.Count == 2 && jump[1].Contains('(') && TryFlowTarget(jump[1], false, out var destination))
                                    gotoButtons.Add(destination.Key);
                                gotoButtons.Add(string.Format("[{0}]", parts[1].ToUpper()));
                                break;
                            case "GROUPGOTO":
                            case "OPENITEMBOX": //物品框放入后跑的页面（claude/item-attr）
                                gotoButtons.Add(string.Format("[{0}]", parts[1].ToUpper()));
                                break;
                            case "TIMERECALL":
                            case "DELAYGOTO":
                            case "DELAYCALL":
                            case "TIMERECALLGROUP":
                                if (parts.Length > 2)
                                    gotoButtons.Add(string.Format("[{0}]", parts[2].ToUpper()));
                                break;
                            case "ETOPENINPUTBOX":
                                if (TryEtInputPage(parts[1], out string inputPage, out _)) gotoButtons.Add(inputPage);
                                break;
                            case "SENDCENTERMSG":
                            case "SENDDELAYMSG":
                                string noticePage = NPCSegment.StaticNoticePage(lines[i], parts[0].ToUpperInvariant());
                                if (noticePage != null) gotoButtons.Add(noticePage);
                                break;
                            case "ROLLDIE":
                            case "ROLLYUT":
                                buttons.Add(string.Format("[{0}]", parts[1].ToUpper()));
                                break;
                            case "LOOPGOTO": //Loopgoto @页面 次数（claude/gom-check-flow）
                                gotoButtons.Add(string.Format("[{0}]", (parts[1].StartsWith("@") ? parts[1] : "@" + parts[1]).ToUpper()));
                                break;
                            case "RANDOMGOTO": //RandomGoto 母 子:@页面|…（claude/gom-check-flow）
                                foreach (var pair in NPCSegment.GomRandomPairs(parts))
                                    gotoButtons.Add(string.Format("[{0}]", pair.Value.ToUpper()));
                                break;
                            case "MESSAGEBOX": //MessageBox 文字 @确定 @取消：两个页面要能点（claude/gom-check-flow）
                                for (int k = parts.Length - 1, n = 0; k > 0 && n < 2 && parts[k].StartsWith("@"); k--, n++)
                                {
                                    string boxPage = string.Format("[{0}]", parts[k].ToUpper());
                                    if (currentSay == elseActs) elseButtons.Add(boxPage);
                                    else buttons.Add(boxPage);
                                }
                                break;
                            case "GROUPMAPMOVE": //组队传送的触发页也要载入（claude/gom-move-magic-pet）
                            case "GROUPMOVE":
                                foreach (string part in parts.Skip(2))
                                    if (part.StartsWith("@")) gotoButtons.Add(string.Format("[{0}]", part.ToUpper()));
                                break;
                        }
                }

                if (currentSay == checks) checkSources.Add(lines.Origin(i));
                else if (currentSay == acts) actSources.Add(lines.Origin(i));
                else if (currentSay == elseActs) elseSources.Add(lines.Origin(i));
                else if (currentSay == say || currentSay == elseSay)
                {
                    foreach (int slot in ItemBoxSystem.TagSlots(lines[i]))
                    {
                        if (slot >= ItemBoxSlotLimits.MaxSlots)
                            using (lines.Origin(i).Enter("ITEMBOX"))
                                ScriptPoint.Reject($"物品框编号 {slot} 越界，应为 0 到 {ItemBoxSlotLimits.MaxSlots - 1}");
                        if (currentSay == say) sayBoxes = Math.Max(sayBoxes, slot + 1);
                        else elseBoxes = Math.Max(elseBoxes, slot + 1);
                    }
                }
                currentSay.Add(currentSay == say || currentSay == elseSay ? DisplayNames.Text(lines[i].TrimEnd()) : lines[i].TrimEnd());
            }

            NPCSegment segment = new NPCSegment(page, say, buttons, elseSay, elseButtons, gotoButtons)
                { LinkSources = linkSources, SayBoxSlots = sayBoxes, ElseBoxSlots = elseBoxes };
            segment.CheckNeed = checkNeed; //#OR / #IF(n)（claude/gom-check-flow）

            for (int i = 0; i < checks.Count; i++)
                ParseCommand(segment, null, checks[i], checkSources[i]);
            for (int i = 0; i < acts.Count; i++)
                ParseCommand(segment, segment.ActList, acts[i], actSources[i]);
            for (int i = 0; i < elseActs.Count; i++)
                ParseCommand(segment, segment.ElseActList, elseActs[i], elseSources[i]);

            currentButtons = new List<string>();
            currentButtons.AddRange(buttons);
            currentButtons.AddRange(elseButtons);
            currentButtons.AddRange(gotoButtons);

            return segment;
        }

        private ScriptPoint EntrySource(IList<string> lines, int i, string key)
        {
            ScriptPoint origin = lines is ScriptLines rows ? rows.Origin(i) :
                new ScriptPoint(Path.Combine(Settings.NPCPath, FileName + ".txt"), i + 1);
            return origin with { Command = key };
        }

        private static bool SkipEntry(string raw)
        {
            string line = raw.TrimStart();
            return line.Length == 0 || line.StartsWith(';') || line.StartsWith("//", StringComparison.Ordinal);
        }

        private void ParseTypes(IList<string> lines)
        {
            Parse(TypeKey, Types);
            Parse(UsedTypeKey, UsedTypes);
            void Parse(string key, List<ItemType> types)
            {
                bool active = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].StartsWith('['))
                    {
                        active = lines[i].StartsWith(key, StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!active || SkipEntry(lines[i])) continue;
                    if (!byte.TryParse(lines[i], out var index) || !Enum.IsDefined((ItemType)index))
                    {
                        InvalidEntry(EntrySource(lines, i, key), "物品类型编号非法或越界");
                        continue;
                    }
                    types.Add((ItemType)index);
                }
            }
        }

        private ItemInfo EntryItem(string name, ScriptPoint point)
        {
            ItemInfo info = Envir.GetItemInfo(name, out int matches);
            if (info == null)
                InvalidEntry(point, matches > 1 ? $"物品「{name}」重名，共 {matches} 条，请改用唯一内部名" : $"找不到物品「{name}」");
            return info;
        }
        private void ParseGoods(IList<string> lines)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith(TradeKey)) continue;

                while (++i < lines.Count)
                {
                    if (lines[i].StartsWith("[")) return;
                    if (SkipEntry(lines[i])) continue;
                    var source = EntrySource(lines, i, TradeKey);
                    var data = lines[i].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                    var info = EntryItem(data[0], source);
                    if (info == null) continue;
                    ushort count = 1;
                    if (data.Length > 1 && !SkipEntry(data[1]) && (!ushort.TryParse(data[1], out count) || count == 0))
                    {
                        InvalidEntry(source, $"商品「{data[0]}」数量非法或越界，允许 1 至 65535");
                        continue;
                    }
                    UserItem goods = Envir.CreateShopItem(info, (uint)i);
                    if (goods == null || Goods.Contains(goods))
                    {
                        InvalidEntry(source, $"商品「{data[0]}」创建失败或重复");
                        continue;
                    }
                    goods.Count = count;

                    Goods.Add(goods);
                }
            }
        }
        private void ParseQuests(IList<string> lines)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith(QuestKey)) continue;

                var loadedNPC = NPCObject.Get(LoadedObjectID);

                if (loadedNPC == null)
                {
                    return;
                }

                while (++i < lines.Count)
                {
                    if (lines[i].StartsWith("[")) return;
                    if (SkipEntry(lines[i])) continue;
                    var source = EntrySource(lines, i, QuestKey);
                    if (!int.TryParse(lines[i], out int index) || index is 0 or int.MinValue)
                    {
                        InvalidEntry(source, "任务编号非法或越界，应写非零的有符号任务编号");
                        continue;
                    }
                    QuestInfo info = Envir.GetQuestInfo(Math.Abs(index));
                    if (info == null)
                    {
                        InvalidEntry(source, $"找不到任务编号 {Math.Abs(index)}");
                        continue;
                    }

                    registrations.Add(() =>
                    {
                        if (index > 0) info.NpcIndex = LoadedObjectID;
                        else info.FinishNpcIndex = LoadedObjectID;
                        if (!loadedNPC.Quests.Contains(info)) loadedNPC.Quests.Add(info);
                    });

                }
            }
        }


        private void ParseSpeech(IList<string> lines)
        {
            var loadedNPC = NPCObject.Get(LoadedObjectID);

            if (loadedNPC == null)
            {
                return;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith(SpeechKey)) continue;

                while (++i < lines.Count)
                {
                    if (lines[i].StartsWith('[')) return;
                    if (SkipEntry(lines[i])) continue;
                    var parts = lines[i].Split(' ', 2);
                    if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]) ||
                        !int.TryParse(parts[0], out int weight) || weight <= 0)
                    {
                        InvalidEntry(EntrySource(lines, i, SpeechKey), "发言权重应为正整数，后面要写发言文字");
                        continue;
                    }

                    var speech = new NPCSpeech { Weight = weight, Message = lines[i].Substring(parts[0].Length + 1) };
                    registrations.Add(() => loadedNPC.Speech.Add(speech));
                }
            }
        }
        private void ParseCrafting(IList<string> lines)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].ToUpper().StartsWith(RecipeKey)) continue;

                while (++i < lines.Count)
                {
                    if (lines[i].StartsWith("[")) return;
                    if (SkipEntry(lines[i])) continue;
                    var source = EntrySource(lines, i, RecipeKey);
                    var data = lines[i].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                    ItemInfo info = EntryItem(data[0], source);
                    if (info == null) continue;
                    var matches = Envir.RecipeInfoList.Where(x => x.MatchItem(info.Index)).Take(2).ToArray();
                    if (matches.Length != 1)
                    {
                        InvalidEntry(source, matches.Length == 0 ? $"找不到「{data[0]}」的配方" : $"「{data[0]}」的配方重名");
                        continue;
                    }
                    RecipeInfo recipe = matches[0];
                    if (recipe.Ingredients.Count == 0)
                    {
                        InvalidEntry(source, $"「{data[0]}」的配方没有材料");
                        continue;
                    }

                    CraftGoods.Add(recipe);
                }
            }
        }

        /// <summary>按次序执行一页的各段。BREAK 只停这一次，记号不留给下一个打开这页的人。</summary>
        internal static void RunSegments(NPCPage page, Action<NPCSegment> run, Func<bool> finished = null)
        {
            bool outer = page.BreakFromSegments;
            page.BreakFromSegments = false;
            try
            {
                foreach (NPCSegment segment in page.SegmentList)
                {
                    if (page.BreakFromSegments || finished?.Invoke() == true) break;
                    ScriptRun.Step();
                    run(segment);
                }
            }
            finally { page.BreakFromSegments = outer; }
        }

        public void Call(MonsterObject monster, string key)
        {
            key = key.ToUpper();
            int limit = key.StartsWith("[@_SPAWN", StringComparison.Ordinal) ? ScriptRun.SpawnDepth : ScriptRun.DeathDepth;
            using var run = ScriptRun.BeginMonster(limit, out bool allowed);
            if (!allowed)
            {
                ScriptRun.Write(new ScriptPoint(FileName + ".txt", 0, key),
                    $"怪物「{monster.Info?.Name}」的事件页套了超过 {limit} 层，这只照常出现或死亡，不再执行它的页");
                return;
            }

            for (int i = 0; i < NPCPages.Count; i++)
            {
                NPCPage page = NPCPages[i];
                if (!String.Equals(page.Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;

                try { RunSegments(page, segment => ProcessSegment(monster, page, segment)); }
                catch (Exception error) when (ScriptRun.Locate()) { ScriptRun.Report(error, this, page.Key, "怪物 " + monster.Info?.Name); }
            }
        }
        public void Call(string key)
        {
            key = key.ToUpper();
            using var run = ScriptRun.Begin();

            for (int i = 0; i < NPCPages.Count; i++)
            {
                NPCPage page = NPCPages[i];
                if (!String.Equals(page.Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;

                try { RunSegments(page, segment => ProcessSegment(page, segment)); }
                catch (Exception error) when (ScriptRun.Locate()) { ScriptRun.Report(error, this, page.Key, "没有人物"); }
            }
        }
        internal sealed record EtDelay(string Argument, bool ScriptOnly);

        internal void CallEtDelay(PlayerObject player, uint objectID, string key, EtDelay delay)
        {
            if (delay.Argument == null)
                Call(player, objectID, key, !delay.ScriptOnly);
            else
                WithFlowFrame(player, new FlowFrame { Args = new[] { delay.Argument } },
                    () => Call(player, objectID, key, !delay.ScriptOnly));
        }

        public void Call(PlayerObject player, uint objectID, string key) => Call(player, objectID, key, true);

        /// <summary>玩家在输入框里填的字：去掉换行这类看不见的字符，最多 128 个字。</summary>
        internal static string CleanInput(string text)
        {
            text = new string((text ?? string.Empty).Where(letter => !char.IsControl(letter) && letter is not ('\u2028' or '\u2029')).ToArray());
            return text.Length > 128 ? text[..128] : text;
        }

        // 玩家身上的对话状态。脚本出错时退回打开这页以前的样子，已经看到的旧页还能接着点。
        private sealed class DialogState(PlayerObject player)
        {
            private readonly uint npc = player.NPCObjectID;
            private readonly int script = player.NPCScriptID;
            private readonly NPCPage page = player.NPCPage;
            private readonly NPCPage deathPage = player.DeathDialogPage;
            private readonly List<string> speech = player.NPCSpeech;
            private readonly Dictionary<NPCSegment, bool> success = new(player.NPCSuccess);
            private readonly object input = player.PendingEtInput;
            public bool Shown;

            public void Restore()
            {
                player.NPCObjectID = npc;
                player.NPCScriptID = script;
                player.NPCPage = page;
                player.DeathDialogPage = deathPage;
                player.NPCSpeech = speech;
                player.PendingEtInput = input;
                player.NPCSuccess.Clear();
                foreach (var pair in success) player.NPCSuccess[pair.Key] = pair.Value;
            }
        }

        private void CallPage(PlayerObject player, uint objectID, string key, bool invokeSpecial)
        {
            bool deathReply = player.Dead && !player.NPCDelayed && player.CanAnswerNpc(objectID, key);
            using var run = ScriptRun.Begin(deathReply ? player : null);
            var state = new DialogState(player);
            try { CallPage(player, objectID, key, invokeSpecial, state); }
            catch (Exception error) when (ScriptRun.Locate())
            {
                ScriptRun.Halt();
                if (!state.Shown) state.Restore();
                player.NPCData.Remove("NPCInputStr");
                if (ScriptRun.Report(error, this, key, "角色 " + player.Name))
                    player.ReceiveChat("这段对话没有执行完，请联系管理员。", ChatType.System);
            }
            finally { player.NPCDelayed = false; }
        }

        private void CallPage(PlayerObject player, uint objectID, string key, bool invokeSpecial, DialogState state)
        {
            string rawKey = key;
            bool diceResult = false;
            ScriptPoint? source = null;
            key = key.ToUpper();

            if (!player.NPCDelayed && player.RequiresNpcForm(objectID, ScriptID, key)) return;

            if (!player.NPCDelayed)
            {
                ScriptTriggers.ForgetLinks(player); //每次点击，关联物品从头算（claude/gom-cmd3-triggers）
                if (key != MainKey)
                {
                    if (player.NPCObjectID != objectID || player.NPCPage == null) return;

                    bool found = false;

                    foreach (NPCSegment segment in player.NPCPage.SegmentList)
                    {
                        if (!player.NPCSuccess.TryGetValue(segment, out bool result)) continue;

                        string button = (result ? segment.Buttons : segment.ElseButtons).FirstOrDefault(s =>
                            s.Contains(',') && !s.Contains('(')
                                ? string.Equals(segment.ReplaceFlowLink(player, s), rawKey, StringComparison.Ordinal)
                                : string.Equals(s, key, StringComparison.OrdinalIgnoreCase));
                        if (button == null) continue;
                        found = true;
                        if (segment.LinkSources != null && segment.LinkSources.TryGetValue((result, button), out var point))
                            source ??= point;
                    }

                    bool rolled = ClassicGomDice.Enter(player, objectID, key); //真掷了骰子，结果页能进一次（claude/gom-cmd2-player）
                    if (rolled) diceResult = true;
                    if (!found && !rolled)
                    {
                        var npc = NPCObject.Get(objectID);
                        string npcName = npc?.Info?.GameName ?? npc?.Name ?? "Unknown";
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerPreventedNpcAccess), player.Name, key, npcName));
                        return;
                    }
                }
            }
            else
            {
                player.NPCDelayed = false;
            }

            if (key.StartsWith("[@@") && !player.NPCData.TryGetValue("NPCInputStr", out object _npcInputStr))
            {
                player.CancelEtNpcInput();
                if (ScriptRun.Background) (player.NPCObjectID, player.NPCScriptID) = (objectID, ScriptID); // 前一页已经还给原来的 NPC，填完要对得上
                if (!HasFlowPage(key) && RequestEtInput(player, objectID, player.NPCPage, key)) return;
                player.Enqueue(new S.NPCRequestInput { NPCID = player.NPCObjectID, PageName = key });
                return;
            }

            FlowTarget arguments = null;
            if (rawKey.Contains(',') && !rawKey.Contains('(') && TryFlowTarget(rawKey, true, out var link))
                arguments = link;
            else if (rawKey.Contains('(') && TryFlowTarget(rawKey, false, out var jump) &&
                HasFlowPage(jump.Key) && !HasFlowPage(rawKey))
                arguments = jump;
            if (arguments != null) key = arguments.Key;

            // 关闭链接和内置服务允许空页。保留解析器建的空壳以收起窗口，写了关闭页则照常执行。
            if (source is ScriptPoint origin && !diceResult && key is not ("[@EXIT]" or "[@CLOSE]") && !key.StartsWith("[@@") &&
                !(invokeSpecial && IsServicePage(key)) && !HasFlowPage(key))
            {
                if ((_missingLinks ??= new()).Add((origin.File, origin.Number, key)))
                    origin.Report($"对话链接找不到可执行的页面 {key}");
                player.ReceiveChat("这个功能还没开", ChatType.System);
                // 回送已显示的内容以解除客户端点击等待，不能重跑原页里的扣款等动作。
                var response = new S.NPCResponse { Page = player.NPCSpeech };
                player.SendNpcFormPage(response);
                player.Enqueue(response);
                player.NPCData.Remove("NPCInputStr");
                return;
            }

            for (int i = 0; i < NPCPages.Count; i++)
            {
                NPCPage page = NPCPages[i];
                if (!String.Equals(page.Key, key, StringComparison.CurrentCultureIgnoreCase)) continue;

                FlowFrame frame = arguments == null ? null : new FlowFrame { Args = arguments.Args };

                void Render()
                {
                    player.CancelEtNpcInput();
                    player.NPCSpeech = new List<string>();
                    player.NPCSuccess.Clear();
                    player.NpcAwaitsReply = false;
                    // 空对话会收起客户端的旧窗口。骰子跟在本页的对话后面发，嵌套页各管各的。
                    var outerRolls = player.PendingNpcRolls;
                    player.PendingNpcRolls = null;
                    List<S.Roll> rolls;
                    try
                    {
                        RunSegments(page, segment => ProcessSegment(player, page, segment, objectID), () => frame?.Returned == true);
                        // 只有内置仓库链接时，空页没有脚本段可登记。沿用上面核过的 NPC 和链接上下文。
                        if (invokeSpecial && page.SegmentList.Count == 0 && key == StorageKey)
                        {
                            player.NPCObjectID = objectID;
                            player.NPCScriptID = ScriptID;
                            player.NPCPage = page;
                        }
                        rolls = player.PendingNpcRolls;
                    }
                    finally { player.PendingNpcRolls = outerRolls; }
                    // 到点的延时页、升级换天这类事件页没有文字：玩家正开着别的窗口，跑完把它还回去。
                    if (ScriptRun.Background && player.NPCSpeech.Count == 0 && !IsServicePage(page.Key) && !player.NpcAwaitsReply)
                    {
                        state.Restore();
                        return;
                    }
                    // 客户端点选项时要带上现在这个 NPC 的编号，不然点了没反应。
                    if (ScriptRun.Background) player.Enqueue(new S.NPCUpdate { NPCID = objectID });
                    Response(player, page, invokeSpecial, state);
                    if (rolls != null)
                        foreach (var roll in rolls) player.Enqueue(roll);
                }

                if (frame == null) Render();
                else
                {
                    WithFlowFrame(player, frame, Render);
                    break;
                }
            }

            player.NPCData.Remove("NPCInputStr");
            if (diceResult) ClassicGomDice.Left(player);
        }

        private void Response(PlayerObject player, NPCPage page, bool invokeSpecial, DialogState state)
        {
            player.NPCSpeech = Server.MirEnvir.ItemBoxSystem.OpenTags(player, player.NPCSpeech); //<ITEMBOX:…>（claude/gom-cmd4-bag）
            var response = new S.NPCResponse { Page = player.NPCSpeech };
            if (invokeSpecial && ShowTaxNotice(player, page.Key))
                response.Page = [.. player.NPCSpeech, Globals.CastleTaxNotice];
            player.SendNpcFormPage(response);
            player.Enqueue(response);
            state.Shown = true;

            if (invokeSpecial) ProcessSpecial(player, page);
        }

        private void ProcessSegment(PlayerObject player, NPCPage page, NPCSegment segment, uint objectID)
        {
            player.NPCObjectID = objectID;
            player.NPCScriptID = ScriptID;
            bool passed = segment.Check(player, out bool costFailed);
            // 收取失败的段未展示对话，也不登记其选项。其余独立段仍能打开。
            if (!costFailed) player.NPCSuccess.Add(segment, passed);
            player.NPCPage = page;
            player.DeathDialogPage = ScriptRun.AllowsDeadNpc(player) ? page : null;
        }

        private void ProcessSegment(MonsterObject monster, NPCPage page, NPCSegment segment)
        {
            segment.Check(monster);
        }
        private void ProcessSegment(NPCPage page, NPCSegment segment)
        {
            segment.Check();
        }

        // 不写文字也会开窗口的页，和 ProcessSpecial 一一对应。
        private static readonly HashSet<string> ServicePages = new(StringComparer.OrdinalIgnoreCase)
        {
            BuyKey, BuySellKey, BuyNewKey, BuySellNewKey, SellKey, RepairKey, SRepairKey, CraftKey, RefineKey, RefineCheckKey,
            Server.MirEnvir.StrengthenSystem.NpcKey, RefineCollectKey, ReplaceWedRingKey, StorageKey, BuyBackKey, BuyUsedKey,
            ConsignKey, MarketKey, GuildCreateKey, RequestWarKey, SendParcelKey, CollectParcelKey, AwakeningKey, DisassembleKey,
            DowngradeKey, ResetKey, PearlBuyKey, HeroCreateKey, HeroManageKey, GuildTerritoryKey,
        };

        private static bool IsServicePage(string key) => ServicePages.Contains(key);

        // 广播只发一页选择题。回答沿用各自的 NPC 会话，不代玩家执行命令或跳转。
        internal void InviteToActivity(string id)
        {
            string key = $"[@_Trigger({id})]";
            var prompts = NPCPages.Where(page => page.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToArray();
            bool Option(string label, bool accept)
            {
                if (string.IsNullOrEmpty(label)) return !accept;
                if (label.ToUpperInvariant() is "@EXIT" or "@CLOSE") return !accept;
                return Regex.IsMatch(label, @"^@[0-9A-Za-z_\u4e00-\u9fff]+$") && HasFlowPage($"[{label}]");
            }
            if (prompts.Length != 1 || prompts[0].SegmentList is not [var segment] ||
                segment.CheckList.Count != 0 || segment.Say.Count != 0 || segment.ElseSay.Count != 0 ||
                segment.ElseActList.Count != 0 || segment.ActList is not [var action] ||
                action.Type != ActionType.GomFlow || action.Params is not ["MESSAGEBOX", var text, var yes, var no] ||
                string.IsNullOrWhiteSpace(text) || !Option(yes, true) || !Option(no, false))
            {
                ScriptPoint.Reject($"活动邀请 {key} 须是单独一条 MESSAGEBOX，确认和取消须指向有效页面");
                return;
            }
            foreach (var target in Envir.Players)
            {
                if (target.Dead || target.Connection == null) continue;
                target.ActionList.Add(new DelayedAction(DelayedType.NPC, Envir.Time, LoadedObjectID, ScriptID, key, prompts[0]));
            }
        }

        private void ProcessSpecial(PlayerObject player, NPCPage page)
        {
            List<UserItem> allGoods = new List<UserItem>();

            var key = page.Key.ToUpper();

            switch (key)
            {
                case BuyKey:
                case BuySellKey:
                    var sentGoods = new List<UserItem>(Goods);

                    for (int i = 0; i < Goods.Count; i++)
                        player.CheckItem(Goods[i]);

                    if (Settings.GoodsOn)
                    {
                        var callingNPC = NPCObject.Get(player.NPCObjectID);

                        if (callingNPC != null)
                        {
                            var usedGoods = callingNPC.UsedGoodsFor(player);
                            for (int i = 0; i < usedGoods.Count; i++)
                                player.CheckItem(usedGoods[i]);

                            // 默认脚本里打开的商店没有对应的 NPC，也就没有二手货。
                            sentGoods.AddRange(usedGoods);
                        }
                    }

                    player.SendNPCGoods(sentGoods, QuoteRate(player, shop: true), PanelType.Buy, Settings.GoodsHideAddedStats);

                    if (key == BuySellKey)
                    {
                        player.Enqueue(new S.NPCSell { PricePercent = Settings.GoodsSellPercent });
                    }
                    break;
                case BuyNewKey:
                case BuySellNewKey:
                    sentGoods = new List<UserItem>(Goods);

                    for (int i = 0; i < Goods.Count; i++)
                        player.CheckItem(Goods[i]);

                    player.SendNPCGoods(sentGoods, QuoteRate(player, shop: true), PanelType.Buy, Settings.GoodsHideAddedStats);

                    if (key == BuySellNewKey)
                    {
                        player.Enqueue(new S.NPCSell { PricePercent = Settings.GoodsSellPercent });
                    }
                    break;
                case SellKey:
                    player.Enqueue(new S.NPCSell { PricePercent = Settings.GoodsSellPercent });
                    break;
                case RepairKey:
                    player.Enqueue(new S.NPCRepair { Rate = QuoteRate(player, shop: false), LosesDurability = Settings.NormalRepairLosesDurability });
                    break;
                case SRepairKey:
                    player.SpecialRepairQuoteMultiplier = Settings.SpecialRepairPriceMultiplier;
                    player.Enqueue(new S.NPCSRepair { Rate = QuoteRate(player, shop: false), Multiplier = player.SpecialRepairQuoteMultiplier });
                    break;
                case CraftKey:
                    for (int i = 0; i < CraftGoods.Count; i++)
                        player.CheckItemInfo(CraftGoods[i].Item.Info);

                    player.SendNPCGoods((from x in CraftGoods where x.CanCraft(player) select x.Item).ToList(), PriceRate(player), PanelType.Craft);
                    break;
                case RefineKey:
                    if (player.Info.CurrentRefine != null)
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreRefiningItem), ChatType.System);
                        player.Enqueue(new S.NPCRefine { Rate = (Settings.RefineCost), Refining = true });
                        break;
                    }
                    else
                        player.Enqueue(new S.NPCRefine { Rate = (Settings.RefineCost), Refining = false });
                    break;
                case RefineCheckKey:
                    player.Enqueue(new S.NPCCheckRefine());
                    break;
                case Server.MirEnvir.StrengthenSystem.NpcKey: //全部位强化：打开强化界面
                    Server.MirEnvir.StrengthenSystem.OpenDialog(player);
                    break;
                case RefineCollectKey:
                    player.CollectRefine();
                    break;
                case ReplaceWedRingKey:
                    player.Enqueue(new S.NPCReplaceWedRing { Rate = Settings.ReplaceWedRingCost });
                    break;
                case StorageKey:
                    player.ResetStorageUnlock();
                    player.SendStorage();
                    player.Enqueue(new S.NPCStorage());
                    break;
                case BuyBackKey:
                    {
                        if (Settings.GoodsOn)
                        {
                            var callingNPC = NPCObject.Get(player.NPCObjectID);

                            if (callingNPC != null)
                            {
                                if (!callingNPC.BuyBack.ContainsKey(player.Name)) callingNPC.BuyBack[player.Name] = new List<UserItem>();

                                for (int i = 0; i < callingNPC.BuyBack[player.Name].Count; i++)
                                {
                                    player.CheckItem(callingNPC.BuyBack[player.Name][i]);
                                }

                                player.SendNPCGoods(callingNPC.BuyBack[player.Name], QuoteRate(player, shop: true), PanelType.Buy);
                            }
                        }
                    }
                    break;
                case BuyUsedKey:
                    {
                        if (Settings.GoodsOn)
                        {
                            var callingNPC = NPCObject.Get(player.NPCObjectID);

                            if (callingNPC != null)
                            {
                                var usedGoods = callingNPC.UsedGoodsFor(player);
                                for (int i = 0; i < usedGoods.Count; i++)
                                    player.CheckItem(usedGoods[i]);

                                player.SendNPCGoods(usedGoods, QuoteRate(player, shop: true), PanelType.BuySub, Settings.GoodsHideAddedStats);
                            }
                        }
                    }
                    break;
                case ConsignKey:
                    player.Enqueue(new S.NPCConsign());
                    break;
                case MarketKey:
                    player.UserMatch = false;
                    player.GetMarket(string.Empty, ItemType.Nothing);
                    break;
                case GuildCreateKey:
                    if (player.Info.Level < Settings.Guild_RequiredLevel)
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouNeedLevelToCreateGuild), Settings.Guild_RequiredLevel), ChatType.System);
                    }
                    else if (player.MyGuild == null)
                    {
                        player.CanCreateGuild = true;
                        player.Enqueue(new S.GuildNameRequest { NameLength = Settings.Guild_NameLength });
                    }
                    else
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreInGuild), ChatType.System);
                    break;
                case RequestWarKey:
                    if (player.MyGuild != null)
                    {
                        if (player.MyGuildRank != player.MyGuild.Ranks[0])
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouMustBeLeaderToRequestWar), ChatType.System);
                            return;
                        }
                        player.Enqueue(new S.GuildRequestWar());
                    }
                    else
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                    }
                    break;
                case SendParcelKey:
                    player.Enqueue(new S.MailSendRequest());
                    break;
                case CollectParcelKey:

                    sbyte result = 0;

                    if (player.GetMailAwaitingCollectionAmount() < 1)
                    {
                        result = -1;
                    }
                    else
                    {
                        foreach (var mail in player.Info.Mail)
                        {
                            if (mail.Parcel) mail.Collected = true;
                        }
                    }
                    player.Enqueue(new S.ParcelCollected { Result = result });
                    player.GetMail();
                    break;
                case AwakeningKey:
                    player.Enqueue(new S.NPCAwakening());
                    break;
                case DisassembleKey:
                    player.Enqueue(new S.NPCDisassemble());
                    break;
                case DowngradeKey:
                    player.Enqueue(new S.NPCDowngrade());
                    break;
                case ResetKey:
                    player.Enqueue(new S.NPCReset());
                    break;
                case PearlBuyKey:
                    for (int i = 0; i < Goods.Count; i++)
                        player.CheckItem(Goods[i]);

                    player.Enqueue(new S.NPCPearlGoods { List = Goods, Rate = PriceRate(player), Type = PanelType.Buy });
                    break;
                case HeroCreateKey:
                    if (player.Info.Level < Settings.Hero_RequiredLevel)
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouMustBeLevelToCreateHero), Settings.Hero_RequiredLevel), ChatType.System);
                        break;
                    }
                    player.CanCreateHero = true;
                    player.Enqueue(new S.HeroCreateRequest()
                    {
                        CanCreateClass = Settings.Hero_CanCreateClass
                    });
                    break;
                case HeroManageKey:
                    player.ManageHeroes();
                    break;
                case GuildTerritoryKey:
                    player.GetGuildTerritories(0);
                    break;
            }
        }

        public void Buy(PlayerObject player, ulong index, ushort count)
        {
            UserItem goods = null;

            for (int i = 0; i < Goods.Count; i++)
            {
                if (Goods[i].UniqueID != index) continue;
                goods = Goods[i];
                break;
            }

            bool isUsed = false;
            bool isBuyBack = false;

            var callingNPC = NPCObject.Get(player.NPCObjectID);

            if (callingNPC != null)
            {
                if (goods == null)
                {
                    goods = callingNPC.UsedGoodsFor(player).FirstOrDefault(item => item.UniqueID == index);
                    isUsed = goods != null;
                }

                if (goods == null)
                {
                    if (!callingNPC.BuyBack.ContainsKey(player.Name)) callingNPC.BuyBack[player.Name] = new List<UserItem>();
                    for (int i = 0; i < callingNPC.BuyBack[player.Name].Count; i++)
                    {
                        if (callingNPC.BuyBack[player.Name][i].UniqueID != index) continue;
                        goods = callingNPC.BuyBack[player.Name][i];
                        isBuyBack = true;
                        break;
                    }
                }
            }

            if (goods == null || count == 0 || count > goods.Info.StackSize) return;
            if (PlayerObject.PastExpiry(goods))
            {
                player.ReceiveChat("这件东西已经到期，不能买了。", ChatType.System);
                return;
            }

            if (isBuyBack || isUsed)
                count = Math.Min(count, goods.Count);
            if (count == 0) return;
            if ((isBuyBack || isUsed) && count < goods.Count && goods.Slots.Any(slot => slot != null)) return;

            // Price a copy so an unsuccessful purchase cannot change shared stock.
            UserItem pricedItem = goods.Clone();
            pricedItem.Count = count;

            bool pearl = player.NPCPage.Key.Equals(PearlBuyKey, StringComparison.OrdinalIgnoreCase);
            double totalCost = pricedItem.Price() * (double)(pearl ? PriceRate(player) : GoldShopRate(player));
            if (totalCost < 0 || totalCost > uint.MaxValue || double.IsNaN(totalCost)) return;
            uint cost = (uint)totalCost;
            uint baseCost = (uint)Math.Clamp(pricedItem.Price() * (double)GoldShopRate(player, true), 0, uint.MaxValue);
            var treasury = pearl ? null : callingNPC?.Conq?.GuildInfo;
            uint tax = treasury != null && cost > baseCost ? treasury.AcceptableTax(cost - baseCost) : 0;
            if (treasury != null)
                cost = Math.Min(cost, baseCost) + tax;

            if (pearl)
            {
                if (cost > player.Info.PearlCount) return;
            }
            else if (cost > player.Account.Gold) return;

            UserItem item = (isBuyBack || isUsed) ? pricedItem : Envir.CreateFreshItem(goods.Info);
            bool split = (isBuyBack || isUsed) && count < goods.Count;
            if (split)
            {
                item.UniqueID = Envir.CreateFreshItem(goods.Info).UniqueID;
                ItemInstanceStore.Copy(goods, item); // 限制、名字跟着分出去的那份
            }
            item.Count = count;

            if (!player.CanGainItem(item))
            {
                if (split) ItemInstanceStore.RemoveLostDrop(item);
                return;
            }

            if (pearl)
            {
                player.IntelligentCreatureLosePearls((int)cost);
            }
            else
            {
                player.Account.Gold -= cost;
                player.Enqueue(new S.LoseGold { Gold = cost });

                treasury?.CreditTax(tax);
            }

            player.GainItem(item);

            if (isUsed)
            {
                goods.Count -= count;
                if (goods.Count == 0) callingNPC.UsedGoods.Remove(goods);

                List<UserItem> newGoodsList = new List<UserItem>();
                newGoodsList.AddRange(Goods);
                newGoodsList.AddRange(callingNPC.UsedGoodsFor(player));

                callingNPC.NeedSave = true;

                player.SendNPCGoods(newGoodsList, QuoteRate(player, shop: true), player.NPCPage.Key.ToUpper() == BuyUsedKey ? PanelType.BuySub : PanelType.Buy, Settings.GoodsHideAddedStats);
            }

            if (isBuyBack)
            {
                goods.Count -= count;
                if (goods.Count == 0) callingNPC.BuyBack[player.Name].Remove(goods);
                player.SendNPCGoods(callingNPC.BuyBack[player.Name], QuoteRate(player, shop: true), PanelType.Buy);
            }
        }
        public void Sell(PlayerObject player, UserItem item)
        {
            /* Handle Item Sale */
        }
        public void Craft(PlayerObject player, ulong index, ushort count, int[] slots)
        {
            S.CraftItem p = new S.CraftItem();

            RecipeInfo recipe = null;

            for (int i = 0; i < CraftGoods.Count; i++)
            {
                if (CraftGoods[i].Item.UniqueID != index) continue;
                recipe = CraftGoods[i];
                break;
            }

            if (recipe == null || !recipe.CanCraft(player) || slots == null || slots.Length > player.Info.Inventory.Length ||
                slots.Any(slot => slot < 0 || slot >= player.Info.Inventory.Length) ||
                slots.Distinct().Count() != slots.Length)
            {
                player.Enqueue(p);
                return;
            }

            UserItem goods = recipe.Item;

            if (goods == null || goods.Count == 0 || count == 0 || count > goods.Info.StackSize)
            {
                player.Enqueue(p);
                return;
            }

            ulong totalCost = (ulong)recipe.Gold * count;
            if (totalCost > player.Account.Gold)
            {
                player.Enqueue(p);
                return;
            }

            bool hasItems = true;

            List<int> usedSlots = new List<int>();

            //Check Tools
            foreach (var tool in recipe.Tools)
            {
                bool found = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    int slot = slots[i];

                    if (usedSlots.Contains(slot)) continue;

                    if (slot < 0 || slot >= player.Info.Inventory.Length) continue;

                    UserItem item = player.Info.Inventory[slot];

                    if (item == null || item.Info != tool.Info) continue;

                    usedSlots.Add(slot);

                    if ((uint)Math.Floor(item.CurrentDura / 1000M) < count)
                    {
                        hasItems = false;
                        break;
                    }

                    found = true;
                    break;
                }

                if (!found) hasItems = false;
                if (!hasItems)
                {
                    break;
                }
            }

            //Check Ingredients
            foreach (var ingredient in recipe.Ingredients)
            {
                if (ingredient.Count * count > ingredient.Info.StackSize)
                {
                    player.Enqueue(p);
                    return;
                }

                ushort amount = (ushort)(ingredient.Count * count);

                for (int i = 0; i < slots.Length; i++)
                {
                    int slot = slots[i];

                    if (usedSlots.Contains(slot)) continue;

                    if (slot < 0 || slot >= player.Info.Inventory.Length) continue;

                    UserItem item = player.Info.Inventory[slot];

                    if (item == null || item.Info != ingredient.Info || item.RentalInformation != null) continue;

                    usedSlots.Add(slot);

                    if (ingredient.CurrentDura < ingredient.MaxDura && ingredient.CurrentDura > item.CurrentDura)
                    {
                        hasItems = false;
                        break;
                    }

                    if (amount > item.Count)
                    {
                        hasItems = false;
                        break;
                    }

                    amount = 0;
                    break;
                }

                if (amount > 0)
                {
                    hasItems = false;
                    break;
                }
            }

            if (!hasItems || usedSlots.Count != (recipe.Tools.Count + recipe.Ingredients.Count))
            {
                player.Enqueue(p);
                return;
            }

            if (count > (goods.Info.StackSize / goods.Count) || count < 1)
            {
                player.Enqueue(p);
                return;
            }

            UserItem craftedItem = Envir.CreateFreshItem(goods.Info);
            craftedItem.Count = (ushort)(goods.Count * count);

            if (!player.CanGainItem(craftedItem))
            {
                player.Enqueue(p);
                return;
            }

            List<int> usedSlots2 = new List<int>();

            //Use Tool Durability
            foreach (var tool in recipe.Tools)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    int slot = slots[i];

                    if (usedSlots2.Contains(slot)) continue;

                    if (slot < 0 || slot >= player.Info.Inventory.Length) continue;

                    UserItem item = player.Info.Inventory[slot];

                    if (item == null || item.Info != tool.Info) continue;

                    usedSlots2.Add(slot);

                    player.DamageItem(item, (int)(count * 1000), true);

                    break;
                }
            }

            //Take Ingredients
            foreach (var ingredient in recipe.Ingredients)
            {
                ushort amount = (ushort)(ingredient.Count * count);

                for (int i = 0; i < slots.Length; i++)
                {
                    int slot = slots[i];

                    if (usedSlots2.Contains(slot)) continue;

                    if (slot < 0 || slot >= player.Info.Inventory.Length) continue;

                    UserItem item = player.Info.Inventory[slot];

                    if (item == null || item.Info != ingredient.Info || item.RentalInformation != null) continue;

                    usedSlots2.Add(slot);

                    if (item.Count > amount)
                    {
                        player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = amount });
                        player.Info.Inventory[slot].Count -= amount;
                        break;
                    }
                    else
                    {
                        player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                        amount -= item.Count;
                        player.Info.Inventory[slot] = null;
                    }

                    break;
                }
            }

            //Take Gold
            player.Account.Gold -= (uint)totalCost;
            player.Enqueue(new S.LoseGold { Gold = (uint)totalCost });

            if (Envir.Random.Next(100) >= recipe.Chance + player.Stats[Stat.CraftRatePercent])
            {
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CraftingAttemptFailed), ChatType.System);
            }
            else
            {
                //Give Item
                player.GainItem(craftedItem);
            }

            p.Success = true;
            player.Enqueue(p);
        }
    }

    public enum NPCScriptType
    {
        Normal,
        Called,
        AutoPlayer,
        AutoMonster,
        Robot,
        QuestMission
    }
}
