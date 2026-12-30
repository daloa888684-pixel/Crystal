using System.Drawing;
using C = ClientPackets;
using Server.MirDatabase;
using Server.WorldMerge;
using Server.MirEnvir;
using Server.MirNetwork;
using S = ServerPackets;
using Timer = Server.MirEnvir.Timer;

namespace Server.MirObjects
{
    public partial class PlayerObject : HumanObject
    {
        private long NextTradeTime;
        private long NextGroupInviteTime;

        public bool GlobalFastRun { get; } = Settings.GlobalFastRun;
        public bool GMLogin, EnableGroupRecall, EnableGuildInvite, AllowMarriage, AllowLoverRecall, AllowMentor, HasMapShout, HasServerShout; //TODO - Remove        

        public long LastRecallTime, LastTeleportTime, LastProbeTime;
        public long NextMailTime;
        public long MenteeEXP;

        public bool WarZone = false;

        public int CurrentHeroIndex;
        private HeroInfo currentHero;
        public HeroInfo CurrentHero
        {
            get { return currentHero; }
            set
            {
                currentHero = value;

                if (currentHero != null)
                {
                    Info.CurrentHeroIndex = currentHero.Index;
                    for (int i = 0; i < Info.Heroes.Length; i++)
                    {
                        if (Info.Heroes[i].Index != currentHero.Index) continue;
                        CurrentHeroIndex = i;
                        break;
                    }
                }
                else
                {
                    Info.CurrentHeroIndex = 0;
                    CurrentHeroIndex = -1;
                }

            }
        }
        public HeroObject Hero;
        internal HeroObject HeroLastHitter;

        protected AccountInfo account;
        public virtual AccountInfo Account
        {
            get { return account; }
            set { account = value; }
        }

        public override bool CanMove
        {
            get
            {
                return base.CanMove && !Fishing;
            }
        }
        public override bool CanWalk
        {
            get
            {
                return base.CanWalk && !Fishing;
            }
        }
        public override bool CanAttack
        {
            get
            {
                return base.CanAttack && !Fishing;
            }
        }
        protected override bool CanCast
        {
            get
            {
                return base.CanCast && !Fishing;
            }
        }

        public bool NewMail = false;

        public override int PKPoints
        {
            get { return Info.PKPoints; }
            set { Info.PKPoints = value; }
        }

        public int BindMapIndex
        {
            get { return Info.BindMapIndex; }
            set { Info.BindMapIndex = value; }
        }
        public Point BindLocation
        {
            get { return Info.BindLocation; }
            set { Info.BindLocation = value; }
        }

        public int FishingChance, FishingChanceCounter, FishingProgressMax, FishingProgress, FishingAutoReelChance = 0, FishingNibbleChance = 0;
        public bool Fishing, FishingAutocast, FishFound, FishFirstFound;

        public const long TurnDelay = 350, HarvestDelay = 350, FishingCastDelay = 750, FishingDelay = 200, MovementDelay = 2000;
        public long ChatTime, ShoutTime, FishingTime, FishingFoundTime, CreatureTimeLeftTicker, RestedTime, MovementTime;

        public byte ChatTick;

        public bool SendIntelligentCreatureUpdates = false;

        protected int _fishCounter, _restedCounter;

        public uint NPCObjectID;
        public int NPCScriptID;
        public NPCPage NPCPage;
        internal int SpecialRepairQuoteMultiplier = S.NPCSRepair.DefaultMultiplier;
        public Dictionary<NPCSegment, bool> NPCSuccess = new Dictionary<NPCSegment, bool>();
        public bool NPCDelayed;
        internal List<NPCPage> QuestMissionPages;
        public List<string> NPCSpeech = new List<string>();
        public Dictionary<string, object> NPCData = new Dictionary<string, object>();

        private bool StorageUnlocked;

        public bool UserMatch;
        public string MatchName;
        public ItemType MatchType;
        public MarketPanelType MarketPanelType;
        public short MinShapes, MaxShapes;

        public int PageSent;
        public List<AuctionInfo> Search = new List<AuctionInfo>();

        public bool CanCreateGuild = false;

        public GuildObject PendingGuildInvite = null;
        public bool GuildNoticeChanged = true; //set to false first time client requests notice list, set to true each time someone in guild edits notice
        public bool GuildMembersChanged = true;//same as above but for members
        public bool GuildCanRequestItems = true;
        public bool RequestedGuildBuffInfo = false;

        public bool CanCreateHero = false;

        public bool AllowGroup
        {
            get { return Info.AllowGroup; }
            set { Info.AllowGroup = value; }
        }

        public bool AllowTrade
        {
            get { return Info.AllowTrade; }
            set { Info.AllowTrade = value; }
        }

        public bool AllowObserve
        {
            get { return Info.AllowObserve; }
            set { Info.AllowObserve = value; }
        }

        public PlayerObject MarriageProposal;
        public PlayerObject DivorceProposal;
        public PlayerObject MentorRequest;

        public PlayerObject GroupInvitation;
        public PlayerObject GroupOwner;
        public PlayerObject TradeInvitation;

        public PlayerObject TradePartner = null;
        public bool TradeLocked = false;
        private bool _checkingTradeScript;
        public uint TradeGoldAmount = 0;

        public PlayerObject ItemRentalPartner = null;
        public UserItem ItemRentalDepositedItem = null;
        public uint ItemRentalFeeAmount = 0;
        public uint ItemRentalPeriodLength = 0;
        public bool ItemRentalFeeLocked = false;
        public bool ItemRentalItemLocked = false;

        private long LastRankUpdate = Envir.Time;

        private Map LastValidMap;
        private Point LastValidLocation;

        public List<QuestProgressInfo> CurrentQuests
        {
            get { return Info.CurrentQuests; }
        }

        public List<int> CompletedQuests
        {
            get { return Info.CompletedQuests; }
        }

        public PlayerObject() { }

        public PlayerObject(CharacterInfo info, MirConnection connection) : base(info, connection) { }
        protected override void Load(CharacterInfo info, MirConnection connection)
        {
            if (info.Player != null)
            {
                throw new InvalidOperationException("Player.Info not Null.");
            }

            info.Player = this;
            info.Mount = new MountInfo(this);

            Connection = connection;
            Info = info;
            Account = Connection.Account;

            Stats = new Stats();

            Report = new Reporting(this);

            if (Account.AdminAccount)
            {
                IsGM = true;
                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NowGM), Name));
            }

            bool newCharacter = info.IsNewCharacter;
            if (newCharacter) NewCharacter();

            if (Info.GuildIndex != -1)
            {
                MyGuild = Envir.GetGuild(Info.GuildIndex);
            }

            if (info.CurrentHeroIndex > 0)
                CurrentHero = Envir.GetHeroInfo(info.CurrentHeroIndex);

            RefreshStats();

            if (HP == 0)
            {
                SetHP(Stats[Stat.HP]);
                SetMP(Stats[Stat.MP]);

                CurrentLocation = newCharacter
                    ? WorldCoordinateRules.NewRoleLocation(Envir.GetMap(BindMapIndex), BindLocation) : BindLocation;
                CurrentMapIndex = BindMapIndex;

                if (PKRules.IsRed(Info.PKPoints) && PKRules.ReviveToJail) //红名PK规则：[Jail] ReviveToJail
                {
                    if (PKRules.GetJail(out Map temp, out Point tempLocation))
                    {
                        CurrentMapIndex = temp.Info.Index;
                        CurrentLocation = tempLocation;
                    }
                }
            }
            else if (PKRules.JailOnLogin) //红名PK规则：[Jail] JailOnLogin
            {
                int jailMapIndex = CurrentMapIndex;
                Point jailLocation = CurrentLocation;
                PKRules.OnLoginLocation(this, ref jailMapIndex, ref jailLocation);
                CurrentMapIndex = jailMapIndex;
                CurrentLocation = jailLocation;
            }

            Info.LastLoginDate = Envir.Now;
        }

        // 保留登记时的职业槽位。正常登出与异常清理共用一次注销。
        private int registeredRankSlot;
        internal void UnregisterOnlineRank()
        {
            int slot = Interlocked.Exchange(ref registeredRankSlot, 0);
            if (slot == 0) return;
            Envir.OnlineRankingCount[0]--;
            Envir.OnlineRankingCount[slot]--;
        }

        private static bool MatchesSavedSummon(MonsterInfo info, string configured)
        {
            if (string.IsNullOrWhiteSpace(configured)) return false;
            if (string.Equals(info.Name, configured, StringComparison.OrdinalIgnoreCase)) return true;

            // 仅去掉方括号编号后才同名的普通宠物，仍沿用原来的保存规则。
            if (!string.Equals(info.LegacyGameName ?? info.GameName, configured, StringComparison.OrdinalIgnoreCase)) return false;
            // 库名优先；只有显示名时必须能唯一确认，别把同名的其他宝宝算进来。
            return (Envir.GetMonsterInfo(configured) ?? Envir.FindMonsterAlias(configured, out _)) == info;
        }

        public void StopGame(byte reason)
        {
            GMLogin = false;
            PendingGuildInvite = null;
            if (Node == null) return;

            ScriptTriggers.FlushFor(this); //排着队的触发先跑完再下线
            if (Node == null) return;
            ReturnWaitingHorn();

            safeZoneTriggersReady = false;
            DuelArena.End(this);
            ScriptTriggers.OnLogout(this); //脚本触发（feature-script-vars）
            ScriptTriggers.OnStopGameGom(this, reason); //小退 [@PlayReconnection]、大退 [@PlayOffLine]（claude/gom-file-triggers）
            PlayerAttrSystem.OnLogout(this); //自定义BUFF：下线清除/暂停计时（claude/player-attr-buff）
            GomAdminRates.OnLogout(this); //倍率：下线暂停计时（claude/gom-admin-rates）
            ScriptUiRuntime.Reset(this);
            personalTimers.Clear();

            if (CurrentMap != null && CurrentMap.ValidPoint(CurrentLocation))
            {
                CurrentMapIndex = CurrentMap.Info.Index;

                if (!CurrentMap.Info.RequiredGroup)
                {
                    LastValidMap = CurrentMap;
                    LastValidLocation = CurrentLocation;
                }
            }

            for (int i = Pets.Count - 1; i >= 0; i--)
            {
                MonsterObject pet = Pets[i];

                if (pet.Race == ObjectType.Creature)
                {
                    //dont save Creatures they will miss alot of AI-Info when they get spawned on login
                    UnSummonIntelligentCreature(((IntelligentCreatureObject)pet).PetType, false);

                    Pets.RemoveAt(i);
                    continue;
                }

                pet.Master = null;

                if (!pet.Dead)
                {
                    switch (Settings.PetSave)
                    {
                        case true when Settings.PetSave is true:

                            switch (Class)
                            {
                                case (MirClass.Assassin):

                                    if (Info.Name != Settings.AssassinCloneName)
                                    {
                                        Info.Pets.Add(new PetInfo(pet));
                                    }

                                    break;
                                default:

                                    Info.Pets.Add(new PetInfo(pet));

                                    break;
                            }

                            break;
                        case false when Settings.PetSave is false:
                            switch (Class)
                            {
                                case (MirClass.Wizard):

                                    if (MatchesSavedSummon(pet.Info, Settings.CloneName))
                                    {
                                        Info.Pets.Add(new PetInfo(pet));
                                    }
                                    else
                                    {
                                        Info.Pets.Add(new PetInfo(pet)
                                        {
                                            //不限时的记 -1，限时的记剩余时间
                                            TameTime = pet.TameTime == 0 ? -1 : Math.Max(1, pet.TameTime - Envir.Time)
                                        });
                                    }

                                    break;

                                case (MirClass.Taoist):
                                    if (MatchesSavedSummon(pet.Info, Settings.SkeletonName) ||
                                        MatchesSavedSummon(pet.Info, Settings.AngelName) ||
                                        MatchesSavedSummon(pet.Info, Settings.ShinsuName))
                                        Info.Pets.Add(new PetInfo(pet));

                                    break;
                            }

                            break;
                    }

                    if (pet.CurrentMap != null && pet.Node != null) //刚召唤、还没落到地图上的没有地图
                    {
                        Envir.MonsterCount--;
                        pet.CurrentMap.MonsterCount--;

                        pet.CurrentMap.RemoveObject(pet);
                        pet.Despawn();
                    }

                    Pets.RemoveAt(i);
                }
            }

            if (HeroSpawned)
                RuntimeGuard.Run("下线收英雄", this, static p => p.DespawnHero());

            for (int i = 0; i < Info.Magics.Count; i++)
            {
                var magic = Info.Magics[i];

                if (Envir.Time < (magic.CastTime + magic.GetDelay()))
                {
                    magic.CastTime -= Envir.Time;
                }
                else
                {
                    magic.CastTime = int.MinValue;
                }
            }

            for (int i = Buffs.Count - 1; i >= 0; i--)
            {
                var buff = Buffs[i];
                buff.Caster = null;
                buff.ObjectID = 0;

                if (buff.Properties.HasFlag(BuffProperty.RemoveOnExit))
                {
                    Buffs.RemoveAt(i);
                }
            }

            for (int i = 0; i < PoisonList.Count; i++)
            {
                var poison = PoisonList[i];
                poison.Owner = null;
            }

            if (MyGuild != null)
            {
                RuntimeGuard.Run("下线通知行会", this, static p => p.MyGuild.PlayerLogged(p, false));
            }

            Envir.Players.Remove(this);

            // 各步分开做，前一步出错后面照做：没退回的东西、没退的队都在后面
            RuntimeGuard.Run("下线离开地图", this, static p =>
            {
                p.CurrentMap.RemoveObject(p);
                p.Broadcast(new S.ObjectRemove { ObjectID = p.ObjectID });
            });

            RuntimeGuard.Run("下线副本结算", this, DungeonSystem.OnStopGame); //副本计时结算（feature-dungeon）：在副本里下线，存档位置改到出口
            RuntimeGuard.Run("下线镜像地图", this, GomMirrorMaps.SaveExitOnLogout);

            RuntimeGuard.Run("下线撤下对象", this, static p => p.Despawn());
            RuntimeGuard.Run("下线退队", this, static p => p.LeaveGroup());
            RuntimeGuard.Run("下线退交易", this, static p => p.TradeCancel(offline: true));
            RuntimeGuard.Run("下线退租借", this, static p => p.CancelItemRental());
            RuntimeGuard.Run("下线退精炼", this, static p => p.RefineCancel());
            RuntimeGuard.Run("下线通知伴侣", this, static p => p.LogoutRelationship());
            RuntimeGuard.Run("下线通知师徒", this, static p => p.LogoutMentor());

            string logReason = LogOutReason(reason);

            MessageQueue.Enqueue(logReason);

            Fishing = false;

            Info.LastIP = Connection.IPAddress;
            Info.LastLogoutDate = Envir.Now;

            Report.Disconnected(logReason);
            Connection.WorldMapSetupSent = false;

            UnregisterOnlineRank();
            CleanUp();
        }
        private string LogOutReason(byte reason)
        {
            switch (reason)
            {
                //0-10 are 'senddisconnect to client'
                case 0:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ServerClosed), Name);
                case 1:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DoubleLogin), Name);
                case 2:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatMsgTooLong), Name);
                case 3:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ServerCrashed), Name);
                case 4:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.KickedByAdmin), Name);
                case 5:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MaximunConnectionsReached), Name);
                case 6:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AccountBanded), Name);
                case S.Disconnect.OfflinePlay:
                    return $"{Name} 已下线，开始离线挂机。";
                case 10:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WrongClientVersion), Name);
                case 20:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutMissingReason), Name);
                case 21:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLogoutReasonTimeoutMessage), Name);
                case 22:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLogoutClosedGameMessage), Name);
                case 23:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutSelectCharReasonMessage), Name);
                case 24:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutReasonObserve), Name);
                default:
                    return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedOutUnknownReason), Name);
            }
        }
        protected override void NewCharacter()
        {
            if (Envir.StartPoints.Count == 0) return;

            SetBind();

            base.NewCharacter();
            if (!Settings.TestServer) return;

            Level = Settings.TestStartLevel;
            Account.Gold = (uint)Math.Min((ulong)Account.Gold + Settings.TestStartGold, uint.MaxValue);
        }
        public override void Process()
        {
            if (Connection == null || Node == null || Info == null) return;

            if (GroupInvitation != null && GroupInvitation.Node == null)
                GroupInvitation = null;

            base.Process();

            ScriptTriggers.CheckPersonCombat(this);
            NPCSegment.ProcessClassicGomTimers(this); //自动加减元宝（claude/gom-cmd3-state）
            NPCSegment.ProcessClassicGomPlaces(this); //依次传送、限时捡取（claude/gom-cmd3-places）
            ScriptUiRuntime.Prune(this);
            ProcessScriptHealth();
            if (Envir.Time >= _nextEtElementExpiry) RefreshStats();
            if (_prayerSetRefreshAt > 0 && Envir.Time >= _prayerSetRefreshAt)
            {
                _prayerSetRefreshAt = 0;
                RefreshStats();
            }
            if (Settings.RestedPeriod > 0 && Envir.Time > RestedTime)
            {
                _restedCounter = InSafeZone ? _restedCounter + 1 : _restedCounter;

                if (_restedCounter > 0)
                {
                    int count = _restedCounter / (Settings.RestedPeriod * 60);

                    GiveRestedBonus(count);
                }

                RestedTime = Envir.Time + Settings.Second;
            }

            if (NewMail)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NewMail), ChatType.System);

                GetMail();
            }

            AnnounceScriptMail();

            if (Account.HasExpandedStorage && Envir.Now > Account.ExpandedStorageExpiryDate)
            {
                Account.HasExpandedStorage = false;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpired), ChatType.System);
                Enqueue(new S.ResizeStorage { Size = Account.Storage.Length, HasExpandedStorage = Account.HasExpandedStorage, ExpiryTime = Account.ExpandedStorageExpiryDate });
            }

            if (Fishing && Envir.Time > FishingTime)
            {
                _fishCounter++;
                UpdateFish();
            }

            // [RG] Immediate enforcement
            if (!IsGM && Node != null && CurrentMap?.Info?.RequiredGroup == true)
            {
                int required = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;

                if (have < required)
                {
                    ForceLeaveGroupRequiredMap();
                }
            }
            RefreshCreaturesTimeLeft();
            ProcessRangePickup();
            RecycleSystem.Process(this);
            SendAutoPlayRules();
            StrengthenSystem.Process(this); //全部位强化：同步规则表
            PKRules.Process(this); //红名PK规则：变红名送监狱、红名进安全区
            CombatPowerSystem.Process(this); //战斗力：变了就发给客户端（claude/combat-power）
            ExtraEquipConfig.Process(this); //装备栏扩展：同步扩展装备位配置
            CurrencySystem.Sync(this);
            PlayerAttrSystem.Process(this); //自定义BUFF：到期检查（claude/player-attr-buff）
            MainButtons.Process(this); //主界面常驻按钮：登录、重载、脚本改了就重发（claude/main-buttons）
            BagSlotConfig.Process(this); //背包侧边专属格：同步专属格配置（claude/bag-side-slots）
            GomAdminRates.Process(this); //倍率：到期检查（claude/gom-admin-rates）
            GameValidation.Process(this);
            GameConvenience.Process(this);
            bool hiddenNames = MapParameters.HideNames(CurrentMap);
            if (_mapNamesHidden != hiddenNames)
            {
                _mapNamesHidden = hiddenNames;
                // 原有称号和转生也受地图显隐控制，未设置名字装饰时同样要同步给本人。
                Enqueue(GetExtraUpdate());
                BroadcastInfo();
                if (HeroSpawned) Hero?.BroadcastInfo();
            }
            // 死亡降级和资料页修改也会改变等级，不一定经过 LevelUp。
            if (_rankTemplate != null && _rankLevel != Level) SetRankName(_rankTemplate);
            MapParameters.Process(this, ref _nextMapParameterCheck, ref _lastMapRadius);
        }

        private bool safeZoneTriggersReady;

        public override void OnSafeZoneChanged()
        {
            base.OnSafeZoneChanged();
            if (!InSafeZone) SafeZoneRewards.Reset(this);
            if (safeZoneTriggersReady && Node != null)
                ScriptTriggers.OnEtSafeZoneChanged(this);
        }

        private long _nextMapParameterCheck;
        private int _lastMapRadius = -1;
        private bool _mapNamesHidden;

        private void OnParameterMapEnter(bool charge = true)
        {
            if (NPCData.TryGetValue("NPCMoveMap", out var target) && target is Map { DungeonInstance: true } && target != CurrentMap)
            {
                NPCData.Remove("NPCMoveMap");
                NPCData.Remove("NPCMoveCoord");
            }
            _nextMapParameterCheck = 0;
            _lastMapRadius = -1;
            _mapNamesHidden = MapParameters.HideNames(CurrentMap);
            MapParameters.Enter(this, charge);
            Enqueue(GetExtraUpdate());
        }

        //内挂：登录后和每次换地图后，把这张地图的挂机规则发给客户端
        private Map _autoPlayRulesMap;
        private void SendAutoPlayRules()
        {
            if (CurrentMap == null || CurrentMap == _autoPlayRulesMap) return;
            _autoPlayRulesMap = CurrentMap;
            AutoPlayGuard.MapChanged(this);
            Enqueue(AutoPlayConfig.CreateRules(CurrentMap));
        }
        public override void Process(DelayedAction action)
        {
            if (action.FlaggedToRemove)
                return;

            switch (action.Type)
            {
                case DelayedType.Magic:
                    CompleteMagic(action.Params);
                    break;
                case DelayedType.Damage:
                    CompleteAttack(action.Params);
                    break;
                case DelayedType.MapMovement:
                    CompleteMapMovement(action.Params);
                    break;
                case DelayedType.Mine:
                    CompleteMine(action.Params);
                    break;
                case DelayedType.NPC:
                    action.FlaggedToRemove = true; //页里让人下线时，不会把正在跑的这条再跑一遍
                    CompleteNPC(action.Params, action);
                    break;
                case DelayedType.PersonalNpcTimer:
                    CompletePersonalTimer(action);
                    break;
                case DelayedType.ScriptNotice:
                    CompleteScriptNotice(action);
                    break;
                case DelayedType.Poison:
                    CompletePoison(action.Params);
                    break;
                case DelayedType.DamageIndicator:
                    CompleteDamageIndicator(action.Params);
                    break;
                case DelayedType.Quest:
                    CompleteQuest(action.Params);
                    break;
                case DelayedType.SpellEffect:
                    CompleteSpellEffect(action.Params);
                    break;
            }
        }
        protected override void Moved()
        {
            base.Moved();
            CheckConquest();
            CancelTradeAndRental();
        }

        private void CancelTradeAndRental()
        {
            if (TradePartner != null) TradeCancel();
            if (ItemRentalPartner != null) CancelItemRental();
        }

        public override void Die() => DieFromHit(null);

        internal void DieFromHit(MapObject hitSource)
        {
            if (ScriptTriggers.TryGetArg(this, ScriptTriggers.EtDeathBeforeMark, out _)) return;
            if (ScriptRevive(hitSource)) return; //CHANGEMODEEX、CHANGESP（claude/gom-old-states）
            if (SpecialMode.HasFlag(SpecialItemMode.Revival) && Envir.Time > LastRevivalTime && ScriptChance(10) &&
                !(hitSource != null && EtElementCatalog.Roll(hitSource.Stats[Stat.EtPreventRevival])))
            {
                LastRevivalTime = Envir.Time + 300000;

                for (var i = (int)EquipmentSlot.RingL; i <= (int)EquipmentSlot.RingR; i++)
                {
                    var item = Info.Equipment[i];

                    if (item == null) continue;
                    if (!(item.Info.Unique.HasFlag(SpecialItemMode.Revival)) || item.CurrentDura < 1000) continue;
                    ScriptTriggers.BeforePersonRevive(this, "复活戒指");
                    SetHP(Stats[Stat.HP]);
                    item.CurrentDura = (ushort)(item.CurrentDura - 1000);
                    Enqueue(new S.DuraChanged { UniqueID = item.UniqueID, CurrentDura = item.CurrentDura });
                    RefreshStats();
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SecondChanceAtLife), ChatType.System);
                    return;
                }
            }

            MapObject etKiller = LastHitTime >= Envir.Time ? (MapObject)HeroLastHitter ?? LastHitter : null;
            if (!ScriptTriggers.BeforeEtDeath(this, etKiller))
            {
                SetHP(1);
                return;
            }

            if (LastHitter != null && LastHitter.Race == ObjectType.Player)
            {
                PlayerObject hitter = (PlayerObject)LastHitter;

                if (AtWar(hitter) || WarZone)
                {
                    hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ProtectedByLaw), ChatType.System);
                }
                else if (Envir.Time > BrownTime && !PKRules.IsRed(PKPoints))
                {
                    UserItem weapon = hitter.Info.Equipment[(byte)EquipmentSlot.Weapon];

                    int previousPk = hitter.PKPoints;
                    hitter.PKPoints = (int)Math.Min(int.MaxValue, (long)LastHitter.PKPoints + PKRules.KillAddPoints); //红名PK规则：[PK] KillAddPoints
                    if (HeroLastHitter?.Owner == hitter)
                        HeroLastHitter.PKPoints = (int)Math.Min(int.MaxValue, (long)HeroLastHitter.PKPoints + PKRules.KillAddPoints);
                    ScriptTriggers.PersonPkChanged(hitter, this, previousPk);
                    hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MurderPlayer), Name), ChatType.System);
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MurderedByPlayer), LastHitter.Name), ChatType.System);

                    if (weapon != null && weapon.AddedStats[Stat.Luck] > (Settings.MaxLuck * -1) && PKRules.WeaponCurseRate > 0 && Envir.Random.Next(PKRules.WeaponCurseRate) == 0 && //红名PK规则：[PK] WeaponCurseRate
                        ScriptTriggers.BeforeWeaponCurse(hitter, weapon)) //[@BeginWeaponUnlock]（claude/gom-cmd3-triggers）
                    {
                        weapon.AddedStats[Stat.Luck]--;
                        hitter.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponHasBeenCursed), ChatType.System);
                        hitter.Enqueue(new S.RefreshItem { Item = weapon });
                    }
                }
            }

            UnSummonIntelligentCreature(SummonedCreatureType);

            if (HeroSpawned)
                DespawnHero();

            for (int i = Pets.Count - 1; i >= 0; i--)
            {
                if (Pets[i].Dead) continue;
                Pets[i].Die();
            }

            RemoveBuff(BuffType.MagicShield);
            RemoveBuff(BuffType.ElementalBarrier);

            //拦截触发点：死亡掉东西前，脚本可以让这次什么都不掉（claude/script-triggers）
            GomScriptValues.RememberDeath(this);
            bool redDrop = PKRules.IsRedForDrop(PKPoints);
            bool willDrop = redDrop ? (PKRules.RedDropInSafeZone || !InSafeZone) : (!InSafeZone && !CurrentMap.Info.NoDropPlayer);
            _deathInsuranceUsed = false;
            _etDeathEquipmentProtected = false;
            if (!GomAdminRates.SkipDeathDrop(this) && willDrop && ScriptTriggers.BeforePersonDieDrop(this, LastHitter, redDrop))
            {
                if (PKRules.IsRedForDrop(PKPoints))
                {
                    if (PKRules.RedDropInSafeZone || !InSafeZone)
                        RedDeathDrop(LastHitter);
                }
                else if (!InSafeZone)
                {
                    DeathDrop(LastHitter);
                }

                if (!CurrentMap.Info.NoDropPlayer && (!InSafeZone || redDrop && PKRules.RedDropInSafeZone))
                    DropDeathGold();
            }

            HP = 0;
            Dead = true;
            DeathDialogPage = null;
            // 先按原规则处理死亡掉落，再把未成交的钱物退回。
            CancelTradeAndRental();
            DuelArena.End(this);
            HeroLastHitter = null;
            GomRememberDeath(LastHitTime >= Envir.Time ? LastHitter : null);

            LogTime = Envir.Time;
            BrownTime = Envir.Time;

            Enqueue(new S.Death { Direction = Direction, Location = CurrentLocation });
            Broadcast(new S.ObjectDied { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            for (int i = 0; i < Buffs.Count; i++)
            {
                Buff buff = Buffs[i];

                if (!buff.Properties.HasFlag(BuffProperty.RemoveOnDeath)) continue;

                RemoveBuff(buff.Type);
            }

            PlayerAttrSystem.OnDeath(this); //自定义BUFF：死亡消失（claude/player-attr-buff）

            PoisonList.Clear();
            InTrapRock = false;

            SettleLevelPk(hitSource);
            ScriptTriggers.OnKillPlayer(this, LastHitter); //杀人触发 [@KillPlay]，给杀人的一方跑（claude/gom-file-triggers）
            CallDefaultNPC(DefaultNPCType.Die);
            ScriptTriggers.OnEtDeath(this, etKiller);

            Report.Died(CurrentMap.Info.FileName);
        }
        private bool _deathInsuranceUsed;

        internal bool TryUseDeathInsurance(UserItem equipped)
        {
            if (_deathInsuranceUsed || PKRules.DeathInsuranceLimit == 0 || string.IsNullOrWhiteSpace(PKRules.DeathInsuranceItem) ||
                !StrengthenSystem.TryConsumeMaterials(this, StrengthenSystem.ConfiguredMaterial(
                    PKRules.DeathInsuranceItem, PKRules.IniPath, "DeathProtection", "InsuranceItem"), 1, equipped))
                return false;

            _deathInsuranceUsed = true;
            ReceiveChat($"死亡投保已生效，保留装备 {equipped.FriendlyName}。", ChatType.System);
            return true;
        }

        private void DropDeathGold()
        {
            if (!PKRules.EnableDeathGold) return;
            uint amount = Math.Min(Account.Gold, PKRules.ExtraDeathGold);
            if (amount == 0 || !new ItemObject(this, amount).Drop(Settings.DropRange))
                return;

            Account.Gold -= amount;
            Enqueue(new S.LoseGold { Gold = amount });
        }

        private void RedDeathDrop(MapObject killer)
        {
            int remaining = PKRules.MaxDropStacks > 0 ? PKRules.MaxDropStacks : int.MaxValue;
            bool keepEquipment = MapRestrictions.For(CurrentMap)?.KeepEquipment == true;
            if (PKRules.RedEquipDropRate > 0 && (killer == null || killer.Race != ObjectType.Player || PKRules.RedEquipDropByPlayer)) //红名PK规则：EquipDropWhenKilledByPlayer
            {
                for (var i = 0; i < Info.Equipment.Length; i++)
                {
                    var item = Info.Equipment[i];

                    if (item == null || keepEquipment && !BagSlotTable.IsBagIndex(i))
                        continue;

                    if (ItemInstanceStore.IsBound(ItemInstanceStore.Read(item)) || item.Info.Bind.HasFlag(BindMode.DontDeathdrop) || ItemInstanceStore.HasMailRule(item, EtMailRule.KeepOnDeath))
                        continue;

                    //装备栏扩展（claude/extra-equip）：扩展装备位死亡掉不掉看 ExtraEquip.ini，红名也一样
                    if (ExtraEquipTable.IsExtraIndex(i) && !ExtraEquipConfig.CanDeathDrop(i))
                        continue;

                    //背包专属格（claude/bag-side-slots）：专属格死亡掉不掉看 BagSlots.ini
                    if (BagSlotTable.IsBagIndex(i) && !BagSlotConfig.CanDeathDrop(i))
                        continue;

                    // TODO: Check this.
                    if ((item.WeddingRing != -1) && (Info.Equipment[(int)EquipmentSlot.RingL]?.UniqueID == item.UniqueID))
                        continue;

                    if (item.SealedInfo != null && item.SealedInfo.ExpiryDate > Envir.Now)
                        continue;

                    if (item.Info.Bind.HasFlag(BindMode.BreakOnDeath))
                    {
                        Info.Equipment[i] = null;
                        Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ShatteredOnDeath), item.FriendlyName), ChatType.System2);
                        Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
                    }

                    if (PKRules.RedEquipDropRate <= 0) continue; //红名PK规则：EquipDropRate=0 身上不掉

                    if (remaining <= 0 || Info.Equipment[i] != item) continue;
                    int? rate = PKRules.SlotRate(i, item.Info.Type, true);
                    if (rate is int percentRate && !ItemInstanceStore.MustDropOnce(item) &&
                        (percentRate == 0 || Envir.Random.Next(100) >= percentRate)) continue;
                    // 单设部位命中按一堆结算，未单设沿用原版拆分数量。
                    if (!rate.HasValue && item.Count > 1 && item.RentalInformation == null && !ItemInstanceStore.MustDropOnce(item))
                    {
                        var percent = Envir.RandomomRange(10, 4);
                        var count = (ushort)Math.Ceiling(item.Count / 10F * percent);

                        if (count == 0) continue; // 这次一张都不掉
                        if (count > item.Count)
                            throw new ArgumentOutOfRangeException();

                        if (ScriptKeepOnDeath(item, i, true, count) || Info.Equipment[i] != item) continue; //拦截触发点：这件不掉（claude/script-triggers）

                        var temp2 = item.Clone(); //限时、绑定、鉴定这些要跟着分出去的那份
                        temp2.UniqueID = Envir.CreateFreshItem(item.Info).UniqueID;
                        ItemInstanceStore.Copy(item, temp2);
                        temp2.Count = count;

                        if (!DropDeathEquipment(temp2, item))
                        {
                            ItemInstanceStore.RemoveLostDrop(temp2);
                            continue;
                        }

                        remaining--;
                        DropVisibility.EquipmentLost(this, temp2);
                        if (count == item.Count)
                            Info.Equipment[i] = null;

                        Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = count });
                        item.Count -= count;

                        Report.ItemChanged(item, count, 1, "RedDeathDrop");
                    }
                    else if (rate.HasValue || ItemInstanceStore.MustDropOnce(item) || Envir.Random.Next(PKRules.RedEquipDropRate) == 0 || ExtraPlayerDrop(killer, item)) //红名PK规则：EquipDropRate
                    {
                        if (ScriptKeepOnDeath(item, i, true, item.Count) || Info.Equipment[i] != item) continue; //拦截触发点：这件不掉（claude/script-triggers）

                        if (Envir.ReturnRentalItem(item, item.RentalInformation?.OwnerName, Info))
                        {
                            Info.Equipment[i] = null;
                            Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerDeathItemReturn), item.Info.FriendlyName), ChatType.Hint);
                            Report.ItemMailed(item, 1, 1, "Death Dropped Rental Item");

                            continue;
                        }
                        if (item.RentalInformation is { RentalLocked: false }) continue;

                        if (!DropDeathEquipment(item, item))
                            continue;

                        remaining--;
                        DropVisibility.EquipmentLost(this, item);
                        if (item.Info.GlobalDropNotify)
                            foreach (var player in Envir.Players)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerDroppedItem), Name, item.FriendlyName), ChatType.System2);
                            }

                        Info.Equipment[i] = null;
                        Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });

                        Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
                    }
                }

            }

            for (var i = 0; i < Info.Inventory.Length && remaining > 0 && !PKRules.ProtectBag; i++)
            {
                var item = Info.Inventory[i];

                if (item == null)
                    continue;

                if (ItemInstanceStore.IsBound(ItemInstanceStore.Read(item)) || item.Info.Bind.HasFlag(BindMode.DontDeathdrop) || ItemInstanceStore.HasMailRule(item, EtMailRule.KeepOnDeath))
                    continue;

                if (item.WeddingRing != -1)
                    continue;

                if (item.SealedInfo != null && item.SealedInfo.ExpiryDate > Envir.Now)
                    continue;

                //红名PK规则：BagDropRate（1 = 全掉，0 = 不掉）
                if (PKRules.RedBagDropRate <= 0 || (!ItemInstanceStore.MustDropOnce(item) && PKRules.RedBagDropRate > 1 &&
                    Envir.Random.Next(PKRules.RedBagDropRate) != 0 && !ExtraPlayerDrop(killer, item)))
                    continue;

                if (ScriptKeepOnDeath(item, i, false, item.Count) || Info.Inventory[i] != item) continue; //拦截触发点：这件不掉（claude/script-triggers）

                if (Envir.ReturnRentalItem(item, item.RentalInformation?.OwnerName, Info))
                {
                    Info.Inventory[i] = null;
                    Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });

                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemReturnedToOwnerOnDeath), item.Info.FriendlyName), ChatType.Hint);
                    Report.ItemMailed(item, 1, 1, "Death Dropped Rental Item");

                    continue;
                }
                if (item.RentalInformation is { RentalLocked: false }) continue;

                if (!DropItem(item, Settings.DropRange, true))
                    continue;

                remaining--;
                if (item.Info.GlobalDropNotify)
                    foreach (var player in Envir.Players)
                    {
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerItemDropped), Name, item.FriendlyName), ChatType.System2);
                    }

                Info.Inventory[i] = null;
                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });

                Report.ItemChanged(item, item.Count, 1, "RedDeathDrop");
            }

            RefreshStats();
        }
        public override void WinExp(uint amount, uint targetLevel = 0)
        {
            if (CurrentMap?.Info?.NoExperience == true) return;

            var limits = LevelLimits.Current;
            bool full = GomFullMonsterExp || (GroupMembers == null ? limits.FullSolo : limits.FullGroup);
            int basis = full && targetLevel > 0
                ? (int)Math.Clamp(amount, 1U, (uint)int.MaxValue) : ReduceExp(amount, targetLevel);
            int expPoint = (int)(basis * Settings.ExpRate);
            expPoint = GomAdminRates.ApplyKillExp(this, expPoint); //倍率：地图杀怪经验倍数 + 个人杀怪经验倍数（claude/gom-admin-rates）

            //party
            float[] partyExpRate = { 1.0F, 1.3F, 1.4F, 1.5F, 1.6F, 1.7F, 1.8F, 1.9F, 2F, 2.1F, 2.2F };

            if (GroupMembers != null)
            {
                // 算总等级、人数和发经验用同一个条件，隔着地图和死了的都不算。
                bool Shares(PlayerObject player) => player.CurrentMap == CurrentMap && !player.Dead &&
                    Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange);
                int sumLevel = 0;
                int nearCount = 0;
                for (int i = 0; i < GroupMembers.Count; i++)
                {
                    PlayerObject player = GroupMembers[i];

                    if (Shares(player))
                    {
                        sumLevel += player.Level;
                        nearCount++;
                    }
                }

                if (nearCount > partyExpRate.Length) nearCount = partyExpRate.Length;

                for (int i = 0; i < GroupMembers.Count; i++)
                {
                    PlayerObject player = GroupMembers[i];
                    if (Shares(player))
                    {
                        uint Share(int points) => (uint)((float)points * partyExpRate[nearCount - 1] * player.Level / sumLevel);
                        player.AwardExperience(GomAdminRates.ApplyMemberExp(this, player, Share(expPoint)), Share(basis));
                    }
                }
            }
            else
            {
                AwardExperience((uint)expPoint, (uint)basis);
            }

            if (HeroSpawned && !Hero.Dead)
            {
                expPoint = Hero.ReduceExp(amount, targetLevel);
                expPoint = (int)(expPoint * Settings.ExpRate);
                expPoint = GomAdminRates.ApplyHeroExp(this, expPoint); //倍率：英雄吃地图倍数和主人个人倍数（claude/gom-admin-rates）
                Hero.GainExp((uint)expPoint);
            }
        }
        internal void GomChangeExperience(string operation, long amount)
        {
            Int128 adjusted = operation switch
            {
                "+" => (Int128)Experience + amount,
                "-" => (Int128)Experience - amount,
                _ => amount,
            };
            long experience = (long)Int128.Clamp(adjusted, 0, long.MaxValue);
            if (Experience == experience) return;
            var limits = LevelLimits.Current;
            if (limits.LimitChangeExp && limits.AtLimit(Level) && experience > Experience) return;

            ushort previousLevel = Level;
            int stop = limits.StopLevel(Level, script: true);
            bool increased = experience > Experience;
            while (increased && Level < stop && MaxExperience > 0 && experience >= MaxExperience)
            {
                experience -= MaxExperience;
                Level++;
                RefreshLevelStats();
            }
            Experience = experience;

            if (Level != previousLevel)
            {
                ushort newLevel = Level;
                LevelUp();
                ScriptTriggers.OnEtPlayerLevelUp(this, previousLevel, newLevel);
                if (!IsGM) Envir.CheckRankUpdate(Info);
            }
            else if (Connection?.SupportsScriptExperience == true)
                Enqueue(new S.ScriptExperience { Experience = Experience });
            else
                Enqueue(new S.LevelChanged { Level = Level, Experience = Experience, MaxExperience = MaxExperience });
        }

        public override void GainExp(uint amount) => AwardExperience(amount, 0);

        private void AwardExperience(uint amount, uint killBasis)
        {
            if (!CanGainExp) return;

            if (amount == 0) return;

            if (CurrentMap?.Info?.NoExperience == true) return;

            if (Info.Married != 0)
            {
                if (HasBuff(BuffType.Lover, out Buff buff))
                {
                    CharacterInfo lover = Envir.Partner(Info, mentor: false);
                    PlayerObject loverPlayer = Envir.GetPlayer(lover?.Name);
                    if (loverPlayer != null && loverPlayer.CurrentMap == CurrentMap && Functions.InRange(loverPlayer.CurrentLocation, CurrentLocation, Globals.DataRange) && !loverPlayer.Dead)
                    {
                        amount += (uint)Math.Max(0, (amount * Stats[Stat.LoverExpRatePercent]) / 100);
                    }
                }
            }

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                if (HasBuff(BuffType.Mentee, out _))
                {
                    CharacterInfo mentor = Envir.Partner(Info, mentor: true);
                    PlayerObject mentorPlayer = Envir.GetPlayer(mentor?.Name);
                    if (mentorPlayer != null && mentorPlayer.CurrentMap == CurrentMap && Functions.InRange(mentorPlayer.CurrentLocation, CurrentLocation, Globals.DataRange) && !mentorPlayer.Dead)
                    {
                        if (GroupMembers != null && GroupMembers.Contains(mentorPlayer))
                            amount += (uint)Math.Max(0, (amount * Stats[Stat.MentorExpRatePercent]) / 100);
                    }
                }
            }

            if (Stats[Stat.ExpRatePercent] > 0)
            {
                amount += (uint)Math.Max(0, (amount * Stats[Stat.ExpRatePercent]) / 100);
            }

            // 只对杀怪基础份额计一次。普通给经验、任务等入口的 killBasis 为零。
            if (killBasis > 0 && Stats[Stat.EtKillExpBonus] > 0)
            {
                long bonus = (long)killBasis * Stats[Stat.EtKillExpBonus] / 100;
                amount = (uint)Math.Min(uint.MaxValue, (long)amount + bonus);
            }

            var limits = LevelLimits.Current;
            if (killBasis > 0 && limits.AtLimit(Level)) amount = (uint)limits.HighLevelGetExp;
            if (amount == 0) return;
            amount = ScriptTriggers.BeforeGetExp(this, amount); //得经验触发 [@GetExp]，脚本能改这次的经验（claude/gom-file-triggers）
            if (Experience >= 0) amount = (uint)Math.Min((long)amount, long.MaxValue - Experience);
            if (amount == 0) return;

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                MenteeEXP += (amount * Settings.MenteeExpBank) / 100;
            }

            Experience += amount;

            Enqueue(new S.GainExperience { Amount = amount });

            for (int i = 0; i < Pets.Count; i++)
            {
                MonsterObject monster = Pets[i];
                if (monster.CurrentMap == CurrentMap && Functions.InRange(monster.CurrentLocation, CurrentLocation, Globals.DataRange) && !monster.Dead)
                    monster.PetExp(amount);
            }

            if (MyGuild != null && MyGuild.Name != Settings.NewbieGuild)
                MyGuild.GainExp(amount);

            int stop = limits.StopLevel(Level, script: false);
            if (MaxExperience <= 0 || Experience < MaxExperience || Level >= stop)
            {
                // 没升级时，排行榜上的经验一小时刷一次；升级时 LevelUp 自己会刷
                if (!IsGM && Envir.Time - LastRankUpdate >= 3600 * 1000)
                {
                    LastRankUpdate = Envir.Time;
                    Envir.CheckRankUpdate(Info);
                }
                return;
            }

            ushort previousLevel = Level;
            var experience = Experience;
            while (Level < stop && MaxExperience > 0 && experience >= MaxExperience)
            {
                experience -= MaxExperience;
                Level++;
                RefreshLevelStats();
            }

            Experience = experience;

            ushort newLevel = Level;
            LevelUp();
            ScriptTriggers.OnEtPlayerLevelUp(this, previousLevel, newLevel);

            if (IsGM) return;
            LastRankUpdate = Envir.Time;
            Envir.CheckRankUpdate(Info); // 升级后剩下的经验也要记上
        }
        public override void LevelUp()
        {
            CallDefaultNPC(DefaultNPCType.LevelUp);

            base.LevelUp();

            Enqueue(new S.LevelChanged { Level = Level, Experience = Experience, MaxExperience = MaxExperience });

            if (Info.Mentor != 0 && !Info.IsMentor)
            {
                CharacterInfo Mentor = Envir.Partner(Info, mentor: true);
                if ((Mentor != null) && ((Info.Level + Settings.MentorLevelGap) > Mentor.Level))
                    MentorBreak();
            }

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange))
                    CurrentMap.NPCs[i].CheckVisible(this);
            }
            Report.Levelled(Level);

            if (IsGM) return;
            Envir.CheckRankUpdate(Info);
        }
        private void AddQuestItem(UserItem item)
        {
            if (item.Info.StackSize > 1) //Stackable
            {
                for (int i = 0; i < Info.QuestInventory.Length; i++)
                {
                    UserItem temp = Info.QuestInventory[i];
                    if (!ItemInstanceStore.CanStack(item, temp) || temp.Count >= temp.Info.StackSize) continue;

                    if (item.Count + temp.Count <= temp.Info.StackSize)
                    {
                        temp.Count += item.Count;
                        return;
                    }
                    item.Count -= (ushort)(temp.Info.StackSize - temp.Count);
                    temp.Count = temp.Info.StackSize;
                }
            }

            for (int i = 0; i < Info.QuestInventory.Length; i++)
            {
                if (Info.QuestInventory[i] != null) continue;
                Info.QuestInventory[i] = item;

                return;
            }
        }
        public void CheckQuestInfo(QuestInfo info)
        {
            if (Connection.SentQuestInfo.Contains(info)) return;
            Enqueue(new S.NewQuestInfo { Info = info.CreateClientQuestInfo(this) });
            Connection.SentQuestInfo.Add(info);
        }
        public void CheckRecipeInfo(RecipeInfo info)
        {
            if (Connection.SentRecipeInfo.Contains(info)) return;

            CheckItemInfo(info.Item.Info);

            foreach (var tool in info.Tools)
            {
                CheckItemInfo(tool.Info);
            }

            foreach (var ingredient in info.Ingredients)
            {
                CheckItemInfo(ingredient.Info);
            }

            Enqueue(new S.NewRecipeInfo { Info = info.CreateClientRecipeInfo() });
            Connection.SentRecipeInfo.Add(info);
        }
        public void CheckMapInfo(MapInfo mapInfo)
        {
            if (mapInfo == null) return;
            if (!Connection.WorldMapSetupSent)
            {
                Enqueue(new S.WorldMapSetupInfo { Setup = Settings.WorldMapSetup, TeleportToNPCCost = Settings.TeleportToNPCCost });
                Connection.WorldMapSetupSent = true;
            }

            if (Connection.SentMapInfo.Contains(mapInfo)) return;

            var map = Envir.GetMap(mapInfo.Index);
            if (map == null) return;

            var info = new ClientMapInfo()
            {
                Width = map.Width,
                Height = map.Height,
                BigMap = mapInfo.BigMap,
                Title = mapInfo.GameTitle
            };

            foreach (MovementInfo mInfo in mapInfo.Movements.Where(x => x.ShowOnBigMap))
            {
                Map destMap = Envir.GetMap(mInfo.MapIndex);
                if (destMap is null)
                    continue;
                var cmInfo = new ClientMovementInfo()
                {
                    Destination = mInfo.MapIndex,
                    Location = mInfo.Source,
                    Icon = mInfo.Icon
                };

                cmInfo.Title = destMap.Info.GameTitle;

                info.Movements.Add(cmInfo);
            }

            foreach (NPCObject npc in Envir.NPCs.Where(x => x.CurrentMap == map && x.Info.ShowOnBigMap).OrderBy(x => x.Info.BigMapIcon))
            {
                ClientNPCInfo clientInfo = npc.Info.ClientInformation;
                clientInfo.ObjectID = npc.ObjectID;
                info.NPCs.Add(clientInfo);
            }

            Enqueue(new S.NewMapInfo { MapIndex = mapInfo.Index, Info = info });
            Connection.SentMapInfo.Add(mapInfo);
        }
        private void SetBind()
        {
            SafeZoneInfo szi = Envir.StartPoints[Envir.Random.Next(Envir.StartPoints.Count)];

            BindMapIndex = szi.Info.Index;
            BindLocation = szi.Location;
        }
        protected override void SetBindSafeZone(SafeZoneInfo szi)
        {
            // 独立副本和镜像里的安全区照常保护人物，回城点只记在常驻地图。
            if (CurrentMap.DungeonInstance || CurrentMap.IsWholeMapZone(szi)) return;
            BindLocation = szi.Location;
            BindMapIndex = CurrentMapIndex;
        }
        public void StartGame()
        {
            Map temp = Envir.GetMap(CurrentMapIndex);

            if (temp != null && temp.Info.NoReconnect)
            {
                Map temp1 = Envir.GetMapByNameAndInstance(temp.Info.NoReconnectMap);
                if (temp1 != null)
                {
                    temp = temp1;
                    CurrentMapIndex = temp.Info.Index;
                    CurrentLocation = GetRandomPoint(40, 0, temp);
                }
            }

            if (temp == null || !temp.ValidPoint(CurrentLocation))
            {
                temp = Envir.GetMap(BindMapIndex);
                if (temp != null && temp.ValidPoint(BindLocation))
                    CurrentLocation = BindLocation;
                else if (WorldCoordinateRules.TryEmergency(this, out temp, out Point fallback))
                    CurrentLocation = fallback;
                else
                {
                    SetBind();
                    temp = Envir.GetMap(BindMapIndex);
                    if (temp == null || !temp.ValidPoint(BindLocation))
                    {
                        StartGameFailed();
                        return;
                    }
                    CurrentLocation = BindLocation;
                }
                CurrentMapIndex = temp.Info.Index;
            }
            if (!MapParameters.CanEnter(this, temp, returning: true, hint: false) || MapParameters.Expired(this, temp))
            {
                if (!MapParameters.FindExit(this, temp, out temp, out Point exit))
                {
                    StartGameFailed();
                    return;
                }
                CurrentLocation = exit;
            }

            ReturnEquipmentWithOtherBinding();
            ClearStrayWeddingMark();
            CurrentMapIndex = temp.Info.Index;
            temp.AddObject(this);
            CurrentMap = temp;
            Envir.Players.Add(this);
            PKPointTime = Envir.Time + PKRules.DecayIntervalMs; // 小退不能提前减 PK 值

            StartGameSuccess();
            OnParameterMapEnter(charge: false);

            if (!IsGM && CurrentMap?.Info?.RequiredGroup == true)
            {
                int required = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;

                if (have < required)
                {
                    ForceLeaveGroupRequiredMap();
                }
            }

            //Call Login NPC
            if (!CrossSiege.IsCenter)
            {
                CallDefaultNPC(DefaultNPCType.Login);
                Envir.QuestMissionNPC.ScheduleQuestMissionLogin(this);
            }

            //Call Daily NPC
            if (DailyDue() && !CrossSiege.IsCenter)
            {
                CallDefaultNPC(DefaultNPCType.Daily);
            }
        }
        private void StartGameSuccess()
        {
            Connection.Stage = GameStage.Game;

            Enqueue(new S.StartGame { Result = 4, Resolution = Settings.AllowedResolution, RequestScriptViewport = true });
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.Welcome), GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameName)), ChatType.Hint);
            MergeNames.Notice(this);

            for (int i = 0; i < Info.Magics.Count; i++)
            {
                var magic = Info.Magics[i];
                magic.CastTime += Envir.Time;

                if (magic.CastTime + magic.GetDelay() < Envir.Time)
                {
                    magic.CastTime = int.MinValue;
                }
            }

            if (Info.GuildIndex != -1)
            {
                if (MyGuild == null)
                {
                    Info.GuildIndex = -1;
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RemoveGuild), ChatType.System);
                }
                else
                {
                    MyGuildRank = MergeNames.FindGuildRank(MyGuild, Info); //按编号找，名字对不上就改过来（claude/gom-cmd5-life）
                    if (MyGuildRank == null)
                    {
                        MyGuild = null;
                        Info.GuildIndex = -1;
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RemoveGuild), ChatType.System);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(Settings.Notice.Message) && Settings.Notice.LastUpdate > Info.LastLogoutDate)
            {
                Enqueue(new S.UpdateNotice { Notice = Settings.Notice });
            }

            SetLevelEffects();

            GetItemInfo(Connection);
            GetMapInfo(Connection);
            GetUserInfo(Connection);
            ChatColours.Send(this);
            StatusControlRules.Send(this);
            SendUserExtraInfo(false); //转生/称号/时装/翅膀
            PlayerAttrSystem.OnLogin(this); //人物属性和自定义BUFF（claude/player-attr-buff）
            GomAdminRates.OnLogin(this); //倍率：接着计时（claude/gom-admin-rates）

            Spawned();
            safeZoneTriggersReady = true;

            GetQuestInfo();
            GetRecipeInfo();

            GetCompletedQuests();

            GetMail();
            GetFriends();
            GetRelationship();

            if (Info.Mentor != 0 && Info.MentorDate.AddDays(Settings.MentorLength) < Envir.Now)
            {
                MentorBreak();
            }
            else
            {
                GetMentor();
            }

            CheckConquest();

            GetGameShop();

            for (int i = 0; i < CurrentQuests.Count; i++)
            {
                var quest = CurrentQuests[i];
                quest.Init(this);
                SendUpdateQuest(quest, QuestState.Add);
            }

            SendBaseStats();
            GetObjectsPassive();
            Enqueue(new S.TimeOfDay { Lights = Envir.Lights });
            Enqueue(new S.ChangeAMode { Mode = AMode });
            Enqueue(new S.ChangePMode { Mode = PMode });
            Enqueue(new S.SwitchGroup { AllowGroup = AllowGroup });

            Enqueue(new S.DefaultNPC { ObjectID = Envir.DefaultNPC.LoadedObjectID });

            Enqueue(new S.GuildBuffList() { GuildBuffs = Settings.Guild_BuffList });
            RequestedGuildBuffInfo = true;

            if (Info.Thrusting) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.Thrusting, CanUse = true });
            if (Info.HalfMoon) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.HalfMoon, CanUse = true });
            if (Info.CrossHalfMoon) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.CrossHalfMoon, CanUse = true });
            if (Info.DoubleSlash) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.DoubleSlash, CanUse = true });

            // --- Re-spawn saved pets ---
            for (int i = 0; i < Info.Pets.Count; i++)
            {
                MonsterObject monster;

                PetInfo info = Info.Pets[i];

                var monsterInfo = Envir.GetMonsterInfo(info.MonsterIndex);
                if (monsterInfo == null) continue;

                monster = MonsterObject.GetMonster(monsterInfo);
                if (monster == null) continue;

                monster.PetLevel = info.Level;
                monster.MaxPetLevel = info.MaxPetLevel;
                monster.PetExperience = info.Experience;
                monster.Master = this;

                switch (Settings.PetSave)
                {
                    case true when Settings.PetSave is true:
                        if (MatchesSavedSummon(monster.Info, Settings.CloneName))
                        {
                            monster.ActionTime = Envir.Time + 1000;
                            monster.RefreshNameColour(false);
                        }
                        break;

                    case false when Settings.PetSave is false:
                        switch (Class)
                        {
                            case (MirClass.Wizard):
                                if (MatchesSavedSummon(monster.Info, Settings.CloneName))
                                {
                                    monster.ActionTime = Envir.Time + 1000;
                                    monster.RefreshNameColour(false);
                                }
                                else
                                {
                                    //存档里没有剩余时间，重开以后按刚收服重新计时
                                    monster.TameTime = info.TameTime < 0 ? 0 : Envir.Time + (info.TameTime == 0 ? Settings.Minute * 60 : info.TameTime);
                                }
                                break;
                        }
                        break;
                }

                // [grimchamp] leave refresh here incase future code sets levels or stats in above switch
                monster.RefreshAll();

                Pets.Add(monster);

                if (!monster.Spawn(CurrentMap, Back))
                {
                    monster.Spawn(CurrentMap, CurrentLocation);
                }

                monster.SetHP(info.HP);
            }

            Info.Pets.Clear();

            // Restore buffs
            for (int i = 0; i < Buffs.Count; i++)
            {
                var buff = Buffs[i];
                buff.LastTime = Envir.Time;
                buff.ObjectID = ObjectID;

                AddBuff(buff.Type, null, (int)buff.ExpireTime, buff.Stats, true, true, buff.Values);
                if (buff.Type == BuffType.SwiftFeet) ActiveSwiftFeet = true;
            }

            // 先发出角色资料并为已有状态绑定本次的对象编号，再同步测试模式。
            if (Settings.TestServer && !CrossSiege.IsCenter)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameIsTestMode), ChatType.Hint);
                Chat("@GAMEMASTER");
            }

            // Restore poisons
            for (int i = 0; i < PoisonList.Count; i++)
            {
                var poison = PoisonList[i];
                poison.TickTime = Envir.Time;
            }

            if (MyGuild != null)
            {
                MyGuild.PlayerLogged(this, true);
                if (MyGuild.BuffList.Count > 0)
                {
                    Enqueue(new S.GuildBuffList() { ActiveBuffs = MyGuild.BuffList });
                }
            }

            if (HasHero && Info.HeroSpawned)
                SummonHero();

            // **** NEW: apply map entry rules on login (NoPets/NoGroup/NoHero + MapEnter + party UI) ****
            // This ensures pets unfreeze if the current map allows pets, disbands on NoGroup, and despawns hero on NoHero.
            ApplyMapEntryRules(true);
            ClassicGomOffline.Claim(this); //OFFLINEPLAY：客户端收到人物资料以后才能给经验（claude/gom-cmd5-life）

            if (InSafeZone && Info.LastLogoutDate > DateTime.MinValue)
            {
                double totalMinutes = (Envir.Now - Info.LastLogoutDate).TotalMinutes;
                _restedCounter = (int)(totalMinutes * 60);
            }

            if (Info.Mail.Count > Settings.MailCapacity)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MailOverflowing), ChatType.System);
            }

            Report.Connected(Connection.IPAddress);

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasConnected), Info.Name));

            if (IsGM)
            {
                UpdateGMBuff();
            }
            else
            {
                LastRankUpdate = Envir.Time;
                Envir.CheckRankUpdate(Info);
                int slot = (int)Class + 1;
                if (registeredRankSlot == 0 && slot > 0 && slot < Envir.OnlineRankingCount.Length)
                {
                    Envir.OnlineRankingCount[0]++;
                    Envir.OnlineRankingCount[slot]++;
                    registeredRankSlot = slot;
                }
            }
        }

        private void StartGameFailed()
        {
            Enqueue(new S.StartGame { Result = 3 });
            CleanUp();
        }
        public void GiveRestedBonus(int count)
        {
            if (count > 0)
            {
                long existingTime = 0;

                if (HasBuff(BuffType.Rested, out Buff rested))
                {
                    existingTime = rested.ExpireTime;
                }

                int duration = (int)Math.Min(int.MaxValue, ((Settings.RestedBuffLength * Settings.Minute) * count) + existingTime);
                int maxDuration = (Settings.RestedBuffLength * Settings.Minute) * Settings.RestedMaxBonus;

                if (duration > maxDuration) duration = maxDuration;

                AddBuff(BuffType.Rested, this, duration, new Stats { [Stat.ExpRatePercent] = Settings.RestedExpBonus });

                _restedCounter = 0;
            }
        }
        public override void Revive(int hp, bool effect)
        {
            if (!Dead) return;

            ScriptTriggers.BeforePersonRevive(this, "原地复活");
            base.Revive(hp, effect);

            GetObjects();

            Fishing = false;
            Enqueue(GetFishInfo());
            GroupMemberMapNameChanged();
            GetPlayerLocation();
            ScriptTriggers.OnRevival(this, "原地复活"); //复活触发 [@Revival]（claude/gom-file-triggers）
        }
        public void TownRevive()
        {
            if (!Dead) return;

            Map temp = DungeonSystem.TownDestination(this, out Point bindLocation);

            if (PKRules.IsRed(Info.PKPoints) && PKRules.ReviveToJail) //红名PK规则：[Jail]
            {
                if (PKRules.GetJail(out Map jailMap, out Point jailLocation))
                {
                    temp = jailMap;
                    bindLocation = jailLocation;
                }
            }

            bool emergency = temp == null || !temp.ValidPoint(bindLocation);
            if (emergency && !WorldCoordinateRules.TryEmergency(this, out temp, out bindLocation)) return;
            bool mapChanged = CurrentMap != temp;
            if (mapChanged && !MapParameters.CanEnter(this, temp)) return;

            ScriptTriggers.BeforePersonRevive(this, "回城复活");
            if (mapChanged && !MapParameters.CanEnter(this, temp)) return; //触发页里可能花掉了门票钱
            Map previous = CurrentMap;
            Point previousLocation = CurrentLocation;

            CancelTradeAndRental();
            Dead = false;
            SetHP(Stats[Stat.HP]);
            SetMP(Stats[Stat.MP]);
            RefreshStats();

            CurrentMap.RemoveObject(this);
            Broadcast(new S.ObjectRemove { ObjectID = ObjectID });

            CurrentMap = temp;
            CurrentLocation = bindLocation;
            ScriptTriggers.PersonLeftMap(this, previous, previousLocation);

            CurrentMap.AddObject(this);

            Enqueue(new S.MapChanged
            {
                MapIndex = CurrentMap.Info.Index,
                FileName = CurrentMap.Info.FileName,
                Title = CurrentMap.Info.GameTitle,
                Weather = CurrentMap.CurrentWeather,
                MiniMap = CurrentMap.Info.MiniMap,
                BigMap = CurrentMap.Info.BigMap,
                Lights = WeatherCycle.Current.MapLight(CurrentMap.Info.Light),
                Location = CurrentLocation,
                Direction = Direction,
                MapDarkLight = CurrentMap.Info.MapDarkLight,
                Music = CurrentMap.Info.Music
            });

            GetObjects();
            if (mapChanged) OnParameterMapEnter();
            Enqueue(new S.Revived());
            Broadcast(new S.ObjectRevived { ObjectID = ObjectID, Effect = true });

            InSafeZone = !emergency || CurrentMap.GetSafeZone(CurrentLocation) != null;
            Fishing = false;
            Enqueue(GetFishInfo());
            GroupMemberMapNameChanged();
            GetPlayerLocation();
            CheckConquest(); // 死在战区里，回城以后不再算战区
            ScriptTriggers.OnRevival(this, "回城复活"); //复活触发 [@Revival]（claude/gom-file-triggers）
        }
        internal bool RequestEtTeleport(Map destination, Point? location, string source, bool ring = false,
            Func<bool> stillEligible = null)
        {
            if (destination == null) return false;
            if (!location.HasValue)
            {
                if (destination.Cells == null || destination.WalkableCells.Count == 0) return false;
                location = destination.WalkableCells[Envir.Random.Next(destination.WalkableCells.Count)];
            }
            return ScriptTriggers.BeforeEtTeleport(this, destination, location.Value, source, ring) &&
                (stillEligible == null || stillEligible()) && Teleport(destination, location.Value);
        }

        public override bool Teleport(Map temp, Point location, bool effects = true, byte effectnumber = 0)
        {
            if (temp == null) return false;

            Map oldMap = CurrentMap;
            Point oldLocation = CurrentLocation;
            bool mapChanged = temp != oldMap;
            if (mapChanged && !MapParameters.CanEnter(this, temp)) return false;

            // RequiredGroup PRE-GATE (deny before leaving source) ---
            if (temp.Info.RequiredGroup && !IsGM)
            {
                int required = Math.Max(2, temp.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;
                if (have < required)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MapGroupRequirement, required), ChatType.System);
                    return false;
                }
            }

            if (!base.Teleport(temp, location, effects)) return false;
            ScriptTriggers.PersonLeftMap(this, oldMap, oldLocation);

            if (mapChanged) ClearMapScriptNotices(oldMap);

            if (!temp.Info.RequiredGroup)
            {
                LastValidMap = temp;
                LastValidLocation = location;
            }

            CancelTradeAndRental();

            GetObjectsPassive();
            CheckConquest();

            Fishing = false;
            Enqueue(GetFishInfo());

            if (mapChanged)
            {
                OnParameterMapEnter();
                ApplyMapEntryRules(mapChanged);
            }

            GetPlayerLocation();


            if (MapHasGroupRequirement(CurrentMap) && !IsValidForGroupRequiredMap())
            {
                ForceLeaveGroupRequiredMap();
            }

            return true;
        }
        // Run after a successful map change (movement or teleport)
        private void ApplyMapEntryRules(bool mapChanged)
        {
            if (!mapChanged) return;

            // MapEnter NPC hook
            CallDefaultNPC(DefaultNPCType.MapEnter, CurrentMap.Info.FileName);

            // NoGroup: solo-only maps
            if (CurrentMap.Info.NoGroup && GroupMembers != null)
            {
                DisbandGroup(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupingDisabledOnMap));
            }

            // NoPets: freeze combat pets while allowing pickup creatures to keep working
            if (CurrentMap.Info.NoPets)
            {
                bool waitingPetFound = false;

                foreach (var pet in Pets)
                {
                    if (!PetAffectedByNoPetRule(pet)) continue;

                    pet.Target = null;
                    pet.Frozen = true;
                    pet.PMode = PetMode.None;

                    // small visual nudge
                    pet.Broadcast(new S.ObjectTurn { Direction = pet.Direction, Location = pet.CurrentLocation });
                    // 独立副本和镜像关闭时会收回宝宝，由清场处提示，不能先说会在原地等。
                    waitingPetFound |= pet.CurrentMap?.DungeonInstance != true;
                }

                if (waitingPetFound)
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetsNotAllowedOnMap), ChatType.System);
            }

            else
            {
                foreach (var pet in Pets)
                {
                    if (!PetAffectedByNoPetRule(pet)) continue;

                    pet.Frozen = false;
                    pet.PMode = PetMode.Both;
                    pet.BroadcastInfo();
                }
            }

            // NoIntelligentCreatures: unsummon pickup pets
            if (CurrentMap.Info.NoIntelligentCreatures && CreatureSummoned && SummonedCreatureType != IntelligentCreatureType.None)
            {
                IntelligentCreatureType dismissedType = SummonedCreatureType;
                UnSummonIntelligentCreature(dismissedType);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IntelligentCreaturesNotAllowedOnMap), ChatType.System);
            }

            // NoHero: despawn on entry
            if (CurrentMap.Info.NoHero && Hero != null)
            {
                DespawnHero();
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroesNotAllowedOnMap), ChatType.System);

                if (Hero != null && Envir.Heroes.Contains(Hero))
                    Envir.Heroes.Remove(Hero);
            }

            // Party UI refresh
            GroupMemberMapNameChanged();
        }

        private static bool PetAffectedByNoPetRule(MonsterObject pet)
        {
            return pet != null && !pet.Dead && !pet.IgnoresNoPetRestriction;
        }

        static readonly ServerPacketIds[] BroadcastObservePackets = new ServerPacketIds[]
        {
            ServerPacketIds.ObjectTurn,
            ServerPacketIds.ObjectWalk,
            ServerPacketIds.ObjectRun,
            ServerPacketIds.ObjectAttack,
            ServerPacketIds.ObjectRangeAttack,
            ServerPacketIds.ObjectMagic,
            ServerPacketIds.ObjectHarvest
        };

        public override void Broadcast(Packet p)
        {
            if (p == null || CurrentMap == null) return;

            base.Broadcast(p);

            if (Array.Exists(BroadcastObservePackets, x => x == (ServerPacketIds)p.Index))
            {
                foreach (MirConnection c in Connection.Observers)
                    c.Enqueue(p);
            }
        }

        public void AddObserver(MirConnection observer)
        {
            if (observer == Connection) return;

            Connection.AddObserver(observer);
            GetItemInfo(observer);
            GetMapInfo(observer);
            GetUserInfo(observer);
            GetObjectsPassive(observer);

            if (Info.Thrusting) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.Thrusting, CanUse = true }, observer);
            if (Info.HalfMoon) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.HalfMoon, CanUse = true }, observer);
            if (Info.CrossHalfMoon) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.CrossHalfMoon, CanUse = true }, observer);
            if (Info.DoubleSlash) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.DoubleSlash, CanUse = true }, observer);
            if (Slaying) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.Slaying, CanUse = true }, observer);
            if (FlamingSword) Enqueue(new S.SpellToggle { ObjectID = ObjectID, Spell = Spell.FlamingSword, CanUse = true }, observer);

            if (observer.Player != null)
                observer.Player.StopGame(24);
        }

        protected virtual void GetItemInfo(MirConnection c)
        {
            UserItem item;
            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                item = Info.Inventory[i];
                if (item == null) continue;

                c.CheckItem(item);
            }

            for (int i = 0; i < Info.Equipment.Length; i++)
            {
                item = Info.Equipment[i];

                if (item == null) continue;

                c.CheckItem(item);
            }

            for (int i = 0; i < Info.QuestInventory.Length; i++)
            {
                item = Info.QuestInventory[i];

                if (item == null) continue;
                c.CheckItem(item);
            }
        }
        public void GetUserInfo(MirConnection c)//was private luke
        {
            string guildname = MyGuild != null ? MyGuild.Name : "";
            string guildrank = MyGuild != null ? MyGuildRank.Name : "";
            S.UserInformation packet = new S.UserInformation
            {
                ObjectID = ObjectID,
                RealId = (uint)Info.Index,
                Name = Name,
                GuildName = guildname,
                GuildRank = guildrank,
                NameColour = GetNameColour(this),
                Class = Class,
                Gender = Gender,
                Level = Level,
                Location = CurrentLocation,
                Direction = Direction,
                Hair = Hair,
                HP = HP,
                MP = MP,

                Experience = Experience,
                MaxExperience = MaxExperience,

                LevelEffects = LevelEffects,

                HasHero = HasHero,
                HeroBehaviour = Info.HeroBehaviour,

                Inventory = new UserItem[Info.Inventory.Length],
                Equipment = new UserItem[Info.Equipment.Length],
                QuestInventory = new UserItem[Info.QuestInventory.Length],
                Gold = Account.Gold,
                Credit = Account.Credit,
                HasExpandedStorage = Account.ExpandedStorageExpiryDate > Envir.Now ? true : false,
                HasStoragePassword = Account.HasStoragePassword,
                RequireStoragePassword = Settings.RequireStoragePassword,
                StoragePasswordLastSet = Account.StoragePasswordLastSet,
                ExpandedStorageExpiryTime = Account.ExpandedStorageExpiryDate,
                AllowObserve = AllowObserve,
                Observer = c != Connection,
                GlobalFastRun = GlobalFastRun,
            };

            //Copy this method to prevent modification before sending packet information.
            for (int i = 0; i < Info.Magics.Count; i++)
                packet.Magics.Add(Info.Magics[i].CreateClientMagic());

            Info.Inventory.CopyTo(packet.Inventory, 0);
            Info.Equipment.CopyTo(packet.Equipment, 0);
            Info.QuestInventory.CopyTo(packet.QuestInventory, 0);

            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                packet.IntelligentCreatures.Add(Info.IntelligentCreatures[i].CreateClientIntelligentCreature());
            }

            packet.SummonedCreatureType = SummonedCreatureType;
            packet.CreatureSummoned = CreatureSummoned;

            Enqueue(packet, c);
            if (_rankTemplate != null) Enqueue(GetExtraUpdate(), c);
            if (c == Connection) SendCustomEquipmentStats(true);
        }
        private void GetMapInfo(MirConnection c)
        {
            Enqueue(new S.MapInformation
            {
                MapIndex = CurrentMap.Info.Index,
                FileName = CurrentMap.Info.FileName,
                Title = CurrentMap.Info.GameTitle,
                MiniMap = CurrentMap.Info.MiniMap,
                Lights = WeatherCycle.Current.MapLight(CurrentMap.Info.Light),
                BigMap = CurrentMap.Info.BigMap,
                WeatherParticles = CurrentMap.CurrentWeather,
                Lightning = CurrentMap.Info.Lightning,
                Fire = CurrentMap.Info.Fire,
                MapDarkLight = CurrentMap.Info.MapDarkLight,
                Music = CurrentMap.Info.Music,
            }, c);
        }
        private void GetQuestInfo()
        {
            for (int i = 0; i < Envir.QuestInfoList.Count; i++)
            {
                CheckQuestInfo(Envir.QuestInfoList[i]);
            }
        }
        private void GetRecipeInfo()
        {
            for (int i = 0; i < Envir.RecipeInfoList.Count; i++)
            {
                CheckRecipeInfo(Envir.RecipeInfoList[i]);
            }
        }
        private void GetObjects()
        {
            for (int y = CurrentLocation.Y - Globals.DataRange; y <= CurrentLocation.Y + Globals.DataRange; y++)
            {
                if (y < 0) continue;
                if (y >= CurrentMap.Height) break;

                for (int x = CurrentLocation.X - Globals.DataRange; x <= CurrentLocation.X + Globals.DataRange; x++)
                {
                    if (x < 0) continue;
                    if (x >= CurrentMap.Width) break;
                    if (x < 0 || x >= CurrentMap.Width) continue;

                    Cell cell = CurrentMap.GetCell(x, y);

                    if (!cell.Valid || cell.Objects == null) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];

                        //if (ob.Race == ObjectType.Player && ob.Observer) continue;

                        ob.Add(this);
                    }
                }
            }
        }
        private void GetObjectsPassive(MirConnection c = null)
        {
            if (_headIcons != null) Enqueue(CurrentHeadIcons(), c);
            for (int y = CurrentLocation.Y - Globals.DataRange; y <= CurrentLocation.Y + Globals.DataRange; y++)
            {
                if (y < 0) continue;
                if (y >= CurrentMap.Height) break;

                for (int x = CurrentLocation.X - Globals.DataRange; x <= CurrentLocation.X + Globals.DataRange; x++)
                {
                    if (x < 0) continue;
                    if (x >= CurrentMap.Width) break;
                    if (x < 0 || x >= CurrentMap.Width) continue;

                    Cell cell = CurrentMap.GetCell(x, y);

                    if (!cell.Valid || cell.Objects == null) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];
                        if (ob == this) continue;

                        if (ob.Race == ObjectType.Player)
                        {
                            PlayerObject Player = (PlayerObject)ob;
                            Enqueue(Player.GetInfoEx(this), c);
                        }
                        else if (ob.Race == ObjectType.Spell)
                        {
                            SpellObject obSpell = (SpellObject)ob;

                            if ((obSpell.Spell != Spell.ExplosiveTrap) || (obSpell.Caster != null && obSpell.Caster.Node != null && IsFriendlyTarget(obSpell.Caster)))
                                Enqueue(ob.GetInfo(), c);
                        }
                        else if (ob.Race == ObjectType.Merchant)
                        {
                            NPCObject NPC = (NPCObject)ob;

                            NPC.CheckVisible(this);

                            if (NPC.VisibleLog[Info.Index] && NPC.Visible) Enqueue(ob.GetInfo(), c);
                        }
                        else
                        {
                            Enqueue(ob.GetInfo(), c);
                        }

                        if (ob.Race == ObjectType.Player || ob.Race == ObjectType.Monster || ob.Race == ObjectType.Hero)
                        {
                            ob.SendHealth(this);
                        }
                    }
                }
            }
        }
        public override void RefreshGuildBuffs()
        {
            if (MyGuild == null) return;
            if (MyGuild.BuffList.Count == 0) return;

            for (int i = 0; i < MyGuild.BuffList.Count; i++)
            {
                GuildBuff buff = MyGuild.BuffList[i];
                if ((buff.Info == null) || (!buff.Active)) continue;

                Stats.Add(buff.Info.Stats);
            }
        }

        public override void RefreshNameColour()
        {
            var prevColor = NameColour;
            NameColour = GetNameColour(this);

            if (prevColor == NameColour) return;

            Enqueue(new S.ColourChanged { NameColour = NameColour });
            BroadcastColourChange();
        }

        public override Color GetNameColour(HumanObject human)
        {
            if (human == null) return NameColour;

            if (human is PlayerObject player)
            {
                if (PKRules.IsRed(player.PKPoints))
                    return Color.Red;

                if (Envir.Time < player.BrownTime)
                    return Color.SaddleBrown;

                if (player.WarZone)
                {
                    if (player.MyGuild == null)
                        return Color.Green;

                    if (player.MyGuild == MyGuild)
                        return Color.Green;
                    else
                        return Color.Orange;
                }

                if (MyGuild != null)
                {
                    if (MyGuild.IsAtWar())
                    {
                        if (player.MyGuild != null)
                        {
                            if (player.MyGuild == MyGuild)
                                return Color.Blue;
                            if (MyGuild.IsEnemy(player.MyGuild))
                                return Color.Orange;
                        }
                    }
                }

                if (PKRules.IsYellow(player.PKPoints))
                    return Color.Yellow;
            }

            return human is PlayerObject owner && !owner.GomNameColour.IsEmpty ? owner.GomNameColour : Color.White;
        }
        private long _commandWindow;
        private int _commandCount;
        // 按钮和功能命令不算说话，只防连点：一秒最多二十条
        private static long RemainingSeconds(long milliseconds) =>
            milliseconds <= 0 ? 0 : 1 + (milliseconds - 1) / Settings.Second;

        private bool CanUseCommandNow()
        {
            if (Envir.Time >= _commandWindow)
            {
                _commandWindow = Envir.Time + 1000;
                _commandCount = 0;
            }
            if (++_commandCount <= 20 || IsGM) return true;
            if (_commandCount == 21) ReceiveChat("点得太快了，等一秒再试。", ChatType.System);
            return false;
        }

        // 禁言期间不能用文字：聊天、行会公告、带字的信
        private bool TextBanned()
        {
            DateTime expiry = ChatBanStore.GetExpiry(Info.Index);
            return expiry > DateTime.UtcNow && !CanSendChatNow();
        }

        private bool CanSendChatNow()
        {
            DateTime banExpiry = ChatBanStore.GetExpiry(Info.Index);
            if (banExpiry != default)
            {
                DateTime now = DateTime.UtcNow;
                if (banExpiry > now)
                {
                    TimeSpan chatBanRemaining = banExpiry - now;

                    if (chatBanRemaining.Days > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByDay), chatBanRemaining.Days, chatBanRemaining.Hours, chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else if (chatBanRemaining.Hours > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByHour), chatBanRemaining.Hours, chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else if (chatBanRemaining.Minutes > 0)
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeByMinutes), chatBanRemaining.Minutes, chatBanRemaining.Seconds), ChatType.System);
                    else
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ChatBanRemainingTimeBySecond), chatBanRemaining.Seconds), ChatType.System);
                    return false;
                }

                ChatBanStore.ForgetExpired(Info.Index, banExpiry);
            }
            else
            {
                if (ChatTime > Envir.Time)
                {
                    if (ChatTick >= 5 & !IsGM)
                    {
                        ChatBanStore.SetFloodBan(Info.Index);
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ChatBanDuration5Minutes), ChatType.System);
                        return false;
                    }

                    ChatTick++;
                }
                else
                    ChatTick = 0;

                ChatTime = Envir.Time + 2000;
            }
            return true;
        }

        public void Chat(string message, List<ChatItem> linkedItems = null)
        {
            if (GMLogin)
            {
                // 确认输入只交给当前会话，不能再作为聊天或其他指令处理。
                GMLogin = false;
                string configured = Settings.GMPassword;
                if (CrossSiege.IsCenter || !Settings.CanUseGmLogin(configured))
                {
                    ReceiveChat("本区已禁用 GM 口令登录。", ChatType.System);
                    return;
                }
                if (string.Equals(message, configured, StringComparison.Ordinal))
                {
                    IsGM = true;
                    UpdateGMBuff();
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserIsNowGM), Name));
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouHaveBeenMadeGM), ChatType.System);
                    Envir.RemoveRank(Info);//remove gm chars from ranking to avoid causing bugs in rank list
                    UnregisterOnlineRank(); //在线人数跟着名单一起减
                }
                else
                {
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AttemptedGmLogin), Name));
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LoginPasswordInvalid), ChatType.System);
                }
                return;
            }

            if (string.IsNullOrEmpty(message)) return;
            if (CrossSiege.HandleCommand(this, message)) return;
            if (CrossSiege.IsCenter) return;
            if (message[0] != '@' && ScriptForbids(ScriptBan.Chat)) return;
            MessageQueue.EnqueueChat(string.Format("{0}: {1}", Name, message));

            bool button = message[0] == '@' && !message.StartsWith("@!", StringComparison.Ordinal);
            if (button ? !CanUseCommandNow() : !CanSendChatNow()) return;

            string[] parts;

            message = message.Replace("$pos", Functions.PointToString(CurrentLocation));
            if (!message.StartsWith("@", StringComparison.Ordinal) && !ScriptTriggers.BeforePlayerChat(this, message)) return;


            Packet p;
            if (message.StartsWith("/"))
            {
                //Private Message
                message = message.Remove(0, 1);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                PlayerObject player = Envir.GetPlayer(parts[0]);

                if (player == null)
                {
                    IntelligentCreatureObject creature = GetCreatureByName(parts[0]);
                    if (creature != null)
                    {
                        creature.ReceiveChat(message.Remove(0, parts[0].Length), ChatType.WhisperIn);
                        return;
                    }
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFind), parts[0]), ChatType.System);
                    return;
                }

                if (player.Info.Friends.Any(e => e.Info == Info && e.Blocked))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerNotAcceptingMessages), ChatType.System);
                    return;
                }

                if (Info.Friends.Any(e => e.Info == player.Info && e.Blocked))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMessageBlacklistedPlayer), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                var style = IsGM ? ChatColours.GmWhisper : null;
                Enqueue(ChatColours.Message(style, "/" + message, ChatType.WhisperOut));
                var level = Settings.ShowWhisperLevel ? $" [{Level}{Settings.WhisperLevelSuffix}]" : "";
                player.Enqueue(ChatColours.Message(style, $"{Name}=>{level}{message.Remove(0, parts[0].Length)}", ChatType.WhisperIn));
                ForwardGmWhisper(player, message.Substring(parts[0].Length).TrimStart());
            }
            else if (message.StartsWith("!!"))
            {
                if (GroupMembers == null) return;
                //Group
                message = String.Format("{0}:{1}", Name, " " + message.Remove(0, 2));

                message = ProcessChatItems(message, GroupMembers, linkedItems);

                p = new S.ObjectChat { ObjectID = ObjectID, Text = message, Type = ChatType.Group };

                for (int i = 0; i < GroupMembers.Count; i++)
                    GroupMembers[i].Enqueue(p);
            }
            else if (message.StartsWith("!~"))
            {
                if (MyGuild == null) return;

                //Guild
                message = message.Remove(0, 2);

                message = ProcessChatItems(message, MyGuild.GetOnlinePlayers(), linkedItems);

                MyGuild.SendMessage(String.Format("{0}: {1}", Name, message));

            }
            else if (message.StartsWith("!#"))
            {
                //Mentor Message
                message = message.Remove(0, 2);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                if (Info.Mentor == 0) return;

                CharacterInfo Mentor = Envir.Partner(Info, mentor: true);
                if (Mentor == null) return;
                PlayerObject player = Envir.GetPlayer(Mentor.Name);

                if (player == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetIsNotOnline), Mentor.Name), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Mentor);
                player.ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Mentor);
            }
            else if (message.StartsWith("!"))
            {
                //Shout
                if (Envir.Time < ShoutTime)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotShoutForSeconds), Math.Ceiling((ShoutTime - Envir.Time) / 1000D)), ChatType.System);
                    return;
                }
                if (Level < Settings.MinimumShoutLevel && !HasMapShout && !HasServerShout)
                {
                    string requirement = Settings.MinimumShoutLevel == 8
                        ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RequiredLevel8ForShout)
                        : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RequiredLevelForShout, Settings.MinimumShoutLevel);
                    ReceiveChat(requirement, ChatType.System);
                    return;
                }

                ShoutTime = Envir.Time + 10000;
                message = String.Format("(!){0}:{1}", Name, message.Remove(0, 1));

                if (HasMapShout)
                {
                    message = ProcessChatItems(message, CurrentMap.Players, linkedItems);

                    p = ChatColours.Message(ChatColours.MapHorn, message, ChatType.Shout2);
                    HasMapShout = false;

                    for (int i = 0; i < CurrentMap.Players.Count; i++)
                    {
                        CurrentMap.Players[i].Enqueue(p);
                    }
                    return;
                }
                else if (HasServerShout)
                {
                    message = ProcessChatItems(message, Envir.Players, linkedItems);

                    p = ChatColours.Message(ChatColours.ServerHorn, message, ChatType.Shout3);
                    HasServerShout = false;

                    for (int i = 0; i < Envir.Players.Count; i++)
                    {
                        Envir.Players[i].Enqueue(p);
                    }
                    return;
                }
                else
                {
                    List<PlayerObject> playersInRange = new List<PlayerObject>();

                    for (int i = 0; i < CurrentMap.Players.Count; i++)
                    {
                        if (!Functions.InRange(CurrentLocation, CurrentMap.Players[i].CurrentLocation, Globals.DataRange * 2)) continue;

                        playersInRange.Add(CurrentMap.Players[i]);
                    }

                    message = ProcessChatItems(message, playersInRange, linkedItems);

                    p = new S.Chat { Message = " " + message, Type = ChatType.Shout };

                    for (int i = 0; i < playersInRange.Count; i++)
                    {
                        playersInRange[i].Enqueue(p);
                    }

                }

            }
            else if (message.StartsWith(":)"))
            {
                //Relationship Message
                message = message.Remove(0, 2);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;

                if (Info.Married == 0) return;

                CharacterInfo Lover = Envir.Partner(Info, mentor: false);
                if (Lover == null) return;
                PlayerObject player = Envir.GetPlayer(Lover.Name);

                if (player == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetIsNotOnline), Lover.Name), ChatType.System);
                    return;
                }

                message = ProcessChatItems(message, new List<PlayerObject> { player }, linkedItems);

                ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Relationship);
                player.ReceiveChat(string.Format("{0}: {1}", Name, message), ChatType.Relationship);
            }
            else if (message.StartsWith("@!"))
            {
                if (GmCommandConfig.Resolve(this, "!", out string command) && command == "ANNOUNCE")
                    SendGmAnnouncement(message.Substring(2), linkedItems);
            }
            else if (message.StartsWith("@"))
            {

                //Command
                message = message.Remove(0, 1);
                parts = message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0) return;
                if (!CrossSiege.IsCenter && Envir.QuestMissionNPC.TryOpenQuestMission(this, parts)) return;

                string requestedCommand = parts[0];
                if (!GmCommandConfig.Resolve(this, requestedCommand, out parts[0]) ||
                    !GmCommandConfig.ResolvePlayer(this, parts[0], out parts[0])) return;

                if (parts[0] == "国家聊天")
                {
                    if (!CanSendChatNow()) return;
                    SendNationChat(string.Join(' ', parts.Skip(1)), linkedItems);
                    return;
                }

                if (parts[0] is "MERGERENAME" or "MERGEGUILDRENAME")
                {
                    if (parts.Length == 3)
                        MergeNames.Rename(this, parts[0] == "MERGEGUILDRENAME", parts[2], parts[1]);
                    else
                        ReceiveChat($"用法：@{parts[0]} 原名 新名", ChatType.System);
                    return;
                }

                //转生 / 称号 / 时装 / 翅膀 命令（见 PlayerObject.RebirthTitle.cs）
                if (ProcessExtraCommand(parts)) return;

                //全部位强化命令：@强化 / GM @设强化 / GM @重载强化（见 StrengthenSystem.cs）
                if (StrengthenSystem.ProcessCommand(this, parts)) return;
                if (DungeonSystem.ProcessCommand(this, parts)) return; //副本计时结算（feature-dungeon）

                //红名PK规则命令：GM @重载PK、@PK值（见 PKRules.cs）
                if (PKRules.ProcessCommand(this, parts)) return;
                //战斗力命令：@战力 / GM @战力 角色名 / GM @重载战力（见 CombatPowerSystem.cs）
                if (CombatPowerSystem.ProcessCommand(this, parts)) return;
                //新属性命令：@新属性 / GM @设属性 @属性buff @重载属性（见 NewStatSystem.cs）
                if (NewStatSystem.ProcessCommand(this, parts)) return;
                //装备栏扩展命令：GM @重载装备栏（见 ExtraEquipConfig.cs）
                if (ExtraEquipConfig.ProcessCommand(this, parts)) return;
                if (ProcessCurrencyCommand(parts)) return;
                if (ProcessPersonalStall(parts)) return;
                //背包专属格命令：GM @重载专属栏（见 BagSlotConfig.cs，claude/bag-side-slots）
                if (BagSlotConfig.ProcessCommand(this, parts)) return;
                //物品框命令：GM @重载物品框、@看附加 位置（见 ItemBoxSystem.cs）
                if (ItemBoxSystem.ProcessCommand(this, parts)) return;
                if (PlayerAttrSystem.ProcessCommand(this, parts)) return; //人物属性和自定义BUFF（claude/player-attr-buff）
                if (CustomEquipmentSets.ProcessCommand(this, parts)) return; //GM @重载套装（claude/custom-equipment-sets）
                //主界面常驻按钮命令：GM @重载主界面按钮、@清除主界面按钮状态（见 MainButtons.cs）
                if (MainButtons.ProcessCommand(this, parts)) return;
                if (DropVisibility.ProcessCommand(this, parts)) return;
                //管人和倍率命令：@倍率 / GM @设倍率 @地图倍率 @重载倍率（见 GomAdminRates.cs）
                if (GomAdminRates.ProcessCommand(this, parts)) return;

                PlayerObject player;
                CharacterInfo data;
                String hintstring;
                UserItem item;

                List<int> conquestAIs = new()
                {
                    72, // siege gate
                    73, // gate west
                    80, // archer
                    81, // gate 
                    82  // wall
                };

                switch (parts[0].ToUpper())
                {
                    case "ANNOUNCE":
                        if (!IsGM) return;
                        SendGmAnnouncement(message.TrimStart().Substring(requestedCommand.Length).TrimStart(), linkedItems);
                        return;
                    case "VIEWWHISPER":
                        if (!GmCommandConfig.CanViewWhisper(this)) return;
                        _viewWhisper = !_viewWhisper;
                        string state = _viewWhisper ? "开启" : "关闭";
                        CommandFeedback($"私聊查看已{state}。");
                        MessageQueue.Enqueue($"GM {Name} {state}私聊查看。");
                        return;
                    case "RELOADCOMMANDS":
                        if (!IsGM) return;
                        GmCommandConfig.Load(Envir.CustomCommands, out string commandReloadMessage);
                        CommandFeedback(commandReloadMessage);
                        MessageQueue.Enqueue(commandReloadMessage);
                        return;
                    case "RECYCLE":
                    case "回收":
                        RecycleSystem.OpenDialog(this);
                        break;

                    case "一键回收":
                        RecycleSystem.RecycleNow(this);
                        break;

                    case "自动回收":
                        RecycleSystem.ToggleAuto(this);
                        break;

                    case "BOSS":
                    case "BOSS刷新":
                    case "BOSS时间":
                        BossTimer.Query(this); //BOSS 刷新倒计时：按 BossTimer.ini 打开界面或文字列表（功能关了照旧走 BossNotice.ShowList）
                        break;

                    case "BOSS窗口":
                    case "BOSSWINDOW":
                        BossTimer.OpenWindow(this);
                        break;

                    case "BOSS文字":
                    case "BOSSTEXT":
                        BossTimer.ShowChat(this);
                        break;

                    case "LOGIN":
                        if (_gomExecutingCommand) return;
                        if (!Settings.CanUseGmLogin(Settings.GMPassword))
                        {
                            ReceiveChat("本区已禁用 GM 口令登录。", ChatType.System);
                            return;
                        }
                        GMLogin = true;
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.EnterGmPassword), ChatType.Hint);
                        return;

                    case "TESTSTATUS":
                        if (!RequireCommandGm()) return;
                        if (!GomTestStatus(parts.Skip(1).ToArray()))
                            CommandFeedback("用法：@TESTSTATUS 类型 秒数 [0或1]。");
                        return;

                    case "KILL":
                        if (!RequireCommandGm()) return;

                        if (parts.Length >= 2)
                        {
                            player = FindCommandPlayer(parts[1]);

                            if (player == null) return;

                            if (!player.GMNeverDie)
                            {
                                player.Die();

                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, player.Name, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, player.Name, Name));
                            }
                        }
                        else
                        {
                            if (!CurrentMap.ValidPoint(Front)) return;

                            Cell cell = CurrentMap.GetCell(Front);

                            if (cell == null || cell.Objects == null) return;

                            for (int i = 0; i < cell.Objects.Count; i++)
                            {
                                MapObject ob = cell.Objects[i];

                                switch (ob.Race)
                                {
                                    case ObjectType.Player:
                                    case ObjectType.Monster:
                                        if (ob.Dead) continue;
                                        ob.EXPOwner = this;
                                        ob.ExpireTime = Envir.Time + MonsterObject.EXPOwnerDelay;
                                        ob.Die();

                                        if (ob is PlayerObject killedPlayer)
                                        {
                                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.KilledByGM, killedPlayer.Name, Name));
                                        }
                                        break;

                                    default:
                                        continue;
                                }
                            }
                        }
                        return;

                    case "CHANGEGENDER":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        data = parts.Length < 2 ? Info : Envir.GetCharacterInfo(parts[1]);

                        if (data == null) return;

                        switch (data.Gender)
                        {
                            case MirGender.Male:
                                data.Gender = MirGender.Female;
                                break;
                            case MirGender.Female:
                                data.Gender = MirGender.Male;
                                break;
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedTo), data.Name, data.Gender), ChatType.System);
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedBy), data.Name, data.Gender, Name));

                        Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGenderChangedByGM), data.Name, data.Gender.ToString(), Name));

                        if (data.Player != null)
                            data.Player.Connection.LogOut();

                        break;

                    case "LEVEL":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        ushort level;
                        ushort old;
                        if (parts.Length >= 3)
                        {
                            if (!RequireCommandGm()) return;

                            if (ushort.TryParse(parts[2], out level))
                            {
                                if (level == 0) return;
                                player = Envir.GetPlayer(parts[1]);
                                if (player == null) return;
                                old = player.Level;
                                player.Level = level;
                                player.LevelUp();

                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenLevelled), player.Name, old, player.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelChangedBy), player.Name, old, player.Level, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelledByGM), player.Name, old, player.Level, Name));

                                return;
                            }
                        }
                        else
                        {
                            if (parts[1] == "-1")
                            {
                                parts[1] = ushort.MaxValue.ToString();
                            }

                            if (ushort.TryParse(parts[1], out level))
                            {
                                if (level == 0) return;
                                old = Level;
                                Level = level;
                                LevelUp();

                                ReceiveChat(string.Format("{0} {1} -> {2}.", GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LevelUp), old, Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLevelChangedBy), Name, old, Level, Name));
                                return;
                            }
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotLevelPlayer), ChatType.System);
                        break;

                    case "LEVELHERO":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        if (parts.Length >= 3)
                        {
                            if (!RequireCommandGm()) return;

                            if (ushort.TryParse(parts[2], out level))
                            {
                                if (level == 0) return;
                                player = Envir.GetPlayer(parts[1]);
                                if (player == null) return;
                                HeroObject hero = player.GetHero();
                                if (hero == null) return;
                                old = hero.Level;
                                hero.Level = level;
                                hero.LevelUp();

                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelled), player.Name, old, hero.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelledBy), player.Name, old, hero.Level, Name));
                                Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLevelledByGM), player.Name, old, hero.Level, Name));
                                return;
                            }
                        }
                        else
                        {
                            HeroObject hero = GetHero();
                            if (hero == null) return;

                            if (parts[1] == "-1")
                            {
                                parts[1] = ushort.MaxValue.ToString();
                            }

                            if (ushort.TryParse(parts[1], out level))
                            {
                                if (level == 0) return;
                                old = hero.Level;
                                hero.Level = level;
                                hero.LevelUp();

                                ReceiveChat(string.Format("{0} {1} -> {2}.", GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LevelUp), old, hero.Level), ChatType.System);
                                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHeroLeveledBy), Name, old, hero.Level, Name));
                                return;
                            }
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotLevelPlayer), ChatType.System);
                        break;

                    case "MAKE":
                        MakeCommandItem(parts);
                        break;
                    case "CLEARBUFFS":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        foreach (var buff in Buffs)
                        {
                            buff.FlagForRemoval = true;
                            buff.ExpireTime = 0;
                        }
                        break;

                    case "CLEARBAG":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        player = this;

                        if (parts.Length >= 2)
                            player = FindCommandPlayer(parts[1]);

                        if (player == null) return;
                        for (int i = 0; i < player.Info.Inventory.Length; i++)
                        {
                            item = player.Info.Inventory[i];
                            if (item == null) continue;

                            player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                            player.Info.Inventory[i] = null;
                        }
                        player.RefreshStats();
                        break;

                    case "SUPERMAN":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        GMNeverDie = !GMNeverDie;

                        hintstring = GMNeverDie ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InvincibleMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;

                    case "GAMEMASTER":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        GMGameMaster = !GMGameMaster;

                        hintstring = GMGameMaster ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameMasterMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;

                    case "OBSERVER":
                        if (!RequireCommandGm()) return;
                        Observer = !Observer;

                        hintstring = Observer ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ObserverMode) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NormalMode);
                        ReceiveChat(hintstring, ChatType.Hint);
                        UpdateGMBuff();
                        break;
                    case "ALLOWGUILD":
                        EnableGuildInvite = !EnableGuildInvite;
                        hintstring = EnableGuildInvite ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildInvitesEnabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildInvitesDisabled);
                        ReceiveChat(hintstring, ChatType.Hint);
                        break;
                    case "RECALL":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2)
                        {
                            CommandFeedback("用法：@RECALL 角色名。");
                            return;
                        }

                        player = FindCommandPlayer(parts[1]);
                        if (player == null) return;

                        player.Teleport(CurrentMap, Front);
                        break;
                    case "OBSERVE":
                        if (parts.Length < 2) return;
                        player = Envir.GetPlayer(parts[1]);

                        if (player == null) return;
                        if ((!player.AllowObserve || !Settings.AllowObserve) && !IsGM) return;

                        player.AddObserver(Connection);
                        break;
                    case "ENABLEGROUPRECALL":
                        EnableGroupRecall = !EnableGroupRecall;
                        hintstring = EnableGroupRecall ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupRecallEnabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GroupRecallDisabled);
                        ReceiveChat(hintstring, ChatType.Hint);
                        break;

                    case "GROUPRECALL":
                        if (GroupMembers == null || GroupMembers[0] != this || Dead)
                            return;

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Envir.Time < LastRecallTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallForSeconds), RemainingSeconds(LastRecallTime - Envir.Time)), ChatType.System);
                            return;
                        }

                        if (HasCompleteSet(ItemSet.Recall))
                        {
                            LastRecallTime = Envir.Time + 180000;
                            for (var i = 1; i < GroupMembers.Count(); i++)
                            {
                                if (!DungeonSystem.CanBeRecalled(GroupMembers[i], CurrentMap))
                                    ReceiveChat($"{GroupMembers[i].Name} 没有进这个副本，叫不过来。", ChatType.System);
                                else if (GroupMembers[i].EnableGroupRecall)
                                    GroupMembers[i].Teleport(CurrentMap, CurrentLocation);
                                else
                                    GroupMembers[i].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallAttemptWithoutPermission),
                                        ChatType.System);
                            }
                        }
                        break;
                    case "RECALLMEMBER":
                        if (GroupMembers == null || GroupMembers[0] != this)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                            return;
                        }

                        if (Dead)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWhenDead), ChatType.System);
                            return;
                        }

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Envir.Time < LastRecallTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallSeconds), RemainingSeconds(LastRecallTime - Envir.Time)), ChatType.System);
                            return;
                        }
                        if (HasCompleteSet(ItemSet.Recall))
                        {
                            if (parts.Length < 2) return;
                            player = Envir.GetPlayer(parts[1]);

                            if (player == null || !IsMember(player) || this == player)
                            {
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCouldNotFound), parts[1])), ChatType.System);
                                return;
                            }
                            if (!player.EnableGroupRecall)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallAttemptWithoutPermission), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BlockingGroupRecall), player.Name)), ChatType.System);
                                return;
                            }
                            if (!DungeonSystem.CanBeRecalled(player, CurrentMap))
                            {
                                ReceiveChat($"{player.Name} 没有进这个副本，叫不过来。", ChatType.System);
                                return;
                            }
                            LastRecallTime = Envir.Time + 60000;

                            if (!player.Teleport(CurrentMap, Front))
                                player.Teleport(CurrentMap, CurrentLocation);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWithoutRecallset), ChatType.System);
                            return;
                        }
                        break;

                    case "RECALLLOVER":
                        if (Info.Married == 0)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreNotMarried), ChatType.System);
                            return;
                        }

                        if (Dead)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallWhenDead), ChatType.System);
                            return;
                        }

                        if (CurrentMap.Info.NoRecall)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                            return;
                        }

                        if (Info.Equipment[(int)EquipmentSlot.RingL] == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedWeddingRingForRecall), ChatType.System);
                            return;
                        }


                        if (Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing == Info.Married)
                        {
                            CharacterInfo Lover = Envir.Partner(Info, mentor: false);

                            if (Lover == null) return;

                            player = Envir.GetPlayer(Lover.Name);

                            if (!Settings.WeddingRingRecall)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TeleportationViaWeddingRingDisabled), ChatType.System);
                                return;
                            }

                            if (player == null)
                            {
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (player.Dead)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallDeadPlayer), ChatType.System);
                                return;
                            }

                            if (player.Info.Equipment[(int)EquipmentSlot.RingL] == null)
                            {
                                player.ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedWeddingRingRecall), Lover.Name)), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWearingWeddingRing), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (player.Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing != player.Info.Married)
                            {
                                player.ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedWeddingRingForRecallOnLeft), Lover.Name)), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWearingWeddingRing), Lover.Name)), ChatType.System);
                                return;
                            }

                            if (!player.AllowLoverRecall)
                            {
                                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecallWithoutPermission), ChatType.System);
                                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BlockingLoverRecall), player.Name)), ChatType.System);
                                return;
                            }

                            if ((Envir.Time < LastRecallTime) && (Envir.Time < player.LastRecallTime))
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotRecallSeconds), RemainingSeconds(LastRecallTime - Envir.Time)), ChatType.System);
                                return;
                            }

                            if (!DungeonSystem.CanBeRecalled(player, CurrentMap))
                            {
                                ReceiveChat($"{player.Name} 没有进这个副本，叫不过来。", ChatType.System);
                                return;
                            }

                            if (!ScriptTriggers.BeforeSocialEvent(this, "ConfirmDearRecall", ("TARGETNAME", player.Name), ("RECALLTYPE", "夫妻")) ||
                                !ScriptTriggers.BeforeSocialEvent(player, "ConfirmDearRecall", ("TARGETNAME", Name), ("RECALLTYPE", "夫妻")))
                                return;
                            LastRecallTime = Envir.Time + 60000;
                            player.LastRecallTime = Envir.Time + 60000;

                            if (!player.Teleport(CurrentMap, Front))
                                player.Teleport(CurrentMap, CurrentLocation);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallLoverWithoutRing), ChatType.System);
                            return;
                        }
                        break;
                    case "TIME":
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TheTimeIs), Envir.Now.ToString("hh:mm tt")), ChatType.System);
                        break;
                    case "MENTORRECALL":
                        RecallMentorPartner();
                        break;

                    case "ROLL":
                        int diceNum = Envir.Random.Next(6) + 1;

                        if (GroupMembers == null) { return; }

                        for (int i = 0; i < GroupMembers.Count; i++)
                        {
                            PlayerObject playerSend = GroupMembers[i];
                            playerSend.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRolledNumber), Name, diceNum), ChatType.Group);
                        }
                        break;

                    case "MAP":
                        var mapName = CurrentMap.Info.FileName;
                        var mapTitle = CurrentMap.Info.GameTitle;
                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreInMapId), mapTitle, mapName)), ChatType.System);
                        break;

                    case "BACKUPPLAYER":
                        {
                            if (!RequireCommandGm() || parts.Length < 2) return;

                            var info = Envir.GetCharacterInfo(parts[1]);

                            if (info == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            if (!Envir.TryBackupRole(info))
                            {
                                ReceiveChat($"角色 {info.Name} 备份未完成，原资料保留，请检查服务端日志。", ChatType.System);
                                return;
                            }

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenBackedUp), info.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBackedUpBy), info.Name, Name));
                        }
                        break;

                    case "ARCHIVEPLAYER":
                        {
                            if (!RequireCommandGm() || parts.Length < 2) return;

                            data = Envir.GetCharacterInfo(parts[1]);

                            if (data == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            if (data == Info)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotArchiveCurrentPlayer), ChatType.System);
                                return;
                            }

                            var account = Envir.GetAccountByCharacter(parts[1]);

                            if (account == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFoundInAccount), parts[1]), ChatType.System);
                                return;
                            }

                            if (!Envir.TryArchiveRole(data))
                            {
                                ReceiveChat($"角色 {data.Name} 未归档，请检查在线状态、未结资产和服务端日志。", ChatType.System);
                                return;
                            }

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenArchived), data.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerArchivedBy), data.Name, Name));
                        }
                        break;

                    case "LOADPLAYER":
                        {
                            if (!RequireCommandGm()) return;

                            if (parts.Length < 2) return;

                            var bak = Envir.GetArchivedCharacter(parts[1]);

                            if (bak == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCouldNotBeLoaded), parts[1]), ChatType.System);
                                return;
                            }

                            var info = Envir.GetCharacterInfo(bak.Name);

                            if (info == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }

                            if (info.Index != bak.Index)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotLoadPlayerIdMismatch), ChatType.System);
                                return;
                            }

                            info = bak;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasBeenLoaded), info.Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLoadedBy), info.Name, Name));
                        }
                        break;

                    case "RESTOREPLAYER":
                        {
                            if (!RequireCommandGm() || parts.Length < 2) return;

                            AccountInfo account = null;

                            if (parts.Length > 2)
                            {
                                if (!Envir.AccountExists(parts[2]))
                                {
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AccountNotFound), parts[2]), ChatType.System);
                                    return;
                                }

                                account = Envir.GetAccount(parts[2]);
                            }

                            data = Envir.GetCharacterInfo(parts[1]);

                            bool HasRoom(AccountInfo target)
                            {
                                if (target?.HasFreeCharacterSlot == true) return true;
                                ReceiveChat(target == null ? "找不到角色所属账号，暂时不能恢复。" :
                                    $"该账号已有 {Globals.MaxCharacterCount} 个角色，请先腾出一个位置再恢复。", ChatType.System);
                                return false;
                            }

                            if (data == null)
                            {
                                if (account != null)
                                {
                                    if (!HasRoom(account)) return;
                                    data = Envir.GetArchivedCharacter(parts[1]);

                                    if (data == null)
                                    {
                                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoreFailFullFilename), parts[1]), ChatType.System);
                                        return;
                                    }

                                    if (Envir.GetCharacterInfo(data.Index) is { } same || (same = Envir.GetCharacterInfo(data.Name)) != null)
                                    {
                                        ReceiveChat($"角色 {same.Name}（{same.Index}）还在，没有再恢复一份。", ChatType.System);
                                        return;
                                    }

                                    if (Envir.ReservedRole(data.Index))
                                    {
                                        string warning = $"角色 {data.Name}（{data.Index}）有关联资料待核对，暂不恢复。";
                                        MessageQueue.Enqueue($"【角色资料】{warning}");
                                        ReceiveChat(warning, ChatType.System);
                                        return;
                                    }
                                    data.AccountInfo = account;

                                    account.Characters.Add(data);
                                    Envir.CharacterList.Add(data);
                                    Envir.CheckRestoredPartners(data);

                                    data.Deleted = false;
                                    data.DeleteDate = DateTime.MinValue;

                                    data.LastLoginDate = Envir.Now;
                                }
                                else
                                {
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                    return;
                                }
                            }
                            else
                            {
                                if (!data.Deleted || !HasRoom(data.AccountInfo)) return;
                                data.Deleted = false;
                                data.DeleteDate = DateTime.MinValue;
                            }

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoredBy), data.Name, Name), ChatType.System);
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRestoredBy), data.Name, Name));
                        }
                        break;

                    case "MOVE":
                        if (!IsGM && !SpecialMode.HasFlag(SpecialItemMode.Teleport) && !Settings.TestServer) return;
                        if (!IsGM && CurrentMap.Info.NoPosition)
                        {
                            ReceiveChat((GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotPositionMoveOnMap)), ChatType.System);
                            return;
                        }
                        if (Envir.Time < LastTeleportTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotTeleportSecondsLeft), RemainingSeconds(LastTeleportTime - Envir.Time)), ChatType.System);
                            return;
                        }

                        int x, y;

                        Point? chosen = parts.Length > 2 && int.TryParse(parts[1], out x) && int.TryParse(parts[2], out y)
                            ? new Point(x, y) : null;
                        bool ringTeleport = SpecialMode.HasFlag(SpecialItemMode.Teleport);
                        if (!IsGM) LastTeleportTime = Envir.Time + 10000;
                        RequestEtTeleport(CurrentMap, chosen, ringTeleport ? "传送戒指" : "坐标", ringTeleport);
                        break;

                    case "MAPMOVE":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        if (parts.Length < 2)
                        {
                            CommandFeedback("用法：@MAPMOVE 地图名 [实例] [X Y]。");
                            return;
                        }

                        var instanceID = 1; x = 0; y = 0;

                        if (parts.Length == 3 || parts.Length == 5)
                            int.TryParse(parts[2], out instanceID);

                        if (instanceID < 1) instanceID = 1;

                        var map = FindCommandMap(parts[1], instanceID);
                        if (map == null) return;

                        if (parts.Length == 4 || parts.Length == 5)
                        {
                            int.TryParse(parts[parts.Length - 2], out x);
                            int.TryParse(parts[parts.Length - 1], out y);
                        }

                        switch (parts.Length)
                        {
                            case 2:
                                ReceiveChat(TeleportRandom(200, 0, map) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap1), map.Info.FileName)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap1), map.Info.FileName)), ChatType.System);
                                break;
                            case 3:
                                ReceiveChat(TeleportRandom(200, 0, map) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap2), map.Info.FileName, instanceID)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap2), map.Info.FileName, instanceID)), ChatType.System);
                                break;
                            case 4:
                                ReceiveChat(Teleport(map, new Point(x, y)) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap3), map.Info.FileName, x, y)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap3), map.Info.FileName, x, y)), ChatType.System);
                                break;
                            case 5:
                                ReceiveChat(Teleport(map, new Point(x, y)) ? (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MovedToMap4), map.Info.FileName, instanceID, x, y)) :
                                    (GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FailedMovementToMap4), map.Info.FileName, instanceID, x, y)), ChatType.System);
                                break;
                        }
                        break;

                    case "GOTO":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2)
                        {
                            CommandFeedback("用法：@GOTO 角色名。");
                            return;
                        }

                        player = FindCommandPlayer(parts[1]);
                        if (player == null) return;

                        Teleport(player.CurrentMap, player.CurrentLocation);
                        break;
                    case "MOB":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        if (parts.Length < 2)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotEnoughParamsSpawnMonster), ChatType.System);
                            return;
                        }

                        MonsterInfo mInfo = FindCommandMonster(parts[1]);
                        if (mInfo == null) return;

                        if (conquestAIs.Contains(mInfo.AI))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSpawnConquestItem), mInfo.Name), ChatType.System);
                            return;
                        }

                        uint count = 1;
                        if (parts.Length >= 3 && IsGM)
                            if (!uint.TryParse(parts[2], out count)) count = 1;
                        int spread = 0;
                        if (parts.Length >= 4)
                            int.TryParse(parts[3], out spread);
                        if (count == 0 || spread < 0 || spread == int.MaxValue)
                        {
                            CommandFeedback("怪物数量或范围无效。");
                            return;
                        }

                        uint spawned = 0;
                        var spots = new SpawnSpots(CurrentMap, CurrentLocation, spread);
                        for (uint i = 0; i < count; i++)
                        {
                            MonsterObject monster = MonsterObject.GetMonster(mInfo);
                            if (monster == null)
                            {
                                CommandFeedback($"无法生成怪物：{mInfo.GameName}。");
                                break;
                            }

                            if (monster is IntelligentCreatureObject)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSpawnIntelligentCreature), ChatType.System);
                                return;
                            }

                            monster.GMMade = true;
                            bool success = spread == 0 ? monster.Spawn(CurrentMap, Front)
                                : spots.TryNext(avoidBlockers: false, out Point spot) && monster.Spawn(CurrentMap, spot);

                            if (success) spawned++;
                        }

                        if (spawned == 0) CommandFeedback($"没能放下怪物「{mInfo.GameName}」，请检查位置或范围。");
                        else if (spawned < count) CommandFeedback($"只生成了 {spawned}/{count} 只「{mInfo.GameName}」。");
                        else CommandFeedback(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MonsterSpawned, mInfo.GameName, spawned));
                        break;

                    case "RECALLMOB":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        if (parts.Length < 2)
                        {
                            CommandFeedback("用法：@RECALLMOB 怪物名或编号 [数量] [等级]。");
                            return;
                        }

                        MonsterInfo mInfo2 = FindCommandMonster(parts[1]);
                        if (mInfo2 == null) return;

                        count = 1;
                        byte petlevel = 0;

                        if (parts.Length > 2)
                            if (!uint.TryParse(parts[2], out count) || count > 50) count = 1;

                        if (parts.Length > 3)
                            if (!byte.TryParse(parts[3], out petlevel) || petlevel > 7) petlevel = 0;

                        if (!IsGM && Pets.Count(t => !t.Dead && t.Race != ObjectType.Creature) >= Globals.MaxPets)
                        {
                            CommandFeedback("宠物数量已达上限。");
                            return;
                        }

                        uint recalled = 0;
                        for (int i = 0; i < count; i++)
                        {
                            MonsterObject monster = MonsterObject.GetMonster(mInfo2);

                            if (monster == null)
                            {
                                CommandFeedback($"无法生成怪物：{mInfo2.GameName}。");
                                break;
                            }

                            if (conquestAIs.Contains(monster.Info.AI))
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSpawnConquestItem), monster.Name), ChatType.System);
                                return;
                            }
                            else if (monster is IntelligentCreatureObject)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSpawnIntelligentCreature), ChatType.System);
                                return;
                            }

                            monster.PetLevel = petlevel;
                            monster.Master = this;
                            monster.MaxPetLevel = 7;
                            monster.Direction = Direction;
                            monster.ActionTime = Envir.Time + 1000;
                            if (!monster.Spawn(CurrentMap, Front))
                            {
                                CommandFeedback($"没能放下宠物「{mInfo2.GameName}」，请换个位置。");
                                break;
                            }

                            Pets.Add(monster);
                            ScriptTriggers.PetSocialEvent("GetSlave", this, monster);
                            recalled++;
                        }

                        if (recalled > 0)
                            CommandFeedback(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetHasBeenRecalled, mInfo2.GameName, recalled));
                        break;

                    case "BINDUSEITEM":
                        ShowUseItemInfo(parts, bind: true);
                        break;

                    case "SHOWUSEITEMINFO":
                        ShowUseItemInfo(parts, bind: false);
                        break;

                    case "RELOADDROPS":
                        if (!RequireCommandGm()) return;

                        Envir.ReloadDrops();

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DropsReloaded), ChatType.Hint);
                        break;

                    case "RELOADNPCS":
                        if (!RequireCommandGm()) return;

                        Envir.ReloadNPCs();

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NpcScriptsReloaded), ChatType.Hint);
                        break;

                    case "CLEARIPBLOCKS":
                        if (!RequireCommandGm()) return;

                        Envir.ClearAddressRestrictions();
                        break;

                    case "GIVEGOLD":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!RequireCommandGm()) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = FindCommandPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Account.Gold >= uint.MaxValue)
                            count = uint.MaxValue - player.Account.Gold;

                        player.GainGold(count);

                        string goldMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenGoldByGM), player.Name, count, Name);
                        MessageQueue.Enqueue(goldMsg);
                        Helpers.ChatSystem.SystemMessage(chatMessage: goldMsg);

                        break;

                    case "GIVEPEARLS":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!RequireCommandGm()) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = FindCommandPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Info.PearlCount >= int.MaxValue)
                            count = (uint)(int.MaxValue - player.Info.PearlCount);

                        player.IntelligentCreatureGainPearls((int)count);

                        string pearlMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenPearlByGM), player.Name, count, Name);

                        MessageQueue.Enqueue(pearlMsg);
                        Helpers.ChatSystem.SystemMessage(chatMessage: pearlMsg);

                        break;
                    case "GIVECREDIT":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        player = this;

                        if (parts.Length > 2)
                        {
                            if (!RequireCommandGm()) return;

                            if (!uint.TryParse(parts[2], out count)) return;
                            player = FindCommandPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        else if (!uint.TryParse(parts[1], out count)) return;

                        if (count + player.Account.Credit >= uint.MaxValue)
                            count = uint.MaxValue - player.Account.Credit;

                        player.GainCredit(count);

                        string creditMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenCreditByGM), player.Name, count, Name);

                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerGivenCredit), player.Name, count));
                        Helpers.ChatSystem.SystemMessage(chatMessage: creditMsg);

                        break;
                    case "GIVESKILL":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 3) return;

                        byte spellLevel = 0;

                        player = this;
                        Spell skill;

                        if (!Enum.TryParse(parts.Length > 3 ? parts[2] : parts[1], true, out skill) || !Enum.IsDefined(skill)) return;

                        if (skill == Spell.None) return;

                        spellLevel = byte.TryParse(parts.Length > 3 ? parts[3] : parts[2], out spellLevel) ? Math.Min((byte)3, spellLevel) : (byte)0;

                        if (parts.Length > 3)
                        {
                            if (!RequireCommandGm()) return;

                            player = FindCommandPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }

                        var magic = new UserMagic(skill) { Level = spellLevel };

                        if (player.Info.Magics.Any(e => e.Spell == skill))
                        {
                            player.Info.Magics.FirstOrDefault(e => e.Spell == skill).Level = spellLevel;

                            Enqueue(new S.MagicLeveled { ObjectID = ObjectID, Spell = magic.Spell, Level = magic.Level, Experience = 0 });

                            string skillChangeMsg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellChangedByGM), player.Name, skill.ToString(), spellLevel, Name);

                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellChangedLevel), skill.ToString(), spellLevel), ChatType.Hint);
                            Helpers.ChatSystem.SystemMessage(chatMessage: skillChangeMsg);

                            return;
                        }
                        else
                        {
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LearnedSkillAtLevel), skill.ToString(), spellLevel), ChatType.Hint);

                            if (player != this)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasLearnedSkillAtLevel), player.Name, skill.ToString(), spellLevel), ChatType.Hint);
                            }

                            string skillLearnedMg = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpellLearntSetLevelByGM), player.Name, skill.ToString(), spellLevel, Name);
                            Helpers.ChatSystem.SystemMessage(chatMessage: skillLearnedMg);

                            player.Info.Magics.Add(magic);
                        }

                        player.SendMagicInfo(magic);
                        player.RefreshStats();
                        break;

                    case "FIND":
                        if (!IsGM && !SpecialMode.HasFlag(SpecialItemMode.Probe)) return;

                        if (Envir.Time < LastProbeTime)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotSearchSeconds), RemainingSeconds(LastProbeTime - Envir.Time)), ChatType.System);
                            return;
                        }

                        if (parts.Length < 2) return;
                        player = Envir.GetPlayer(parts[1]);

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }
                        if (player.CurrentMap == null) return;
                        if (!IsGM)
                            LastProbeTime = Envir.Time + 180000;
                        ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLocationInfo), player.Name, player.CurrentMap.Info.GameTitle, player.CurrentLocation.X, player.CurrentLocation.Y)), ChatType.System);
                        break;

                    case "LEAVEGUILD":
                        if (MyGuild == null) return;
                        if (MyGuildRank == null) return;
                        if (MyGuild.IsAtWar())
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotLeaveGuildAtWar), ChatType.System);
                            return;
                        }
                        if (MyGuild.Name == Settings.NewbieGuild && Settings.NewbieGuildBuffEnabled == true) RemoveBuff(BuffType.Newbie);
                        if (HasBuff(BuffType.Guild)) RemoveBuff(BuffType.Guild);
                        MyGuild.DeleteMember(this, Name);
                        break;

                    case "CREATEGUILD":

                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        player = parts.Length < 3 ? this : Envir.GetPlayer(parts[1]);

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                            return;
                        }

                        if (player.MyGuild != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyInGuild), player.Name), ChatType.System);
                            return;
                        }

                        if (!TryGuildName(parts.Length < 3 ? parts[1] : parts[2], out string gName))
                        {
                            ReceiveChat(GuildNameHint, ChatType.System);
                            return;
                        }

                        GuildObject guild = Envir.GetGuild(gName);
                        if (guild != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildAlreadyExists), gName), ChatType.System);
                            return;
                        }

                        player.CanCreateGuild = true;
                        if (player.CreateGuild(gName))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SuccessfullyCreatedGuild), gName), ChatType.System);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FailedToCreateGuild), ChatType.System);
                        }

                        player.CanCreateGuild = false;
                        break;

                    case "AUTOPICKUP":
                    case "自动拾取":
                        ToggleAutoPickup();
                        break;

                    case "RECHARGEADD":
                    case "补单":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 4)
                        {
                            ReceiveChat("用法：@补单 账号或角色名 金额(元) 订单号", ChatType.System);
                            return;
                        }
                        foreach (string line in Server.MirEnvir.Recharge.RechargeSystem.ManualCredit(Envir, Name, parts[1], parts[2], parts[3]))
                            ReceiveChat(line, ChatType.System);
                        break;

                    case "RECHARGEQUERY":
                    case "充值查询":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2)
                        {
                            ReceiveChat("用法：@充值查询 订单号", ChatType.System);
                            return;
                        }
                        foreach (string line in Server.MirEnvir.Recharge.RechargeSystem.QueryOrder(parts[1]))
                            ReceiveChat(line, ChatType.System);
                        break;

                    case "RECHARGELIST":
                    case "充值记录":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2)
                        {
                            ReceiveChat("用法：@充值记录 账号或角色名", ChatType.System);
                            return;
                        }
                        foreach (string line in Server.MirEnvir.Recharge.RechargeSystem.ListAccount(Envir, parts[1]))
                            ReceiveChat(line, ChatType.System);
                        break;

                    case "RECHARGERELOAD":
                    case "充值重载":
                        if (!RequireCommandGm()) return;
                        foreach (string line in Server.MirEnvir.Recharge.RechargeSystem.Reload())
                            ReceiveChat(line, ChatType.System);
                        break;

                    case "ALLOWTRADE":
                        AllowTrade = !AllowTrade;

                        if (AllowTrade)
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AllowTradeNow), ChatType.System);
                        else
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoLongerAllowTrade), ChatType.System);
                        break;

                    case "TRIGGER":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2) return;

                        if (parts.Length >= 3)
                        {
                            player = Envir.GetPlayer(parts[2]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[2]), ChatType.System);
                                return;
                            }

                            player.CallDefaultNPC(DefaultNPCType.Trigger, parts[1]);
                            return;
                        }

                        foreach (var pl in Envir.Players.ToArray())
                        {
                            pl.CallDefaultNPC(DefaultNPCType.Trigger, parts[1]);
                        }

                        break;

                    case "RIDE":
                        ToggleRide();

                        if (HasHero && HeroSpawned && Hero.RidingMount != RidingMount)
                            Hero.ToggleRide();

                        ChatTime = 0;
                        break;
                    case "SETFLAG":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        if (parts.Length < 2) return;

                        int tempInt = 0;

                        if (!int.TryParse(parts[1], out tempInt)) return;

                        if (tempInt < 0 || tempInt > Info.Flags.Length - 1) return;

                        Info.Flags[tempInt] = !Info.Flags[tempInt];

                        for (int f = CurrentMap.NPCs.Count - 1; f >= 0; f--)
                        {
                            if (Functions.InRange(CurrentMap.NPCs[f].CurrentLocation, CurrentLocation, Globals.DataRange))
                                CurrentMap.NPCs[f].CheckVisible(this);
                        }

                        break;

                    case "LISTFLAGS":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        for (int i = 0; i < Info.Flags.Length; i++)
                        {
                            if (Info.Flags[i] == false) continue;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.Flag), i), ChatType.Hint);
                        }
                        break;

                    case "CLEARFLAGS":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        player = parts.Length > 1 && IsGM ? Envir.GetPlayer(parts[1]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }

                        for (int i = 0; i < player.Info.Flags.Length; i++)
                        {
                            player.Info.Flags[i] = false;
                        }
                        break;
                    case "CLEARMOB":
                        if (!RequireCommandGm()) return;

                        if (parts.Length > 1)
                        {
                            map = FindCommandMap(parts[1], 0);

                            if (map == null) return;

                        }
                        else
                        {
                            map = CurrentMap;
                        }

                        foreach (var cell in map.Cells)
                        {
                            if (cell == null || cell.Objects == null) continue;

                            foreach (MapObject ob in cell.Objects.ToArray())
                            {
                                if (ob.Race != ObjectType.Monster) continue;
                                if (ob.Dead) continue;
                                ob.Die();
                            }
                        }

                        break;

                    case "CHANGECLASS": //@changeclass [Player] [Class]
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        data = parts.Length <= 2 || !IsGM ? Info : Envir.GetCharacterInfo(parts[1]);

                        if (data == null) return;

                        MirClass mirClass;

                        if (!Enum.TryParse(parts[parts.Length - 1], true, out mirClass) || !Enum.IsDefined(mirClass) || data.Class == mirClass) return;

                        data.Class = mirClass;

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedTo), data.Name, data.Class), ChatType.System);
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerChangedBy), data.Name, data.Class, Name));

                        Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ClassChangedByGM), data.Name, data.Class.ToString(), Name));

                        if (data.Player != null)
                            data.Player.Connection.LogOut();
                        break;

                    case "DIE":
                        if (Dead) return;
                        LastHitter = null;
                        Die();
                        break;
                    case "HAIR":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        if (parts.Length < 2)
                        {
                            Info.Hair = (byte)Envir.Random.Next(0, 9);
                        }
                        else
                        {
                            byte tempByte = 0;

                            byte.TryParse(parts[1], out tempByte);

                            Info.Hair = tempByte;
                        }
                        break;

                    case "DECO":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        int.TryParse(parts[1], out tempInt);

                        DecoObject decoOb = new DecoObject
                        {
                            Image = tempInt,
                            CurrentMap = CurrentMap,
                            CurrentLocation = CurrentLocation,
                        };

                        CurrentMap.AddObject(decoOb);
                        decoOb.Spawned();

                        Enqueue(decoOb.GetInfo());

                        break;

                    case "ADJUSTPKPOINT":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                        if (parts.Length > 2)
                        {
                            if (!RequireCommandGm()) return;

                            player = FindCommandPlayer(parts[1]);

                            if (player == null) return;


                            int.TryParse(parts[2], out tempInt);
                        }
                        else
                        {
                            player = this;
                            int.TryParse(parts[1], out tempInt);
                        }

                        player.PKPoints = tempInt;

                        break;

                    case "AWAKENING":
                        {
                            if (!RequireCommandGm(allowTestServer: true) || parts.Length < 3) return;

                            ItemType type;

                            if (!Enum.TryParse(parts[1], true, out type)) return;

                            AwakeType awakeType;

                            if (!Enum.TryParse(parts[2], true, out awakeType)) return;

                            foreach (UserItem temp in Info.Equipment)
                            {
                                if (temp == null) continue;

                                ItemInfo realItem = Functions.GetRealItem(temp.Info, Info.Level, Info.Class, Envir.ItemInfoList);

                                if (realItem.Type == type)
                                {
                                    Awake awake = temp.Awake;
                                    bool[] isHit;
                                    int result = awake.UpgradeAwake(temp, awakeType, out isHit);
                                    switch (result)
                                    {
                                        case -1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ConditionError), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 0:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UpgradeFailed), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AwakeLevelValue), temp.FriendlyName, awake.GetAwakeLevel(), awake.GetAwakeValue(), awake.GetAwakeValue()), ChatType.System);
                                            p = new S.RefreshItem { Item = temp };
                                            Enqueue(p);
                                            break;
                                        default:
                                            break;
                                    }
                                }
                            }
                        }
                        break;
                    case "REMOVEAWAKENING":
                        {
                            if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;

                            ItemType type;

                            if (!Enum.TryParse(parts[1], true, out type)) return;

                            foreach (UserItem temp in Info.Equipment)
                            {
                                if (temp == null) continue;

                                ItemInfo realItem = Functions.GetRealItem(temp.Info, Info.Level, Info.Class, Envir.ItemInfoList);

                                if (realItem.Type == type)
                                {
                                    Awake awake = temp.Awake;
                                    int result = awake.RemoveAwake();
                                    switch (result)
                                    {
                                        case 0:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRemoveFailedLevel0), temp.FriendlyName), ChatType.System);
                                            break;
                                        case 1:
                                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRemoveSuccessLevel), temp.FriendlyName, temp.Awake.GetAwakeLevel()), ChatType.System);
                                            p = new S.RefreshItem { Item = temp };
                                            Enqueue(p);
                                            break;
                                        default:
                                            break;
                                    }
                                }
                            }
                        }
                        break;

                    case "STARTWAR":
                        if (!RequireCommandGm()) return;
                        if (parts.Length < 2) return;

                        GuildObject enemyGuild = Envir.GetGuild(parts[1]);

                        if (MyGuild == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                            return;
                        }

                        if (MyGuild.Ranks[0] != MyGuildRank)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouMustBeLeaderToStartWar), ChatType.System);
                            return;
                        }

                        if (enemyGuild == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindGuild), parts[1]), ChatType.System);
                            return;
                        }

                        if (MyGuild == enemyGuild)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarOwnGuild), ChatType.System);
                            return;
                        }

                        if (enemyGuild.Name == Settings.NewbieGuild)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarWithNewPlayersGuild), ChatType.System);
                            return;
                        }

                        if (MyGuild.WarringGuilds.Contains(enemyGuild))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyAtWarWithGuild), ChatType.System);
                            return;
                        }

                        if (MyGuild.GoToWar(enemyGuild))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouStartedWarWith), parts[1]), ChatType.System);
                            enemyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasStartedWar), MyGuild.Name), ChatType.System);
                        }
                        break;
                    case "SORTBAG":
                    case "整理背包":
                        SortInventory();
                        break;

                    case "ADDINVENTORY":
                        {
                            if (Info.Inventory.Length >= 86)
                            {
                                ReceiveChat("背包已经开到最大了。", ChatType.System);
                                ChatTime = 0;
                                break;
                            }
                            int openLevel = (int)((Info.Inventory.Length - 46) / 4);
                            uint openGold = (uint)(1000000 + openLevel * 1000000);
                            if (Account.Gold >= openGold)
                            {
                                Account.Gold -= openGold;
                                Enqueue(new S.LoseGold { Gold = openGold });
                                Enqueue(new S.ResizeInventory { Size = Info.ResizeInventory() });
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InventoryIncreased), ChatType.System);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LowGold), ChatType.System);
                            }
                            ChatTime = 0;
                        }
                        break;

                    case "ADDSTORAGE":
                        {
                            TimeSpan addedTime = new TimeSpan(10, 0, 0, 0);
                            uint cost = 1000000;

                            if (Account.Gold >= cost)
                            {
                                var sz = Account.ExpandStorage();

                                Account.Gold -= cost;
                                Account.HasExpandedStorage = true;

                                if (Account.ExpandedStorageExpiryDate > Envir.Now)
                                {
                                    Account.ExpandedStorageExpiryDate = Account.ExpandedStorageExpiryDate + addedTime;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpiresOn) + Account.ExpandedStorageExpiryDate.ToString(), ChatType.System);
                                }
                                else
                                {
                                    Account.ExpandedStorageExpiryDate = Envir.Now + addedTime;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ExpandedStorageExpiresOn) + Account.ExpandedStorageExpiryDate.ToString(), ChatType.System);
                                }

                                Enqueue(new S.LoseGold { Gold = cost });
                                Enqueue(new S.ResizeStorage { Size = sz, HasExpandedStorage = Account.HasExpandedStorage, ExpiryTime = Account.ExpandedStorageExpiryDate });
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LowGold), ChatType.System);
                            }
                            ChatTime = 0;
                        }
                        break;

                    case "SUMMONHERO":
                        {
                            if (!HasHero) return;

                        if (!HeroSpawned)
                                SummonHero();
                        else if (Hero != null)
                        {
                            long remaining = Hero.LogTime - Envir.Time;
                            if (remaining > 0)
                            {
                                int remainingSeconds = (int)Math.Ceiling(remaining / 1000D);
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroDesummonCountdown, remainingSeconds), ChatType.System);
                                return;
                            }

                            DespawnHero();
                            Info.HeroSpawned = false;
                        }
                        }
                        break;

                    case "ALLOWOBSERVE":
                        AllowObserve = !AllowObserve;
                        Enqueue(new S.AllowObserve { Allow = AllowObserve });
                        break;

                    case "INFO":
                        {
                            if (!RequireCommandGm(allowTestServer: true)) return;

                            MapObject ob = null;

                            if (parts.Length < 2)
                            {
                                Point target = Functions.PointMove(CurrentLocation, Direction, 1);
                                if (!CurrentMap.ValidPoint(target)) return;
                                Cell cell = CurrentMap.GetCell(target);

                                if (cell.Objects == null || cell.Objects.Count < 1) return;

                                ob = cell.Objects[0];
                            }
                            else
                            {
                                ob = Envir.GetPlayer(parts[1]);
                            }

                            if (ob == null) return;

                            switch (ob.Race)
                            {
                                case ObjectType.Player:
                                    PlayerObject plOb = (PlayerObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerInfo), plOb.Name, plOb.Level, plOb.CurrentLocation.X, plOb.CurrentLocation.Y), ChatType.System2);
                                    break;
                                case ObjectType.Monster:
                                    MonsterObject monOb = (MonsterObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MonsterInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo1), monOb.Info.Index, monOb.Name), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo2), monOb.Level, monOb.CurrentLocation.X, monOb.CurrentLocation.Y, monOb.Direction), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MonsterInfo3), monOb.Info.Stats[Stat.HP], monOb.Stats[Stat.MinDC], monOb.Stats[Stat.MaxDC]), ChatType.System2);
                                    break;
                                case ObjectType.Merchant:
                                    NPCObject npcOb = (NPCObject)ob;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NpcInfoTitle), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo1), npcOb.Info.Index, npcOb.Name), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo2), ob.CurrentLocation.X, ob.CurrentLocation.Y), ChatType.System2);
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NpcInfo3), npcOb.Info.FileName), ChatType.System2);
                                    break;
                            }
                        }
                        break;

                    case "CLEARQUESTS":
                        if (!RequireCommandGm(allowTestServer: true)) return;

                        player = parts.Length > 1 && IsGM ? Envir.GetPlayer(parts[1]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[1]), ChatType.System);
                            return;
                        }

                        for (int i = player.CurrentQuests.Count - 1; i >= 0; i--)
                        {
                            SendUpdateQuest(player.CurrentQuests[i], QuestState.Remove);
                        }

                        player.CompletedQuests.Clear();
                        player.GetCompletedQuests();

                        break;

                    case "SETQUEST":
                        if (!RequireCommandGm(allowTestServer: true) || parts.Length < 3) return;

                        player = parts.Length > 3 && IsGM ? Envir.GetPlayer(parts[3]) : this;

                        if (player == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), parts[3]), ChatType.System);
                            return;
                        }

                        int.TryParse(parts[1], out int questID);
                        int.TryParse(parts[2], out int questState);

                        if (questID < 1) return;

                        var activeQuest = player.CurrentQuests.FirstOrDefault(e => e.Index == questID);

                        //remove from active list
                        if (activeQuest != null)
                        {
                            player.SendUpdateQuest(activeQuest, QuestState.Remove);
                        }

                        switch (questState)
                        {
                            case 0: //cancel
                                if (player.CompletedQuests.Contains(questID))
                                {
                                    player.CompletedQuests.Remove(questID);
                                }
                                break;
                            case 1: //complete
                                if (!player.CompletedQuests.Contains(questID))
                                {
                                    player.CompletedQuests.Add(questID);
                                }
                                break;
                        }

                        player.GetCompletedQuests();
                        break;

                    case "TOGGLETRANSFORM":
                        if (HasBuff(BuffType.Transform, out Buff transform))
                        {
                            if (transform.Paused)
                            {
                                UnpauseBuff(transform);
                            }
                            else
                            {
                                PauseBuff(transform);
                            }
                            RefreshStats();

                            hintstring = transform.Paused ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TransformDisabled) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TransformEnabled);
                            ReceiveChat(hintstring, ChatType.Hint);
                        }
                        break;

                    case "STARTCONQUEST":
                        {
                            if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;
                            int conquestID;

                            if (parts.Length < 1)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SyntaxStartConquest), ChatType.System);
                                return;
                            }

                            if (MyGuild == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedGuildToStartWar), ChatType.System);
                                return;
                            }

                            else if (!int.TryParse(parts[1], out conquestID)) return;

                            ConquestObject tempConq = Envir.Conquests.FirstOrDefault(t => t.Info.Index == conquestID);

                            if (tempConq != null)
                            {
                                if (tempConq.WarIsOn) tempConq.WarIsOn = false;
                                else
                                {
                                    tempConq.StartType = ConquestType.Forced;
                                    tempConq.StartWar(tempConq.Info.Game);
                                }
                            }
                            else return;
                            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(
                                tempConq.WarIsOn ? ServerTextKeys.WarStarted : ServerTextKeys.WarStopped, tempConq.Info.Name));

                            foreach (var pl in Envir.Players)
                            {
                                if (tempConq.WarIsOn)
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStarted), tempConq.Info.Name), ChatType.System);
                                }
                                else
                                {
                                    pl.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarStopped), tempConq.Info.Name), ChatType.System);
                                }

                                pl.BroadcastInfo();
                            }
                        }
                        break;
                    case "RESETCONQUEST":
                        {
                            if (!RequireCommandGm(allowTestServer: true) || parts.Length < 2) return;
                            int conquestID;

                            if (parts.Length < 1)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SyntaxResetConquest), ChatType.System);
                                return;
                            }

                            if (MyGuild == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedGuildToStartWar), ChatType.System);
                                return;
                            }

                            else if (!int.TryParse(parts[1], out conquestID)) return;

                            ConquestObject resetConq = Envir.Conquests.FirstOrDefault(t => t.Info.Index == conquestID);

                            if (resetConq != null && !resetConq.WarIsOn)
                            {
                                resetConq.Reset();
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasBeenReset), resetConq.Info.Name), ChatType.System);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ConquestNotFoundOrWarOn), ChatType.System);
                            }
                        }
                        break;
                    case "GATES":
                        if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessControlGates), ChatType.System);
                            return;
                        }

                        bool openClose = false;

                        if (parts.Length > 1)
                        {
                            string openclose = parts[1];

                            if (openclose.ToUpper() == "CLOSE")
                            {
                                openClose = true;
                            }
                            else if (openclose.ToUpper() == "OPEN")
                            {
                                openClose = false;
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustTypeGatesCommand), ChatType.System);
                                return;
                            }

                            for (int i = 0; i < MyGuild.Conquest.GateList.Count; i++)
                            {
                                if (MyGuild.Conquest.GateList[i].Gate != null && !MyGuild.Conquest.GateList[i].Gate.Dead)
                                {
                                    if (openClose)
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.CloseDoor();
                                    }
                                    else
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.OpenDoor();
                                    }
                                }
                            }
                        }
                        else
                        {
                            for (int i = 0; i < MyGuild.Conquest.GateList.Count; i++)
                            {
                                if (MyGuild.Conquest.GateList[i].Gate != null && !MyGuild.Conquest.GateList[i].Gate.Dead)
                                {
                                    if (!MyGuild.Conquest.GateList[i].Gate.Closed)
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.CloseDoor();
                                        openClose = true;
                                    }
                                    else
                                    {
                                        MyGuild.Conquest.GateList[i].Gate.OpenDoor();
                                        openClose = false;
                                    }
                                }
                            }
                        }

                        if (openClose)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesClosed), MyGuild.Conquest.Info.Name), ChatType.System);
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GatesOpenedAt), MyGuild.Conquest.Info.Name), ChatType.System);
                        }
                        break;

                    case "CHANGEFLAG":
                        if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessChangeFlags), ChatType.System);
                            return;
                        }

                        ushort flag = (ushort)Envir.Random.Next(12);

                        if (parts.Length > 1)
                        {
                            ushort.TryParse(parts[1], out ushort temp);

                            if (temp <= 11) flag = temp;
                        }

                        MyGuild.Info.FlagImage = (ushort)(1000 + flag);

                        for (int i = 0; i < MyGuild.Conquest.FlagList.Count; i++)
                        {
                            MyGuild.Conquest.FlagList[i].UpdateImage();
                        }

                        break;
                    case "CHANGEFLAGCOLOUR":
                        {
                            if (MyGuild == null || MyGuild.Conquest == null || !MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank) || MyGuild.Conquest.WarIsOn)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoAccessChangeFlags), ChatType.System);
                                return;
                            }

                            byte r1 = (byte)Envir.Random.Next(255);
                            byte g1 = (byte)Envir.Random.Next(255);
                            byte b1 = (byte)Envir.Random.Next(255);

                            if (parts.Length > 3)
                            {
                                byte.TryParse(parts[1], out r1);
                                byte.TryParse(parts[2], out g1);
                                byte.TryParse(parts[3], out b1);
                            }

                            MyGuild.Info.FlagColour = Color.FromArgb(255, r1, g1, b1);

                            for (int i = 0; i < MyGuild.Conquest.FlagList.Count; i++)
                            {
                                MyGuild.Conquest.FlagList[i].UpdateColour();
                            }
                        }
                        break;
                    case "REVIVE":
                        if (!RequireCommandGm()) return;

                        if (parts.Length < 2)
                        {
                            RefreshStats();
                            SetHP(Stats[Stat.HP]);
                            SetMP(Stats[Stat.MP]);
                            Revive(MaxHealth, true);
                        }
                        else
                        {
                            player = Envir.GetPlayer(parts[1]);
                            if (player == null) return;

                            player.Revive(MaxHealth, true);

                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RevivedToFullHealthByGM), player.Name, Name));
                        }
                        break;
                    case "DELETESKILL":
                        if ((!IsGM) || parts.Length < 2) return;
                        Spell skill1;

                        if (!Enum.TryParse(parts.Length > 2 ? parts[2] : parts[1], true, out skill1)) return;

                        if (skill1 == Spell.None) return;

                        if (parts.Length > 2)
                        {
                            if (!RequireCommandGm()) return;
                            player = Envir.GetPlayer(parts[1]);

                            if (player == null)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotFound), parts[1]), ChatType.System);
                                return;
                            }
                        }
                        else
                        {
                            player = this;
                        }

                        if (player == null) return;

                        var magics = new UserMagic(skill1);
                        bool removed = false;

                        for (var i = player.Info.Magics.Count - 1; i >= 0; i--)
                        {
                            if (player.Info.Magics[i].Spell != skill1) continue;

                            player.Info.Magics.RemoveAt(i);
                            player.Enqueue(new S.RemoveMagic { PlaceId = i });
                            removed = true;
                        }

                        if (removed)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DeletedSkillFromPlayer, skill1.ToString(), player.Name), ChatType.Hint);
                            player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemRemovedFromYou, skill1), ChatType.Hint);

                            Helpers.ChatSystem.SystemMessage(chatMessage: GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SkillRemovedByGM, player, skill1.ToString(), Name));
                        }
                        else
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableDeleteSkillNotFound), ChatType.Hint);
                        }

                        break;
                    case "SETTIMER":
                        if (!RequireCommandGm(allowTestServer: true)) return;
                        if (parts.Length < 4) return;

                        string key = parts[1];

                        if (!int.TryParse(parts[2], out int seconds)) return;
                        if (!byte.TryParse(parts[3], out byte timerType)) return;

                        SetTimer(key, seconds, timerType);

                        break;
                    case "SETLIGHT":
                        if ((!IsGM) || parts.Length < 2) return;

                        if (!byte.TryParse(parts[1], out byte light)) return;

                        Light = light;

                        Enqueue(GetUpdateInfo());
                        Broadcast(GetUpdateInfo());
                        break;
                    default:
                        break;
                }

                if (GmCommandConfig.IsStandardPlayerCommand(parts[0])) return;
                foreach (string command in Envir.CustomCommands)
                {
                    if (string.Compare(parts[0], command, true) != 0) continue;

                    CallDefaultNPC(DefaultNPCType.CustomCommand, parts[0]);
                }
            }
            else
            {
                message = String.Format("{0}:{1}", MapParameters.HideNames(CurrentMap) ? "?????" : Name, " " + message);

                message = ProcessChatItems(message, null, linkedItems);

                p = new S.ObjectChat { ObjectID = ObjectID, Text = message, Type = ChatType.Normal };

                Enqueue(p);
                Broadcast(p);
            }
        }
        private string ProcessChatItems(string text, List<PlayerObject> recipients, List<ChatItem> chatItems)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains('<')) return text;

            // 只在原文中匹配一次。由服务器确认实物后生成的编号，不再作为玩家输入解析。
            var links = new Dictionary<string, Queue<ChatItem>>(StringComparer.OrdinalIgnoreCase);
            if (chatItems != null)
                foreach (var entry in chatItems)
                {
                    if (entry == null || entry.UniqueID == 0 || string.IsNullOrWhiteSpace(entry.Title) ||
                        entry.Title.Length > Globals.MaxChatLength) continue;
                    if (!links.TryGetValue(entry.Title, out var queue)) links[entry.Title] = queue = new();
                    queue.Enqueue(entry);
                }

            int length = text.Length;
            return RegexFunctions.ChatTags.Replace(text, match =>
            {
                string title = match.Groups[1].Value;
                string plain = title.Contains('/') ? $"＜{title}＞" : match.Value;
                if (!links.TryGetValue(title, out var candidates)) return plain;
                UserItem item = null;
                while (candidates.TryDequeue(out var entry))
                {
                    UserItem[] array = entry.Grid switch
                    {
                        MirGridType.Inventory => Info.Inventory,
                        MirGridType.Storage when CanAccessStorage() => Info.AccountInfo.Storage,
                        MirGridType.HeroInventory when HasHero && HeroSpawned => CurrentHero.Inventory,
                        _ => null
                    };
                    item = array?.FirstOrDefault(candidate => candidate?.UniqueID == entry.UniqueID);
                    if (item?.Info != null) break;
                }
                if (item?.Info == null) return plain;
                string name = item.FriendlyName?.Replace('<', '＜').Replace('>', '＞');
                if (string.IsNullOrWhiteSpace(name)) return plain;
                string replacement = $"<{name}/{item.UniqueID}>";
                if (length - match.Length + replacement.Length > 16000) return plain;
                length += replacement.Length - match.Length;
                if (recipients == null)
                {
                    for (int i = CurrentMap.Players.Count - 1; i >= 0; i--)
                    {
                        PlayerObject player = CurrentMap.Players[i];
                        if (player == this) continue;

                        if (player == null || player.Info == null || player.Node == null) continue;

                        if (Functions.InRange(CurrentLocation, player.CurrentLocation, Globals.DataRange))
                        {
                            player.CheckItem(item);

                            if (!player.Connection.SentChatItem.Contains(item))
                            {
                                player.Enqueue(new S.NewChatItem { Item = item });
                                player.Connection.SentChatItem.Add(item);
                            }
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < recipients.Count; i++)
                    {
                        PlayerObject player = recipients[i];
                        if (player == this) continue;

                        if (player == null || player.Info == null || player.Node == null) continue;

                        player.CheckItem(item);

                        if (!player.Connection.SentChatItem.Contains(item))
                        {
                            player.Enqueue(new S.NewChatItem { Item = item });
                            player.Connection.SentChatItem.Add(item);
                        }
                    }
                }

                if (!Connection.SentChatItem.Contains(item))
                {
                    Enqueue(new S.NewChatItem { Item = item });
                    Connection.SentChatItem.Add(item);
                }
                return replacement;
            });
        }

        public void Turn(MirDirection dir)
        {
            _stepCounter = 0;

            if (CanMove)
            {
                ActionTime = Envir.Time + GetDelayTime(TurnDelay);

                Direction = dir;
                if (CheckMovement(CurrentLocation)) return;

                SafeZoneInfo szi = CurrentMap.GetSafeZone(CurrentLocation);

                if (szi != null)
                {
                    SetBindSafeZone(szi);
                    InSafeZone = true;
                }
                else
                    InSafeZone = false;

                Cell cell = CurrentMap.GetCell(CurrentLocation);

                if (cell != null && cell.Objects != null)
                {
                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        if (cell.Objects[i].Race != ObjectType.Spell) continue;
                        SpellObject ob = (SpellObject)cell.Objects[i];

                        ob.ProcessSpell(this);

                    }
                }

                CancelTradeAndRental();

                Broadcast(new S.ObjectTurn { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });
            }

            Enqueue(new S.UserLocation { Direction = Direction, Location = CurrentLocation });
        }
        public void Harvest(MirDirection dir)
        {
            if (!CanMove)
            {
                Enqueue(new S.UserLocation { Direction = Direction, Location = CurrentLocation });
                return;
            }

            ActionTime = Envir.Time + HarvestDelay;

            Direction = dir;

            Enqueue(new S.UserLocation { Direction = Direction, Location = CurrentLocation });
            Broadcast(new S.ObjectHarvest { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            Point front = Front;
            bool send = false;
            for (int d = 0; d <= 1; d++)
            {
                for (int y = front.Y - d; y <= front.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = front.X - d; x <= front.X + d; x += Math.Abs(y - front.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;
                        if (!CurrentMap.ValidPoint(x, y)) continue;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob.Race != ObjectType.Monster || !ob.Dead || ob.Harvested) continue;

                            if (ob.EXPOwner != null && ob.EXPOwner != this && !IsMember(ob))
                            {
                                send = true;
                                continue;
                            }

                            if (ob.Harvest(this)) return;
                        }
                    }
                }
            }

            if (send)
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoNearbyOwnedCarcasses), ChatType.System);
        }
        private void CompleteQuest(IList<object> data)
        {
            QuestProgressInfo quest = (QuestProgressInfo)data[0];
            QuestAction questAction = (QuestAction)data[1];
            bool ignoreIfComplete = (bool)data[2];

            if (quest == null) return;

            switch (questAction)
            {
                case QuestAction.TimeExpired:
                    {
                        if (ignoreIfComplete && quest.Completed)
                        {
                            return;
                        }

                        AbandonQuest(quest.Info.Index);
                    }
                    break;
            }
        }
        private void CompleteNPC(IList<object> data, DelayedAction action = null)
        {
            using var run = ScriptRun.Resume(this, action);
            uint npcid = (uint)data[0];
            int scriptid = (int)data[1];
            string page = (string)data[2];

            if (Dead && action?.ScriptOrigin != null)
            {
                action.Time = Envir.Time + 1000; // 先留着，复活以后再跑
                action.FlaggedToRemove = false;
                if (!ActionList.Contains(action)) ActionList.Add(action); // 下线前补跑时还在列表里
                return;
            }

            if (Dead && action?.AllowDeadNpc != true) return;

            if (data.Count == 5)
            {
                Map map = (Map)data[3];
                Point coords = (Point)data[4];

                Teleport(map, coords);
            }

            if (scriptid == Envir.QuestMissionNPC.ScriptID && page.Equals(QuestMissionSettings.LoginPage, StringComparison.OrdinalIgnoreCase))
            {
                Envir.QuestMissionNPC.RunQuestMissionLogin(this);
                return;
            }

            // 同一次执行已经停下，排在后面的页也不再跑。脚本已经撤掉的跳过。
            if (page.Length == 0 || action?.ScriptRun?.Stopped == true || !Envir.Scripts.TryGetValue(scriptid, out var script)) return;

            NPCDelayed = true;
            try
            {
                if (data.Count == 4 && data[3] is NPCScript.EtDelay delay)
                    script.CallEtDelay(this, npcid, page, delay);
                else
                    script.Call(this, npcid, page);
            }
            finally { NPCDelayed = false; }
        }
        private UserItem GetBait(int count)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return null;

            UserItem bait = item.Slots[(int)FishingSlot.Bait];

            if (bait == null || bait.Count < count) return null;

            return bait;
        }
        private UserItem GetFishingItem(FishingSlot type)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return null;

            if (item.Slots == null || (uint)type >= (uint)item.Slots.Length) return null;
            UserItem fishingItem = item.Slots[(int)type];

            if (fishingItem == null) return null;

            return fishingItem;
        }
        private void DeleteFishingItem(FishingSlot type)
        {
            UserItem item = Info.Equipment[(int)EquipmentSlot.Weapon];
            if (item == null || item.Info.Type != ItemType.Weapon || !item.Info.IsFishingRod) return;

            UserItem slotItem = Info.Equipment[(int)EquipmentSlot.Weapon].Slots[(int)type];

            Enqueue(new S.DeleteItem { UniqueID = slotItem.UniqueID, Count = 1 });
            Info.Equipment[(int)EquipmentSlot.Weapon].Slots[(int)type] = null;

            Report.ItemChanged(slotItem, 1, 1);
        }
        private void DamagedFishingItem(FishingSlot type, int lossDura)
        {
            UserItem item = GetFishingItem(type);

            if (item != null)
            {
                if (item.CurrentDura <= 0)
                {

                    DeleteFishingItem(type);
                }
                else
                {
                    DamageItem(item, lossDura, true);
                }
            }
        }
        public override bool CheckMovement(Point location)
        {
            if (Envir.Time < MovementTime) return false;

            //Script triggered coords
            for (int s = 0; s < CurrentMap.Info.ActiveCoords.Count; s++)
            {
                Point activeCoord = CurrentMap.Info.ActiveCoords[s];

                if (activeCoord != location) continue;

                CallDefaultNPC(DefaultNPCType.MapCoord, CurrentMap.Info.FileName, activeCoord.X, activeCoord.Y);
            }

            if (Envir.DynamicNpcRoutes.TryMove(this, location)) return true;

            //Map movements
            for (int i = 0; i < CurrentMap.Info.Movements.Count; i++)
            {
                MovementInfo info = CurrentMap.Info.Movements[i];

                if (info.Source != location) continue;

                if (info.NeedHole)
                {
                    Cell cell = CurrentMap.GetCell(location);

                    if (cell.Objects == null ||
                        cell.Objects.Where(ob => ob.Race == ObjectType.Spell).All(ob => ((SpellObject)ob).Spell != Spell.DigOutZombie && ((SpellObject)ob).Spell != Spell.DigOutArmadillo))
                        continue;
                }

                if (info.ConquestIndex > 0)
                {
                    if (MyGuild == null || MyGuild.Conquest == null) continue;
                    if (MyGuild.Conquest.Info.Index != info.ConquestIndex) continue;
                }

                // 副本与模板共用编号，指回本图的连接点必须沿用当前实例。
                Map temp = CurrentMap.DungeonInstance && info.MapIndex == CurrentMap.Info.Index
                    ? CurrentMap : Envir.GetMap(info.MapIndex);
                if (info.NeedMove) //use with ENTERMAP npc command
                {
                    NPCData["NPCMoveMap"] = temp;
                    NPCData["NPCMoveCoord"] = info.Destination;
                    continue;
                }

                if (temp == null || !temp.ValidPoint(info.Destination)) continue;

                CompleteMapMovement(temp, info.Destination, CurrentMap, CurrentLocation);
                return true;
            }

            return false;
        }
        private void CompleteMapMovement(params object[] data)
        {
            if (this == null) return;

            Map temp = (Map)data[0];
            Point destination = (Point)data[1];
            Map checkmap = (Map)data[2];
            Point checklocation = (Point)data[3];

            if (CurrentMap != checkmap || CurrentLocation != checklocation) return;
            if (temp != checkmap && !MapParameters.CanEnter(this, temp))
            {
                Enqueue(new S.UserLocation { Direction = Direction, Location = CurrentLocation });
                return;
            }

            // --- RG pre-gate (deny before leaving source) ---
            if (temp.Info.RequiredGroup && !IsGM)
            {
                int required = Math.Max(2, temp.Info.RequiredGroupSize);
                int have = GroupMembers?.Count ?? 0;
                if (have < required)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustBeInGroupMembers, required), ChatType.System);
                    Enqueue(new S.UserLocation { Direction = Direction, Location = CurrentLocation });
                    return; // stay on source
                }
            }

            // Remember last safe only when dest is non-RG
            if (!temp.Info.RequiredGroup)
            {
                LastValidMap = temp;
                LastValidLocation = destination;
            }

            bool mapChanged = temp != CurrentMap;

            CancelTradeAndRental();
            // Detach after all entry checks have passed.
            if (checkmap != null && checkmap.ValidPoint(checklocation))
            {
                var srcCell = checkmap.GetCell(checklocation);
                if (srcCell != null && srcCell.Objects != null && srcCell.Objects.Contains(this))
                {
                    checkmap.RemoveObject(this);
                    Broadcast(new S.ObjectRemove { ObjectID = ObjectID });
                }
            }

            // Switch to destination
            CurrentMap = temp;
            CurrentLocation = destination;
            CurrentMapIndex = temp.Info.Index;

            CurrentMap.AddObject(this);

            ScriptTriggers.PersonLeftMap(this, checkmap, checklocation);
            MovementTime = Envir.Time + MovementDelay;

            Enqueue(new S.MapChanged
            {
                MapIndex = CurrentMap.Info.Index,
                FileName = CurrentMap.Info.FileName,
                Title = CurrentMap.Info.GameTitle,
                Weather = CurrentMap.CurrentWeather,
                MiniMap = CurrentMap.Info.MiniMap,
                BigMap = CurrentMap.Info.BigMap,
                Lights = WeatherCycle.Current.MapLight(CurrentMap.Info.Light),
                Location = CurrentLocation,
                Direction = Direction,
                MapDarkLight = CurrentMap.Info.MapDarkLight,
                Music = CurrentMap.Info.Music
            });

            if (RidingMount) RefreshMount();

            GetObjects();

            // Safe-zone / bind update
            SafeZoneInfo szi = CurrentMap.GetSafeZone(CurrentLocation);
            if (szi != null)
            {
                SetBindSafeZone(szi);
                InSafeZone = true;
            }
            else InSafeZone = false;

            // Entry rules (includes NoPets)
            if (mapChanged)
            {
                OnParameterMapEnter();
                ApplyMapEntryRules(mapChanged);
            }

            GetPlayerLocation();

            // --- RG immediate enforcement on landing ---
            if (MapHasGroupRequirement(CurrentMap) && !IsValidForGroupRequiredMap())
            {
                ForceLeaveGroupRequiredMap();
            }

            // Relationship & conquest hooks
            if (Info.Married != 0)
            {
                CharacterInfo lover = Envir.Partner(Info, mentor: false);
                PlayerObject ply = Envir.GetPlayer(lover?.Name);
                if (ply != null) ply.GetRelationship(false);
            }

            CheckConquest(true);
        }
        public bool TeleportEscape(int attempts)
        {
            Map temp = Envir.GetMap(BindMapIndex);
            if (temp == null) return false;

            for (int i = 0; i < attempts; i++)
            {
                Point location = new Point(BindLocation.X + Envir.Random.Next(-100, 100),
                                           BindLocation.Y + Envir.Random.Next(-100, 100));

                if (Teleport(temp, location)) return true;
            }

            return false;
        }
        public override bool MagicTeleport(UserMagic magic)
        {
            Map temp = Envir.GetMap(BindMapIndex);
            if (temp == null) return false;
            int mapSizeX = temp.Width / (magic.Level + 1);
            int mapSizeY = temp.Height / (magic.Level + 1);

            for (int i = 0; i < 200; i++)
            {
                Point location = new Point(BindLocation.X + Envir.Random.Next(-mapSizeX, mapSizeX),
                                     BindLocation.Y + Envir.Random.Next(-mapSizeY, mapSizeY));

                if (Teleport(temp, location)) return true;
            }

            return false;
        }

        public override bool IsAttackTarget(HumanObject attacker)
        {
            if (attacker == null || attacker.Node == null || Node == null) return false; //有一边已经下线
            if (attacker.Race == ObjectType.Hero) attacker = ((HeroObject)attacker).Owner;
            if (Dead || InSafeZone || attacker.InSafeZone || attacker == this || GMGameMaster) return false;
            if (CurrentMap.Info.NoFight) return false;
            if (DuelArena.IsArena(CurrentMap)) return DuelArena.CanFight(attacker, this);
            if (MapParameters.FreeForAll(CurrentMap)) return true;
            if (attacker is PlayerObject actor && LevelProtected(actor)) return false;

            switch (attacker.AMode)
            {
                case AttackMode.All:
                    return true;
                case AttackMode.Group:
                    return GroupMembers == null || !GroupMembers.Contains(attacker);
                case AttackMode.Guild:
                    return MyGuild == null || MyGuild != attacker.MyGuild;
                case AttackMode.EnemyGuild:
                    return MyGuild != null && MyGuild.IsEnemy(attacker.MyGuild);
                case AttackMode.Peace:
                    return false;
                case AttackMode.RedBrown:
                    return PKRules.IsRed(PKPoints) || Envir.Time < BrownTime;
            }

            return true;
        }
        public override bool IsAttackTarget(MonsterObject attacker)
        {
            if (attacker == null || attacker.Node == null || Node == null) return false; //有一边已经下线
            if (GomSlaveRest.GetAttackRate(attacker, human: true) == 0) return false;
            if (Dead || attacker.Master == this || GMGameMaster) return false;
            if (attacker.Master is HumanObject { Node: null }) return false; //主人已经下线
            if (attacker.Info.AI == 6 || attacker.Info.AI == 58 || attacker.Info.AI == 113) return PKRules.IsRed(PKPoints);
            if (attacker.Master == null) return true;
            if (InSafeZone || attacker.InSafeZone || attacker.Master.InSafeZone) return false;
            if (DuelArena.IsArena(CurrentMap)) return DuelArena.CanFight(attacker.Master, this);
            if (attacker.Master is PlayerObject owner && LevelProtected(owner)) return false;

            if (LastHitter != attacker.Master && attacker.Master.LastHitter != this)
            {
                bool target = false;

                for (int i = 0; i < attacker.Master.Pets.Count; i++)
                {
                    if (attacker.Master.Pets[i].Target != this) continue;

                    target = true;
                    break;
                }

                if (!target)
                    return false;
            }

            switch (attacker.Master.AMode)
            {
                case AttackMode.All:
                    return true;
                case AttackMode.Group:
                    return GroupMembers == null || !GroupMembers.Contains(attacker.Master);
                case AttackMode.Guild:
                    return true;
                case AttackMode.EnemyGuild:
                    return false;
                case AttackMode.Peace:
                    return false;
                case AttackMode.RedBrown:
                    return PKRules.IsRed(PKPoints) || Envir.Time < BrownTime;
            }

            return true;
        }
        public override bool IsFriendlyTarget(HumanObject ally)
        {
            if (ally == this) return true;
            if (ally == null || ally.Node == null || Node == null) return false; //有一边已经下线
            if (ally == Hero) return true;

            switch (ally.AMode)
            {
                case AttackMode.Group:
                    return GroupMembers != null && GroupMembers.Contains(ally);
                case AttackMode.RedBrown:
                    return !PKRules.IsRed(PKPoints) & Envir.Time > BrownTime;
                case AttackMode.Guild:
                    return MyGuild != null && MyGuild == ally.MyGuild;
                case AttackMode.EnemyGuild:
                    return MyGuild != null && !MyGuild.IsEnemy(ally.MyGuild);
                case AttackMode.All:
                    return false;
            }
            return true;
        }
        public override bool IsFriendlyTarget(MonsterObject ally)
        {
            if (ally.Race != ObjectType.Monster) return false;
            if (ally.Master == null || ally.Master.Node == null) return false;

            switch (ally.Master.Race)
            {
                case ObjectType.Player:
                    if (!ally.Master.IsFriendlyTarget(this)) return false;
                    break;
                case ObjectType.Monster:
                    return false;
            }

            return true;
        }
        protected override void UpdateLooks(short OldLooks_Weapon)
        {
            base.UpdateLooks(OldLooks_Weapon);

            if (Globals.FishingRodShapes.Contains(OldLooks_Weapon) != Globals.FishingRodShapes.Contains(Looks_Weapon))
            {
                Enqueue(GetFishInfo());
            }
        }
        public override Packet GetInfo()
        {
            //should never use this but i leave it in for safety
            if (Observer) return null;

            bool anonymous = MapParameters.FreeForAll(CurrentMap);
            bool hideNames = anonymous || CurrentMap.Info.NoNames;
            string gName = "";
            string conquest = "";
            if (MyGuild != null)
            {
                gName = MyGuild.Name;
                if (MyGuild.Conquest != null)
                {
                    conquest = "[" + MyGuild.Conquest.Info.Name + "]";
                    gName = gName + conquest;
                }

            }

            return new S.ObjectPlayer
            {
                ObjectID = ObjectID,
                HeadIcons = _headIcons != null && CanShowHeadIcons ? _headIcons : null,
                Name = hideNames ? "?????" : Name,
                NameColour = NameColour,
                GuildName = anonymous ? string.Empty : hideNames ? "?????" : gName,
                GuildRankName = anonymous ? string.Empty : hideNames ? "?????" : MyGuildRank != null ? MyGuildRank.Name : "",
                Class = Class,
                Gender = Gender,
                Level = Level,
                Location = CurrentLocation,
                Direction = Direction,
                Hair = Hair,
                Weapon = VisibleEquipmentShape(EquipmentSlot.Weapon, Looks_Weapon),
                WeaponEffect = Looks_WeaponEffect,
                Armour = VisibleEquipmentShape(EquipmentSlot.Armour, Looks_Armour),
                Light = Light,
                Poison = CurrentPoison,
                Dead = Dead,
                Hidden = Hidden,
                Effect = HasBuff(BuffType.MagicShield, out _) ? SpellEffect.MagicShieldUp : HasBuff(BuffType.ElementalBarrier, out _) ? SpellEffect.ElementalBarrierUp : SpellEffect.None,
                WingEffect = Looks_Wings,
                MountType = Mount.MountType,
                RidingMount = RidingMount,
                Fishing = Fishing,

                TransformType = TransformType,

                ElementOrbEffect = (uint)GetElementalOrbCount(),
                ElementOrbLvl = (uint)ElementsLevel,
                ElementOrbMax = (uint)Settings.OrbsExpList[Settings.OrbsExpList.Count - 1],

                Buffs = Buffs.Where(d => d.Info.Visible).Select(e => e.Type).ToList(),

                LevelEffects = LevelEffects,

                RebirthLevel = anonymous ? (byte)0 : ExtraRebirthTag,
                TitleIndex = hideNames ? (short)0 : ExtraTitleIndex,
                TitleName = hideNames ? string.Empty : ExtraTitleName,
                TitleColour = ExtraTitleColour,
                RankName = RankNameForDisplay(hideNames),
            };
        }
        public void EquipSlotItem(MirGridType grid, ulong id, int to, MirGridType gridTo, ulong idTo)
        {
            S.EquipSlotItem p = new S.EquipSlotItem { Grid = grid, UniqueID = id, To = to, GridTo = gridTo, Success = false };

            UserItem item = null;

            switch (gridTo)
            {
                case MirGridType.Mount:
                    item = Info.Equipment[(int)EquipmentSlot.Mount];
                    break;
                case MirGridType.Fishing:
                    item = Info.Equipment[(int)EquipmentSlot.Weapon];
                    break;
                case MirGridType.Socket:
                    UserItem temp2;
                    for (int i = 0; i < Info.Equipment.Length; i++)
                    {
                        temp2 = Info.Equipment[i];
                        if (temp2 == null || temp2.UniqueID != idTo) continue;
                        item = temp2;
                        break;
                    }
                    for (int i = 0; i < Info.Inventory.Length; i++)
                    {
                        temp2 = Info.Inventory[i];
                        if (temp2 == null || temp2.UniqueID != idTo) continue;
                        item = temp2;
                        break;
                    }
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            if (item == null || item.Slots == null)
            {
                Enqueue(p);
                return;
            }

            if (gridTo == MirGridType.Fishing && !item.Info.IsFishingRod)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= item.Slots.Length)
            {
                Enqueue(p);
                return;
            }

            if (item.Slots[to] != null)
            {
                Enqueue(p);
                return;
            }

            //装上去就要跟着归还，只放行钓鱼用的耗材
            bool rented = item.RentalInformation?.BindingFlags.HasFlag(BindMode.DontUpgrade) == true;
            if (rented && gridTo != MirGridType.Fishing)
            {
                ReceiveChat("租来的装备不能往里镶东西。", ChatType.System);
                Enqueue(p);
                return;
            }

            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }

                    array = Account.Storage;
                    break;
                default:
                    Enqueue(p);
                    return;
            }


            int index = -1;
            UserItem temp = null;

            for (int i = 0; i < array.Length; i++)
            {
                temp = array[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (temp == null || index == -1)
            {
                Enqueue(p);
                return;
            }

            if (grid == MirGridType.Storage && !Account.IsValidStorageIndex(index))
            {
                Enqueue(p);
                return;
            }

            ItemType requiredSlotType = gridTo switch
            {
                MirGridType.Mount => (MountSlot)to switch
                {
                    MountSlot.Reins => ItemType.Reins,
                    MountSlot.Bells => ItemType.Bells,
                    MountSlot.Saddle => ItemType.Saddle,
                    MountSlot.Ribbon => ItemType.Ribbon,
                    MountSlot.Mask => ItemType.Mask,
                    _ => ItemType.Nothing
                },
                MirGridType.Fishing => (FishingSlot)to switch
                {
                    FishingSlot.Hook => ItemType.Hook,
                    FishingSlot.Float => ItemType.Float,
                    FishingSlot.Bait => ItemType.Bait,
                    FishingSlot.Finder => ItemType.Finder,
                    FishingSlot.Reel => ItemType.Reel,
                    _ => ItemType.Nothing
                },
                _ => ItemType.Socket
            };

            if (requiredSlotType == ItemType.Nothing || temp.Info.Type != requiredSlotType ||
                temp == item || temp.RentalInformation != null ||
                (gridTo == MirGridType.Socket && (item.Info.IsFishingRod || item.Info.Type == ItemType.Mount ||
                 (byte)item.Info.Type < 1 || (byte)item.Info.Type > (byte)ItemType.Torch ||
                 item.Info.Bind.HasFlag(BindMode.DontUpgrade))))
            {
                Enqueue(p);
                return;
            }

            if ((item.Info.IsFishingRod || item.Info.Type == ItemType.Mount) && temp.Info.Type == ItemType.Socket)
            {
                Enqueue(p);
                return;
            }

            if (gridTo == MirGridType.Socket && temp.Info.Type != ItemType.Socket)
            {
                Enqueue(p);
                return;
            }

            if (ItemInstanceStore.BoundElsewhere(temp, this) ||
                (temp.SoulBoundId != -1) && (temp.SoulBoundId != Info.Index))
            {
                Enqueue(p);
                return;
            }

            if (CanUseItem(temp))
            {
                if (temp.Info.NeedIdentify && !temp.Identified)
                {
                    temp.Identified = true;
                    Enqueue(new S.RefreshItem { Item = temp });
                }

                switch (temp.Info.Type == ItemType.Socket ? temp.Info.Shape : 0)
                {
                    case 1:
                        if (item.Info.Type != ItemType.Weapon)
                        {
                            Enqueue(p);
                            return;
                        }
                        break;
                    case 2:
                        if (item.Info.Type != ItemType.Armour)
                        {
                            Enqueue(p);
                            return;
                        }
                        break;
                    case 3:
                        if (item.Info.Type != ItemType.Ring && item.Info.Type != ItemType.Bracelet && item.Info.Type != ItemType.Necklace)
                        {
                            Enqueue(p);
                            return;
                        }
                        break;
                }

                //if ((temp.Info.BindOnEquip) && (temp.SoulBoundId == -1))
                //{
                //    temp.SoulBoundId = Info.Index;
                //    Enqueue(new S.RefreshItem { Item = temp });
                //}
                //if (UnlockCurse && Info.Equipment[to].Cursed)
                //    UnlockCurse = false;

                item.Slots[to] = temp;
                array[index] = null;

                p.Success = true;
                Enqueue(p);
                RefreshStats();
                if (rented) ReceiveChat("鱼竿是租来的，装上的配件到期一起归物主。", ChatType.System);

                Report.ItemMoved(temp, grid, gridTo, index, to);

                return;
            }

            Enqueue(p);
        }
        public void RemoveItem(MirGridType grid, ulong id, int to)
        {
            S.RemoveItem p = new S.RemoveItem { Grid = grid, UniqueID = id, To = to, Success = false };
            UserItem[] toArray, fromArray;
            MirGridType fromGrid;
            switch (grid)
            {
                case MirGridType.Inventory:
                    toArray = Info.Inventory;
                    fromArray = Info.Equipment;
                    fromGrid = MirGridType.Equipment;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!Account.IsValidStorageIndex(to))
                    {
                        Enqueue(p);
                        return;
                    }

                    toArray = Account.Storage;
                    fromArray = Info.Equipment;
                    fromGrid = MirGridType.Equipment;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    toArray = CurrentHero.Inventory;
                    fromArray = CurrentHero.Equipment;
                    fromGrid = MirGridType.HeroEquipment;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            if (to < 0 || to >= toArray.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = null;
            int index = -1;

            for (int i = 0; i < fromArray.Length; i++)
            {
                temp = fromArray[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (temp == null || index == -1)
            {
                Enqueue(p);
                return;
            }

            if (temp.Cursed && !UnlockCurse)
            {
                Enqueue(p);
                return;
            }

            if (temp.WeddingRing != -1)
            {
                Enqueue(p);
                return;
            }

            if (grid == MirGridType.Storage &&
                (ItemInstanceStore.Blocks(temp, S.InstanceItemRestrictions.Store) ||
                 temp.Info.Bind.HasFlag(BindMode.DontStore) ||
                 (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))))
            {
                Enqueue(p);
                return;
            }

            if (!CanRemoveItem(grid, temp))
            {
                Enqueue(p);
                return;
            }

            //拦截触发点：脱装备前，脚本可以不让脱（claude/script-triggers）
            if (fromGrid == MirGridType.Equipment && toArray[to] == null &&
                (!ScriptTriggers.BeforeTakeOff(this, temp, index) || fromArray[index] != temp || toArray[to] != null))
            {
                Enqueue(p);
                return;
            }

            if (temp.Cursed)
                UnlockCurse = false;

            if (toArray[to] == null)
            {
                fromArray[index] = null;

                toArray[to] = temp;
                p.Success = true;
                Enqueue(p);
                if (grid == MirGridType.HeroInventory)
                {
                    Hero.RefreshStats();
                    Hero.Broadcast(GetUpdateInfo());
                }
                else
                {
                    RefreshStats();
                    Broadcast(GetUpdateInfo());
                }

                Report.ItemMoved(temp, fromGrid, grid, index, to);

                if (fromGrid == MirGridType.Equipment) ScriptTriggers.OnUnequip(this, temp, index); //脚本触发（feature-script-vars）

                return;
            }

            Enqueue(p);
        }
        public void RemoveSlotItem(MirGridType grid, ulong id, int to, MirGridType gridTo, ulong idFrom)
        {
            S.RemoveSlotItem p = new S.RemoveSlotItem { Grid = grid, UniqueID = id, To = to, GridTo = gridTo, Success = false };
            UserItem[] array;
            switch (gridTo)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!Account.IsValidStorageIndex(to))
                    {
                        Enqueue(p);
                        return;
                    }

                    array = Account.Storage;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            if (to < 0 || to >= array.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = null;
            UserItem slotTemp = null;
            int index = -1;

            switch (grid)
            {
                case MirGridType.Mount:
                    temp = Info.Equipment[(int)EquipmentSlot.Mount];
                    break;
                case MirGridType.Fishing:
                    temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                    break;
                case MirGridType.Socket:
                    UserItem temp2;
                    for (int i = 0; i < Info.Equipment.Length; i++)
                    {
                        temp2 = Info.Equipment[i];
                        if (temp2 == null || temp2.UniqueID != idFrom) continue;
                        temp = temp2;
                        break;
                    }
                    for (int i = 0; i < Info.Inventory.Length; i++)
                    {
                        temp2 = Info.Inventory[i];
                        if (temp2 == null || temp2.UniqueID != idFrom) continue;
                        temp = temp2;
                        break;
                    }
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            if (temp == null || temp.Slots == null)
            {
                Enqueue(p);
                return;
            }

            if (grid == MirGridType.Fishing && !temp.Info.IsFishingRod)
            {
                Enqueue(p);
                return;
            }

            for (int i = 0; i < temp.Slots.Length; i++)
            {
                slotTemp = temp.Slots[i];
                if (slotTemp == null || slotTemp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (slotTemp == null || index == -1)
            {
                Enqueue(p);
                return;
            }

            if (slotTemp.Cursed && !UnlockCurse)
            {
                Enqueue(p);
                return;
            }

            if (slotTemp.WeddingRing != -1)
            {
                Enqueue(p);
                return;
            }

            //租来的装备要连镶嵌一起还
            if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
            {
                ReceiveChat("租来的装备不能拆。", ChatType.System);
                Enqueue(p);
                return;
            }

            if (!CanRemoveItem(gridTo, slotTemp))
            {
                Enqueue(p);
                return;
            }

            if (gridTo == MirGridType.Storage &&
                (ItemInstanceStore.Blocks(slotTemp, S.InstanceItemRestrictions.Store) ||
                 slotTemp.Info.Bind.HasFlag(BindMode.DontStore) ||
                 (slotTemp.RentalInformation != null && slotTemp.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))))
            {
                Enqueue(p);
                return;
            }

            if (array[to] == null)
            {
                temp.Slots[index] = null;
                if (slotTemp.Cursed)
                    UnlockCurse = false;

                array[to] = slotTemp;
                p.Success = true;
                Enqueue(p);
                RefreshStats();
                Broadcast(GetUpdateInfo());

                Report.ItemMoved(temp, grid, gridTo, index, to);

                return;
            }

            Enqueue(p);
        }
        internal void SortInventory()
        {
            if (TradePartner != null)
            {
                ReceiveChat("请结束交易后再整理背包。", ChatType.System);
                return;
            }

            var inventory = Info.Inventory;
            var items = inventory.Skip(BeltSize).Where(item => item != null)
                .OrderBy(item => item.Info.Type)
                .ThenBy(item => item.ItemIndex)
                .ThenBy(item => item.UniqueID)
                .ToArray();

            for (int i = 0; i < items.Length; i++)
            {
                int target = BeltSize + i;
                if (inventory[target] == items[i]) continue;

                int from = Array.IndexOf(inventory, items[i], target + 1);
                if (from >= 0) MoveItem(MirGridType.Inventory, from, target);
            }

            ReceiveChat("背包已整理。", ChatType.System);
        }

        public void MoveItem(MirGridType grid, int from, int to)
        {
            S.MoveItem p = new S.MoveItem { Grid = grid, From = from, To = to, Success = false };
            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }

                    if (!Account.IsValidStorageIndex(to) || !Account.IsValidStorageIndex(from))
                    {
                        Enqueue(p);
                        return;
                    }

                    array = Account.Storage;
                    break;
                case MirGridType.Trade:
                    array = Info.Trade;
                    TradeItem();
                    break;
                case MirGridType.Refine:
                    array = Info.Refine;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    array = CurrentHero.Inventory;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            if (from >= 0 && to >= 0 && from < array.Length && to < array.Length)
            {
                if (array[from] == null)
                {
                    Report.ItemError(grid, grid, from, to);
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemMoveErrorReport), ChatType.System);
                    Enqueue(p);
                    return;
                }

                UserItem i = array[to];
                array[to] = array[from];

                Report.ItemMoved(array[to], grid, grid, from, to);

                array[from] = i;

                Report.ItemMoved(array[from], grid, grid, to, from);

                p.Success = true;
                Enqueue(p);
                return;
            }

            Enqueue(p);
        }
        public void StoreItem(int from, int to)
        {
            S.StoreItem p = new S.StoreItem { From = from, To = to, Success = false };

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
            {
                Enqueue(p);
                return;
            }
            NPCObject ob = null;
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                ob = CurrentMap.NPCs[i];
                break;
            }

            if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
            {
                Enqueue(p);
                return;
            }

            if (!CanAccessStorage())
            {
                Enqueue(p);
                return;
            }

            if (from < 0 || from >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Account.Storage.Length)
            {
                Enqueue(p);
                return;
            }

            if (!Account.IsValidStorageIndex(to))
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Inventory[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (ItemInstanceStore.Blocks(temp, S.InstanceItemRestrictions.Store) ||
                temp.Info.Bind.HasFlag(BindMode.DontStore))
            {
                Enqueue(p);
                return;
            }

            if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))
            {
                Enqueue(p);
                return;
            }

            if (Account.Storage[to] == null)
            {
                Account.Storage[to] = temp;
                Info.Inventory[from] = null;
                RefreshBagWeight();

                Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.Storage, from, to);
                ScriptTriggers.StorageEvent(this, "StoreItem", temp, from, to);

                p.Success = true;
                Enqueue(p);
                return;
            }
            Enqueue(p);
        }
        public void TakeBackItem(int from, int to)
        {
            S.TakeBackItem p = new S.TakeBackItem { From = from, To = to, Success = false };

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
            {
                Enqueue(p);
                return;
            }
            NPCObject ob = null;
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                ob = CurrentMap.NPCs[i];
                break;
            }

            if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
            {
                Enqueue(p);
                return;
            }

            if (!CanAccessStorage())
            {
                Enqueue(p);
                return;
            }

            if (from < 0 || from >= Account.Storage.Length)
            {
                Enqueue(p);
                return;
            }

            if (!Account.IsValidStorageIndex(from))
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Account.Storage[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (Info.Inventory[to] == null)
            {
                Info.Inventory[to] = temp;
                Account.Storage[from] = null;

                Report.ItemMoved(temp, MirGridType.Storage, MirGridType.Inventory, from, to);
                ScriptTriggers.StorageEvent(this, "TakeBackItem", temp, from, to);

                p.Success = true;
                RefreshBagWeight();
                Enqueue(p);

                return;
            }
            Enqueue(p);
        }
        public void EquipItem(MirGridType grid, ulong id, int to)
        {
            S.EquipItem p = new S.EquipItem { Grid = grid, UniqueID = id, To = to, Success = false };

            if ((grid == MirGridType.Inventory || grid == MirGridType.Storage) && Fishing)
            {
                Enqueue(p);
                return;
            }

            UserItem[] toArray = null;
            MirGridType toGrid = MirGridType.Equipment;
            HumanObject actor = this;
            switch (grid)
            {
                case MirGridType.Inventory:
                case MirGridType.Storage:
                    toArray = Info.Equipment;
                    break;
                case MirGridType.HeroInventory:
                    if (HasHero && HeroSpawned && !Hero.Dead)
                    {
                        toArray = CurrentHero.Equipment;
                        toGrid = MirGridType.HeroEquipment;
                        actor = Hero;
                    }
                    break;
            }

            if (toArray == null || to < 0 || to >= toArray.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }
                    array = Account.Storage;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    array = CurrentHero.Inventory;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            int index = -1;
            UserItem temp = null;

            for (int i = 0; i < array.Length; i++)
            {
                temp = array[i];
                if (temp == null || temp.UniqueID != id) continue;
                index = i;
                break;
            }

            if (temp == null || index == -1)
            {
                Enqueue(p);
                return;
            }

            if ((toArray[to] != null) && (toArray[to].Cursed) && (!UnlockCurse))
            {
                Enqueue(p);
                return;
            }

            if (grid == MirGridType.Storage)
            {
                if (!Account.IsValidStorageIndex(index))
                {
                    Enqueue(p);
                    return;
                }
            }

            if (ItemInstanceStore.BoundElsewhere(temp, this) ||
                (temp.SoulBoundId != -1) && (temp.SoulBoundId != Info.Index))
            {
                Enqueue(p);
                return;
            }

            if (toArray[to] != null)
                if (toArray[to].WeddingRing != -1)
                {
                    Enqueue(p);
                    return;
                }
            if (grid == MirGridType.Storage && toArray[to] != null &&
                (ItemInstanceStore.Blocks(toArray[to], S.InstanceItemRestrictions.Store) ||
                 toArray[to].Info.Bind.HasFlag(BindMode.DontStore) ||
                 (toArray[to].RentalInformation != null && toArray[to].RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))))
            {
                Enqueue(p);
                return;
            }

            if (actor.CanEquipItem(temp, to))
            {
                //拦截触发点：穿装备前、换下的那件脱下前，脚本可以不让（claude/script-triggers）
                if (toGrid == MirGridType.Equipment)
                {
                    UserItem old = toArray[to];
                    if ((old != null && !ScriptTriggers.BeforeTakeOff(this, old, to)) || !ScriptTriggers.BeforeTakeOn(this, temp, to) ||
                        array[index] != temp || toArray[to] != old) //脚本里动了背包或身上，这次不穿
                    {
                        Enqueue(p);
                        return;
                    }
                }

                if (temp.Info.NeedIdentify && !temp.Identified)
                {
                    temp.Identified = true;
                    Enqueue(new S.RefreshItem { Item = temp });
                }
                if ((temp.Info.Bind.HasFlag(BindMode.BindOnEquip)) && (temp.SoulBoundId == -1))
                {
                    temp.SoulBoundId = Info.Index;
                    Enqueue(new S.RefreshItem { Item = temp });
                }

                if ((toArray[to] != null) && (toArray[to].Cursed) && (UnlockCurse))
                    UnlockCurse = false;

                array[index] = toArray[to];

                Report.ItemMoved(temp, toGrid, grid, to, index, "RemoveItem");

                toArray[to] = temp;

                Report.ItemMoved(temp, grid, toGrid, index, to);

                p.Success = true;
                Enqueue(p);
                if (toGrid == MirGridType.HeroEquipment)
                    Hero.RefreshStats();
                else
                    RefreshStats();

                if (toGrid == MirGridType.Equipment) //脚本触发（feature-script-vars）
                {
                    if (array[index] != null) ScriptTriggers.OnUnequip(this, array[index], to);
                    ScriptTriggers.OnEquip(this, temp, to);
                }

                //Broadcast(GetUpdateInfo());
                return;
            }
            Enqueue(p);
        }
        public void TakeBackHeroItem(int from, int to)
        {
            S.TakeBackHeroItem p = new S.TakeBackHeroItem { From = from, To = to, Success = false };

            if (!HasHero || !HeroSpawned || Hero.Dead)
            {
                Enqueue(p);
                return;
            }

            if (from < 0 || from >= CurrentHero.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = CurrentHero.Inventory[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (Info.Inventory[to] == null)
            {
                Info.Inventory[to] = temp;
                CurrentHero.Inventory[from] = null;

                Report.ItemMoved(temp, MirGridType.HeroInventory, MirGridType.Inventory, from, to);

                p.Success = true;
                RefreshBagWeight();
                Hero.RefreshBagWeight();
                Enqueue(p);

                return;
            }
            Enqueue(p);
        }
        public void TransferHeroItem(int from, int to)
        {
            S.TransferHeroItem p = new S.TransferHeroItem { From = from, To = to, Success = false };

            if (!HasHero || !HeroSpawned || Hero.Dead)
            {
                Enqueue(p);
                return;
            }

            if (from < 0 || from >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= CurrentHero.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Inventory[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (temp.Info.Bind.HasFlag(BindMode.NoHero) ||
                (temp.RentalInformation != null && temp.RentalInformation.BindingFlags != BindMode.None))
            {
                Enqueue(p);
                return;
            }

            if (temp.Weight + Hero.CurrentBagWeight > Hero.Stats[Stat.BagWeight])
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TooHeavyToTransfer), ChatType.System);
                Enqueue(p);
                return;
            }

            if (CurrentHero.Inventory[to] == null)
            {
                CurrentHero.Inventory[to] = temp;
                Info.Inventory[from] = null;

                Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.HeroInventory, from, to);

                p.Success = true;
                RefreshBagWeight();
                Hero.RefreshBagWeight();
                Enqueue(p);

                return;
            }
            Enqueue(p);
        }
        public override void UseItem(ulong id)
        {
            S.UseItem p = new S.UseItem { UniqueID = id, Grid = MirGridType.Inventory, Success = false };

            UserItem item = null;
            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                item = Info.Inventory[i];
                if (item == null || item.UniqueID != id) continue;
                index = i;
                break;
            }

            if (item == null || index == -1 || ItemInstanceStore.AdditionalBindingMismatch(item, this) || !CanUseItem(item) || ScriptForbids(ScriptBan.UseItem))
            {
                Enqueue(p);
                return;
            }

            if (Dead && !(item.Info.Type == ItemType.Scroll && item.Info.Shape == 6))
            {
                Enqueue(p);
                return;
            }

            var beforeUseMap = CurrentMap;
            if (!ScriptTriggers.BeforePersonUseItem(this, item, index) || Info.Inventory[index] != item ||
                beforeUseMap != CurrentMap && !CanUseItem(item))
            {
                Enqueue(p);
                return;
            }

            switch (item.Info.Type)
            {
                case ItemType.Potion:
                    switch (item.Info.Shape)
                    {
                        case 0: //NormalPotion
                            PotHealthAmount = (ushort)Math.Min(ushort.MaxValue, PotHealthAmount + item.Info.Stats[Stat.HP]);
                            PotManaAmount = (ushort)Math.Min(ushort.MaxValue, PotManaAmount + item.Info.Stats[Stat.MP]);
                            break;
                        case 1: //SunPotion
                            ChangeHP(item.Info.Stats[Stat.HP]);
                            ChangeMP(item.Info.Stats[Stat.MP]);
                            break;
                        case 2: //MysteryWater
                            if (UnlockCurse)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanAlreadyUnequipCursedItem), ChatType.Hint);
                                Enqueue(p);
                                return;
                            }
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanNowUnequipCursedItem), ChatType.Hint);
                            UnlockCurse = true;
                            break;
                        case 3: //Buff
                            {
                                int time = item.Info.Durability;

                                if (item.GetTotal(Stat.MaxDC) > 0 || item.GetTotal(Stat.MinDC) > 0)
                                    AddBuff(BuffType.Impact, this, (long)time * Settings.Minute, new Stats { [Stat.MaxDC] = item.GetTotal(Stat.MaxDC), [Stat.MinDC] = item.GetTotal(Stat.MinDC) });

                                if (item.GetTotal(Stat.MaxMC) > 0 || item.GetTotal(Stat.MinMC) > 0)
                                    AddBuff(BuffType.Magic, this, (long)time * Settings.Minute, new Stats { [Stat.MaxMC] = item.GetTotal(Stat.MaxMC), [Stat.MinMC] = item.GetTotal(Stat.MinMC) });

                                if (item.GetTotal(Stat.MaxSC) > 0 || item.GetTotal(Stat.MinSC) > 0)
                                    AddBuff(BuffType.Taoist, this, (long)time * Settings.Minute, new Stats { [Stat.MaxSC] = item.GetTotal(Stat.MaxSC), [Stat.MinSC] = item.GetTotal(Stat.MinSC) });

                                if (item.GetTotal(Stat.AttackSpeed) > 0)
                                    AddBuff(BuffType.Storm, this, (long)time * Settings.Minute, new Stats { [Stat.AttackSpeed] = item.GetTotal(Stat.AttackSpeed) });

                                if (item.GetTotal(Stat.HP) > 0)
                                    AddBuff(BuffType.HealthAid, this, (long)time * Settings.Minute, new Stats { [Stat.HP] = item.GetTotal(Stat.HP) });

                                if (item.GetTotal(Stat.MP) > 0)
                                    AddBuff(BuffType.ManaAid, this, (long)time * Settings.Minute, new Stats { [Stat.MP] = item.GetTotal(Stat.MP) });

                                if (item.GetTotal(Stat.MaxAC) > 0 || item.GetTotal(Stat.MinAC) > 0)
                                    AddBuff(BuffType.Defence, this, (long)time * Settings.Minute, new Stats { [Stat.MaxAC] = item.GetTotal(Stat.MaxAC), [Stat.MinAC] = item.GetTotal(Stat.MinAC) });

                                if (item.GetTotal(Stat.MaxMAC) > 0 || item.GetTotal(Stat.MinMAC) > 0)
                                    AddBuff(BuffType.MagicDefence, this, (long)time * Settings.Minute, new Stats { [Stat.MaxMAC] = item.GetTotal(Stat.MaxMAC), [Stat.MinMAC] = item.GetTotal(Stat.MinMAC) });

                                if (item.GetTotal(Stat.BagWeight) > 0)
                                    AddBuff(BuffType.BagWeight, this, (long)time * Settings.Minute, new Stats { [Stat.BagWeight] = item.GetTotal(Stat.BagWeight) });
                            }
                            break;
                        case 4: //Exp
                            {
                                int time = item.Info.Durability;
                                AddBuff(BuffType.Exp, this, (long)Settings.Minute * time, new Stats { [Stat.ExpRatePercent] = item.GetTotal(Stat.Luck) });
                            }
                            break;
                        case 5: //Drop
                            {
                                int time = item.Info.Durability;
                                AddBuff(BuffType.Drop, this, (long)Settings.Minute * time, new Stats { [Stat.ItemDropRatePercent] = item.GetTotal(Stat.Luck) });
                            }
                            break;
                    }
                    break;
                case ItemType.Scroll:
                    UserItem temp;
                    switch (item.Info.Shape)
                    {
                        case 0: //DE
                            if (!TeleportEscape(20))
                            {
                                Enqueue(p);
                                return;
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            break;
                        case 1: //TT
                            var home = DungeonSystem.TownDestination(this, out Point homeLocation);
                            if ((home == null || !home.ValidPoint(homeLocation)) &&
                                WorldCoordinateRules.TryEmergency(this, out Map emergencyMap, out Point emergencyLocation))
                            {
                                home = emergencyMap;
                                homeLocation = emergencyLocation;
                            }
                            if (home == null || !ScriptTriggers.BeforeSocialEvent(this, "ConfirmMove", ("NEWMAP", home.Info.FileName), ("MOVETYPE", "回城卷")) ||
                                !RequestEtTeleport(home, homeLocation, "回城卷", stillEligible: () => !Dead && Info.Inventory[index] == item))
                            {
                                Enqueue(p);
                                return;
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            break;
                        case ItemInfo.RandomStoneShape:
                            if (item.Count != 1 || item.CurrentDura == 0 || item.CurrentDura > item.MaxDura)
                            {
                                ReceiveChat("随机传送石的数量或次数不对，原物已保留。", ChatType.Hint);
                                Enqueue(p);
                                return;
                            }
                            goto case 2;
                        case 2: //RT
                            if (!ScriptTriggers.BeforeSocialEvent(this, "ConfirmMove", ("NEWMAP", CurrentMap.Info.FileName), ("MOVETYPE", "随机卷")) ||
                                !RequestEtTeleport(CurrentMap, null, "随机卷", stillEligible: () => !Dead && Info.Inventory[index] == item))
                            {
                                Enqueue(p);
                                return;
                            }
                            foreach (DelayedAction ac in ActionList.Where(u => u.Type == DelayedType.NPC))
                            {
                                ac.FlaggedToRemove = true;
                            }
                            if (item.Info.Shape == ItemInfo.RandomStoneShape && item.CurrentDura > 1)
                            {
                                item.CurrentDura--;
                                Enqueue(new S.DuraChanged { UniqueID = item.UniqueID, CurrentDura = item.CurrentDura });
                                // 旧客户端收到成功包会删去一件。这里只更新剩余次数并解锁物品格。
                                Enqueue(p);
                                return;
                            }
                            break;
                        case ItemInfo.EquipmentRepairShape:
                            if (!NPCSegment.RepairClassicGomEquipment(this, charge: false, usingItem: true))
                            {
                                Enqueue(p);
                                return;
                            }
                            break;
                        case 3: //BenedictionOil
                            if (!TryLuckWeapon())
                            {
                                Enqueue(p);
                                return;
                            }
                            break;
                        case 4: //RepairOil
                            temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                            if (temp == null || temp.MaxDura == temp.CurrentDura)
                            {
                                Enqueue(p);
                                return;
                            }
                            if (temp.Info.Bind.HasFlag(BindMode.DontRepair) || ItemInstanceStore.HasMailRule(temp, EtMailRule.Repair))
                            {
                                Enqueue(p);
                                return;
                            }
                            temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - Math.Min(5000, temp.MaxDura - temp.CurrentDura) / 30);

                            temp.CurrentDura = (ushort)Math.Min(temp.MaxDura, temp.CurrentDura + 5000);
                            temp.DuraChanged = false;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponPartiallyRepaired), ChatType.Hint);
                            Enqueue(new S.ItemRepaired { UniqueID = temp.UniqueID, MaxDura = temp.MaxDura, CurrentDura = temp.CurrentDura });
                            break;
                        case 5: //WarGodOil
                            temp = Info.Equipment[(int)EquipmentSlot.Weapon];
                            if (temp == null || temp.MaxDura == temp.CurrentDura)
                            {
                                Enqueue(p);
                                return;
                            }
                            if (temp.Info.Bind.HasFlag(BindMode.DontRepair) || ItemInstanceStore.HasMailRule(temp, EtMailRule.Repair) || temp.Info.Bind.HasFlag(BindMode.NoSRepair))
                            {
                                Enqueue(p);
                                return;
                            }
                            temp.CurrentDura = temp.MaxDura;
                            temp.DuraChanged = false;

                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WeaponCompletelyRepaired), ChatType.Hint);
                            Enqueue(new S.ItemRepaired { UniqueID = temp.UniqueID, MaxDura = temp.MaxDura, CurrentDura = temp.CurrentDura });
                            break;
                        case 6: //ResurrectionScroll
                            if (CurrentMap.Info.NoReincarnation)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseOnMap), ChatType.System);
                                Enqueue(p);
                                return;
                            }
                            if (Dead)
                            {
                                MP = Stats[Stat.MP];
                                Revive(MaxHealth, true);
                            }
                            break;
                        case 7: //CreditScroll
                            if (item.Info.Price > 0)
                            {
                                if ((ulong)Account.Credit + item.Info.Price > uint.MaxValue)
                                {
                                    ReceiveChat("元宝快到上限了，这张加不下。", ChatType.System);
                                    Enqueue(p);
                                    return;
                                }
                                GainCredit(item.Info.Price);
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreditsAddedToAccount), item.Info.Price), ChatType.Hint);
                            }
                            break;
                        case 8: //MapShoutScroll
                            if (HornWaiting(p)) return;
                            HasMapShout = true;
                            _waitingHorn = item.Info;
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FreeMapShout), ChatType.Hint);
                            break;
                        case 9://ServerShoutScroll
                            if (HornWaiting(p)) return;
                            HasServerShout = true;
                            _waitingHorn = item.Info;
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FreeServerShout), ChatType.Hint);
                            break;
                        case 10://GuildSkillScroll
                            MyGuild.NewBuff(item.Info.Effect, false);
                            break;
                        case 11://HomeTeleport
                            if (MyGuild != null && MyGuild.Conquest != null && !MyGuild.Conquest.WarIsOn && MyGuild.Conquest.PalaceMap != null && !TeleportRandom(200, 0, MyGuild.Conquest.PalaceMap))
                            {
                                Enqueue(p);
                                return;
                            }
                            break;
                        case 12://LotteryTicket                                                                                    
                            if (Envir.Random.Next(item.Info.Effect * 32) == 1) // 1st prize : 1,000,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FirstPrizeGoldReward), ChatType.Hint);
                                GainGold(1000000);
                            }
                            else if (Envir.Random.Next(item.Info.Effect * 16) == 1)  // 2nd prize : 200,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonSecondPrizeGold), ChatType.Hint);
                                GainGold(200000);
                            }
                            else if (Envir.Random.Next(item.Info.Effect * 8) == 1)  // 3rd prize : 100,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonThirdPrizeGold), ChatType.Hint);
                                GainGold(100000);
                            }
                            else if (Envir.Random.Next(item.Info.Effect * 4) == 1) // 4th prize : 10,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonFourthPrizeGold), ChatType.Hint);
                                GainGold(10000);
                            }
                            else if (Envir.Random.Next(item.Info.Effect * 2) == 1)  // 5th prize : 1,000
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonFifthPrizeGold), ChatType.Hint);
                                GainGold(1000);
                            }
                            else if (Envir.Random.Next(item.Info.Effect) == 1)  // 6th prize 500
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonSixthPrizeGold), ChatType.Hint);
                                GainGold(500);
                            }
                            else
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonNothing), ChatType.Hint);
                            }
                            break;
                        case 13://Hero unlock autopot
                            if (!HeroSpawned || Hero.AutoPot)
                            {
                                Enqueue(p);
                                return;
                            }
                            Hero.AutoPot = true;
                            Enqueue(new S.UnlockHeroAutoPot());
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroAutoPotUnlocked), ChatType.Hint);
                            break;
                        case 14: //Increase maximum hero count
                            if (Info.MaximumHeroCount >= Settings.MaximumHeroCount)
                            {
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumHeroCountReached), ChatType.Hint);
                                Enqueue(p);
                                return;
                            }
                            Info.MaximumHeroCount++;
                            Array.Resize(ref Info.Heroes, Info.MaximumHeroCount);
                            break;
                        case 15: //Increase Hero Inventory
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MustBeUsedOnHero), ChatType.Hint);
                            Enqueue(p);
                            return;
                        default:
                            ReceiveChat("暂不支持此卷轴用途，物品已保留。", ChatType.Hint);
                            Enqueue(p);
                            return;
                    }
                    break;
                case ItemType.Book:
                    UserMagic magic = new UserMagic((Spell)item.Info.Shape);

                    if (magic.Info == null)
                    {
                        Enqueue(p);
                        return;
                    }

                    Info.Magics.Add(magic);
                    SendMagicInfo(magic);
                    RefreshStats();
                    break;
                case ItemType.Script:
                    if ((NPCSegment.TryFixedUse(this, item) ?? NPCSegment.TryTitleScroll(this, item)) is bool opened)
                    {
                        if (opened) break;
                        Enqueue(p);
                        return;
                    }
                    if (ScriptGivesItem(item.Info.Shape) && StackNeedsSpace(item, p)) return;
                    NPCSegment.RememberUsedItem(this, item); //<$USEITEMNAME>（claude/gom-cmd3-values）
                    CallDefaultNPC(DefaultNPCType.UseItem, item.Info.Shape);
                    break;
                case ItemType.Food:
                    temp = Info.Equipment[(int)EquipmentSlot.Mount];
                    if (temp == null || temp.MaxDura == temp.CurrentDura)
                    {
                        Enqueue(p);
                        return;
                    }

                    switch (item.Info.Shape)
                    {
                        case 0:
                            temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - Math.Min(1000, (temp.MaxDura - temp.CurrentDura) / 30));
                            break;
                        case 1:
                            break;
                    }

                    temp.CurrentDura = (ushort)Math.Min(temp.MaxDura, temp.CurrentDura + item.CurrentDura);
                    temp.DuraChanged = false;

                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MountFed), ChatType.Hint);
                    Enqueue(new S.ItemRepaired { UniqueID = temp.UniqueID, MaxDura = temp.MaxDura, CurrentDura = temp.CurrentDura });

                    RefreshStats();
                    break;
                case ItemType.Pets:
                    if (item.Info.Shape >= 20)
                    {
                        switch (item.Info.Shape)
                        {
                            case 20://Mirror
                                {
                                    Enqueue(new S.IntelligentCreatureEnableRename());
                                }
                                break;
                            case 21://BlackStone
                                {
                                    if (StackNeedsSpace(item, p)) return;
                                    if (item.Count > 1) item.Count--;
                                    else Info.Inventory[index] = null;
                                    RefreshBagWeight();
                                    p.Success = true;
                                    Enqueue(p);
                                    BlackstoneRewardItem();
                                }
                                return;
                            case 22://Nuts
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            pet.MaintainfoodTime = item.Info.Effect * Settings.Hour / 1000;
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 23://FairyMoss, FreshwaterClam, Mackerel, Cherry
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            if (pet.Fullness < 10000)
                                            {
                                                pet.IncreaseFullness(item.Info.Effect * 100);
                                            }
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 24://WonderPill
                                {
                                    if (CreatureSummoned)
                                    {
                                        for (int i = 0; i < Pets.Count; i++)
                                        {
                                            if (Pets[i].Race != ObjectType.Creature) continue;

                                            var pet = (IntelligentCreatureObject)Pets[i];
                                            if (pet.PetType != SummonedCreatureType) continue;
                                            if (pet.Fullness == 0)
                                            {
                                                pet.IncreaseFullness(100);
                                            }
                                            break;
                                        }
                                    }
                                }
                                break;
                            case 25://Strongbox
                                {
                                    if (StackNeedsSpace(item, p)) return;
                                    byte boxtype = item.Info.Effect;
                                    if (item.Count > 1) item.Count--;
                                    else Info.Inventory[index] = null;
                                    RefreshBagWeight();
                                    p.Success = true;
                                    Enqueue(p);
                                    StrongboxRewardItem(boxtype);
                                }
                                return;
                            case 26://Wonderdrug
                                {
                                    if (HasBuff(BuffType.WonderDrug, out _))
                                    {
                                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.WonderDrugActive), ChatType.System);
                                        Enqueue(p);
                                        return;
                                    }

                                    var time = item.Info.Durability;

                                    AddBuff(BuffType.WonderDrug, this, (long)time * Settings.Minute, new Stats(item.AddedStats));
                                }
                                break;
                            case 27://FortuneCookies
                                break;
                            case 28://Knapsack
                                {
                                    var time = item.Info.Durability;

                                    AddBuff(BuffType.Knapsack, this, (long)time * Settings.Minute, new Stats { [Stat.BagWeight] = item.GetTotal(Stat.Luck) });
                                }
                                break;
                        }
                    }
                    else
                    {
                        int slotIndex = Info.IntelligentCreatures.Count;
                        UserIntelligentCreature petInfo = new UserIntelligentCreature((IntelligentCreatureType)item.Info.Shape, slotIndex, item.Info.Effect);
                        if (Info.CheckHasIntelligentCreature((IntelligentCreatureType)item.Info.Shape))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyHaveCreature), ChatType.Hint);
                            petInfo = null;
                        }

                        if (petInfo == null || slotIndex >= 10)
                        {
                            Enqueue(p);
                            return;
                        }

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ObtainedNewCreature), petInfo.CustomName), ChatType.Hint);

                        Info.IntelligentCreatures.Add(petInfo);
                        Enqueue(petInfo.GetInfo());
                    }
                    break;
                case ItemType.Transform: //Transforms
                    {
                        AddBuff(BuffType.Transform, this, (long)Settings.Second * item.Info.Durability, new Stats(), values: item.Info.Shape);
                    }
                    break;
                case ItemType.Deco:

                    DecoObject decoOb = new DecoObject
                    {
                        Image = item.Info.Shape,
                        CurrentMap = CurrentMap,
                        CurrentLocation = CurrentLocation,
                    };

                    CurrentMap.AddObject(decoOb);
                    decoOb.Spawned();

                    Enqueue(decoOb.GetInfo());

                    break;
                case ItemType.MonsterSpawn:

                    var monsterID = item.Info.Stats[Stat.HP];
                    var spawnAsPet = item.Info.Shape == 1;
                    var conquestOnly = item.Info.Shape == 2;

                    var monsterInfo = Envir.GetMonsterInfo(monsterID);
                    MonsterObject monster = monsterInfo == null ? null : MonsterObject.GetMonster(monsterInfo);
                    if (monster == null)
                    {
                        MessageQueue.Enqueue($"数据报错｜物品 {item.Info.Name}｜数据库里没有编号 {monsterID} 的怪物");
                        ReceiveChat("这件东西现在用不了。", ChatType.System);
                        Enqueue(p);
                        return;
                    }

                    if (spawnAsPet)
                    {
                        if (Pets.Count(t => !t.Dead && t.Race != ObjectType.Creature) >= Globals.MaxPets)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumPetsReached), ChatType.Hint);
                            Enqueue(p);
                            return;
                        }

                        monster.Master = this;
                        monster.PetLevel = 0;
                        monster.MaxPetLevel = 7;

                        Pets.Add(monster);
                        ScriptTriggers.PetSocialEvent("GetSlave", this, monster);
                    }

                    if (conquestOnly)
                    {
                        var con = CurrentMap.GetConquest(CurrentLocation);
                        if (con == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SpawnOnlyDuringConquest), monsterInfo.GameName), ChatType.Hint);
                            Enqueue(p);
                            return;
                        }
                    }

                    monster.Direction = Direction;
                    monster.ActionTime = Envir.Time + 5000;

                    if (!monster.Spawn(CurrentMap, Front))
                        monster.Spawn(CurrentMap, CurrentLocation);
                    break;
                case ItemType.SiegeAmmo:
                    //TODO;
                    break;
                case ItemType.SealedHero:
                    HeroInfo heroInfo = Envir.GetHeroInfo(item.AddedStats[Stat.Hero]);
                    if (heroInfo == null || !AddHero(heroInfo))
                    {
                        Enqueue(p);
                        return;
                    }
                    break;
                default:
                    return;
            }

            if (item.Count > 1) item.Count--;
            else Info.Inventory[index] = null;
            RefreshBagWeight();

            Report.ItemChanged(item, 1, 1);

            p.Success = true;
            Enqueue(p);
        }
        public void HeroUseItem(ulong id)
        {
            if (!HasHero || !HeroSpawned)
                return;
            Hero.UseItem(id);
        }
        public void SplitItem(MirGridType grid, ulong id, ushort count)
        {
            S.SplitItem1 p = new S.SplitItem1 { Grid = grid, UniqueID = id, Count = count, Success = false };
            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }
                    array = Account.Storage;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            UserItem temp = null;


            var index = -1;
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != id) continue;
                index = i;
                temp = array[i];
                break;
            }

            if (temp == null || index == -1 || count >= temp.Count || FreeSpace(array) == 0 || count < 1 ||
                temp.RentalInformation != null || (temp.Slots != null && temp.Slots.Any(slot => slot != null)))
            {
                Enqueue(p);
                return;
            }

            if (grid == MirGridType.Storage)
            {
                var nindex = -1;
                for (int i = 0; i < array.Length; i++)
                {
                    if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                    nindex = i;
                    break;
                }

                if (!Account.IsValidStorageIndex(index) || !Account.IsValidStorageIndex(nindex))
                {
                    Enqueue(p);
                    return;
                }
            }

            temp.Count -= count;

            var originalItem = temp;

            temp = originalItem.Clone();
            temp.UniqueID = Envir.CreateFreshItem(temp.Info).UniqueID;
            ItemInstanceStore.Copy(originalItem, temp);
            Connection.SendItemInstanceDetails(temp);
            temp.Count = count;

            Report.ItemSplit(originalItem, temp, grid);

            p.Success = true;
            Enqueue(p);
            Enqueue(new S.SplitItem { Item = temp, Grid = grid });

            if (grid == MirGridType.Inventory && (temp.Info.Type == ItemType.Potion || temp.Info.Type == ItemType.Scroll || temp.Info.Type == ItemType.Amulet || (temp.Info.Type == ItemType.Script && temp.Info.Effect == 1)))
            {
                if (temp.Info.Type == ItemType.Potion || temp.Info.Type == ItemType.Scroll || (temp.Info.Type == ItemType.Script && temp.Info.Effect == 1))
                {
                    for (int i = PotionBeltMinimum; i < PotionBeltMaximum; i++)
                    {
                        if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                        array[i] = temp;
                        RefreshBagWeight();
                        return;
                    }
                }
                else if (temp.Info.Type == ItemType.Amulet)
                {
                    for (int i = AmuletBeltMinimum; i < AmuletBeltMaximum; i++)
                    {
                        if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                        array[i] = temp;
                        RefreshBagWeight();
                        return;
                    }
                }
            }

            for (int i = BeltSize; i < array.Length; i++)
            {
                if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                array[i] = temp;
                RefreshBagWeight();
                return;
            }

            for (int i = 0; i < BeltSize; i++)
            {
                if (array[i] != null || (grid == MirGridType.Storage && !Account.IsValidStorageIndex(i))) continue;
                array[i] = temp;
                RefreshBagWeight();
                return;
            }
        }
        public void MergeItem(MirGridType gridFrom, MirGridType gridTo, ulong fromID, ulong toID)
        {
            S.MergeItem p = new S.MergeItem { GridFrom = gridFrom, GridTo = gridTo, IDFrom = fromID, IDTo = toID, Success = false };

            if (fromID == toID)
            {
                Enqueue(p);
                return;
            }

            UserItem[] arrayFrom;

            switch (gridFrom)
            {
                case MirGridType.Inventory:
                    arrayFrom = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayFrom = Account.Storage;
                    break;
                case MirGridType.Equipment:
                    arrayFrom = Info.Equipment;
                    break;
                case MirGridType.Fishing:
                    if (Info.Equipment[(int)EquipmentSlot.Weapon] == null || !Info.Equipment[(int)EquipmentSlot.Weapon].Info.IsFishingRod)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayFrom = Info.Equipment[(int)EquipmentSlot.Weapon].Slots;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayFrom = CurrentHero.Inventory;
                    break;
                case MirGridType.HeroEquipment:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayFrom = CurrentHero.Equipment;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            UserItem[] arrayTo;
            switch (gridTo)
            {
                case MirGridType.Inventory:
                    arrayTo = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.StorageKey, StringComparison.CurrentCultureIgnoreCase))
                    {
                        Enqueue(p);
                        return;
                    }
                    NPCObject ob = null;
                    for (int i = 0; i < CurrentMap.NPCs.Count; i++)
                    {
                        if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                        ob = CurrentMap.NPCs[i];
                        break;
                    }

                    if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (!CanAccessStorage())
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayTo = Account.Storage;
                    break;
                case MirGridType.Equipment:
                    arrayTo = Info.Equipment;
                    break;
                case MirGridType.Fishing:
                    if (Info.Equipment[(int)EquipmentSlot.Weapon] == null || !Info.Equipment[(int)EquipmentSlot.Weapon].Info.IsFishingRod)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayTo = Info.Equipment[(int)EquipmentSlot.Weapon].Slots;
                    break;
                case MirGridType.HeroInventory:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayTo = CurrentHero.Inventory;
                    break;
                case MirGridType.HeroEquipment:
                    if (!HasHero || !HeroSpawned)
                    {
                        Enqueue(p);
                        return;
                    }
                    arrayTo = CurrentHero.Equipment;
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            UserItem tempFrom = null;
            int index = -1;

            for (int i = 0; i < arrayFrom.Length; i++)
            {
                if (arrayFrom[i] == null || arrayFrom[i].UniqueID != fromID) continue;
                index = i;
                tempFrom = arrayFrom[i];
                break;
            }

            if (tempFrom == null || tempFrom.Info.StackSize == 1 || index == -1)
            {
                Enqueue(p);
                return;
            }

            if (gridFrom == MirGridType.Storage)
            {
                if (!Account.IsValidStorageIndex(index))
                {
                    Enqueue(p);
                    return;
                }
            }


            UserItem tempTo = null;
            int toIndex = -1;

            for (int i = 0; i < arrayTo.Length; i++)
            {
                if (arrayTo[i] == null || arrayTo[i].UniqueID != toID) continue;
                toIndex = i;
                tempTo = arrayTo[i];
                break;
            }

            if (tempTo == null || tempTo.Info != tempFrom.Info || tempTo.Count >= tempTo.Info.StackSize || tempFrom.Count < 1)
            {
                Enqueue(p);
                return;
            }

            if (gridTo == MirGridType.Storage)
            {
                if (!Account.IsValidStorageIndex(toIndex))
                {
                    Enqueue(p);
                    return;
                }
            }

            if (tempTo.Info.Type != ItemType.Amulet && (gridFrom == MirGridType.Equipment || gridTo == MirGridType.Equipment))
            {
                Enqueue(p);
                return;
            }

            if (tempTo.Info.Type != ItemType.Bait && (gridFrom == MirGridType.Fishing || gridTo == MirGridType.Fishing))
            {
                Enqueue(p);
                return;
            }

            // A merge must not launder binding, rental, or expiry restrictions.
            if (!ItemInstanceStore.CanStack(tempFrom, tempTo) ||
                (gridTo == MirGridType.Storage && (tempFrom.Info.Bind.HasFlag(BindMode.DontStore) ||
                    ItemInstanceStore.Blocks(tempFrom, S.InstanceItemRestrictions.Store))) ||
                ((gridTo == MirGridType.HeroInventory || gridTo == MirGridType.HeroEquipment) &&
                 tempFrom.Info.Bind.HasFlag(BindMode.NoHero)))
            {
                Enqueue(p);
                return;
            }

            if (tempFrom.Count <= tempTo.Info.StackSize - tempTo.Count)
            {
                tempTo.Count += tempFrom.Count;
                arrayFrom[index] = null;
            }
            else
            {
                tempFrom.Count -= (ushort)(tempTo.Info.StackSize - tempTo.Count);
                tempTo.Count = tempTo.Info.StackSize;
            }

            Report.ItemMerged(tempFrom, tempTo, index, toIndex, gridFrom, gridTo);

            TradeUnlock();

            p.Success = true;
            Enqueue(p);
            RefreshStats();
        }
        public void CombineItem(MirGridType grid, ulong fromID, ulong toID)
        {
            S.CombineItem p = new S.CombineItem { Grid = grid, IDFrom = fromID, IDTo = toID, Success = false };

            UserItem[] array = null;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.HeroInventory:
                    if (HasHero && HeroSpawned)
                        array = CurrentHero.Inventory;
                    break;
            }

            if (array == null)
            {
                Enqueue(p);
                return;
            }

            UserItem tempFrom = null;
            UserItem tempTo = null;
            int indexFrom = -1;
            int indexTo = -1;

            if (Dead)
            {
                Enqueue(p);
                return;
            }

            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != fromID) continue;
                indexFrom = i;
                tempFrom = array[i];
                break;
            }

            if (tempFrom == null || indexFrom == -1 || tempFrom.Count < 1 ||
                (tempFrom.RentalInformation != null && tempFrom.RentalInformation.BindingFlags != BindMode.None))
            {
                Enqueue(p);
                return;
            }

            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null || array[i].UniqueID != toID) continue;
                indexTo = i;
                tempTo = array[i];
                break;
            }

            if (tempTo == null || indexTo == -1)
            {
                Enqueue(p);
                return;
            }

            if ((byte)tempTo.Info.Type < 1 || (byte)tempTo.Info.Type > 11)
            {
                Enqueue(p);
                return;
            }

            bool canRepair = false, canUpgrade = false, canSlotUpgrade = false, canSeal = false;

            if (tempFrom.Info.Type != ItemType.Gem)
            {
                Enqueue(p);
                return;
            }

            switch (tempFrom.Info.Shape)
            {
                case 1: //BoneHammer
                case 2: //SewingSupplies
                case 5: //SpecialHammer
                case 6: //SpecialSewingSupplies

                    if (tempTo.Info.Bind.HasFlag(BindMode.DontRepair) || ItemInstanceStore.HasMailRule(tempTo, EtMailRule.Repair))
                    {
                        Enqueue(p);
                        return;
                    }

                    switch (tempTo.Info.Type)
                    {
                        case ItemType.Weapon:
                        case ItemType.Necklace:
                        case ItemType.Ring:
                        case ItemType.Bracelet:
                            if (tempFrom.Info.Shape == 1 || tempFrom.Info.Shape == 5)
                                canRepair = true;
                            break;
                        case ItemType.Armour:
                        case ItemType.Helmet:
                        case ItemType.Boots:
                        case ItemType.Belt:
                            if (tempFrom.Info.Shape == 2 || tempFrom.Info.Shape == 6)
                                canRepair = true;
                            break;
                        default:
                            canRepair = false;
                            break;
                    }

                    if (canRepair != true)
                    {
                        Enqueue(p);
                        return;
                    }

                    if (tempTo.CurrentDura == tempTo.MaxDura)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemNoRepairNeeded), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }
                    break;
                case 7: //slots
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade) || tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (!ValidGemForItem(tempFrom, (byte)tempTo.Info.Type))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InvalidCombination), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.Info.RandomStats == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemMaxSockets), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.Info.RandomStats.SlotMaxStat <= tempTo.Slots.Length)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemMaxSockets), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }

                    canSlotUpgrade = true;
                    break;
                case 8: //Seal
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade) || tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.SealedInfo != null && tempTo.SealedInfo.ExpiryDate > Envir.Now)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemAlreadySealed), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }
                    if (tempTo.SealedInfo != null && tempTo.SealedInfo.NextSealDate > Envir.Now)
                    {
                        double remainingSeconds = (tempTo.SealedInfo.NextSealDate - Envir.Now).TotalSeconds;

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeResealedFor), Functions.PrintTimeSpanFromSeconds(remainingSeconds, false)), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }

                    canSeal = true;
                    break;
                case 3: //gems
                case 4: //orbs
                    if (tempTo.Info.Bind.HasFlag(BindMode.DontUpgrade) || tempTo.Info.Unique != SpecialItemMode.None)
                    {
                        Enqueue(p);
                        return;
                    }

                    if (tempTo.RentalInformation != null && tempTo.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                    {
                        Enqueue(p);
                        return;
                    }

                    if ((tempTo.GemCount >= tempFrom.Info.Stats[Stat.CriticalDamage]) || (GetCurrentStatCount(tempFrom, tempTo) >= tempFrom.Info.Stats[Stat.HPDrainRatePercent]))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemMaxAddedStats), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }

                    int successchance = tempFrom.Info.Stats[Stat.Reflect];

                    // Gem is only affected by the stat applied.
                    // Drop rate per gem won't work if gems add more than 1 stat, i.e. DC + 2 per gem.
                    if (Settings.GemStatIndependent)
                    {
                        Stat GemType = GetGemType(tempFrom);

                        switch (GemType)
                        {
                            case Stat.MaxAC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxAC];
                                break;

                            case Stat.MaxMAC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxMAC];
                                break;

                            case Stat.MaxDC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxDC];
                                break;

                            case Stat.MaxMC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxMC];
                                break;

                            case Stat.MaxSC:
                                successchance *= (int)tempTo.AddedStats[Stat.MaxSC];
                                break;

                            case Stat.AttackSpeed:
                                successchance *= (int)tempTo.AddedStats[Stat.AttackSpeed];
                                break;

                            case Stat.Accuracy:
                                successchance *= (int)tempTo.AddedStats[Stat.Accuracy];
                                break;

                            case Stat.Agility:
                                successchance *= (int)tempTo.AddedStats[Stat.Agility];
                                break;

                            case Stat.Freezing:
                                successchance *= (int)tempTo.AddedStats[Stat.Freezing];
                                break;

                            case Stat.PoisonAttack:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonAttack];
                                break;

                            case Stat.MagicResist:
                                successchance *= (int)tempTo.AddedStats[Stat.MagicResist];
                                break;

                            case Stat.PoisonResist:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonResist];
                                break;

                            // These attributes may not work as more than 1 stat is
                            // added per gem, i.e + 40 HP.

                            case Stat.HP:
                                successchance *= (int)tempTo.AddedStats[Stat.HP];
                                break;

                            case Stat.MP:
                                successchance *= (int)tempTo.AddedStats[Stat.MP];
                                break;

                            case Stat.HealthRecovery:
                                successchance *= (int)tempTo.AddedStats[Stat.HealthRecovery];
                                break;

                            // I don't know if this conflicts with benes.
                            case Stat.Luck:
                                successchance *= (int)tempTo.AddedStats[Stat.Luck];
                                break;

                            case Stat.Strong:
                                successchance *= (int)tempTo.AddedStats[Stat.Strong];
                                break;

                            case Stat.PoisonRecovery:
                                successchance *= (int)tempTo.AddedStats[Stat.PoisonRecovery];
                                break;


                            /*
                                 Currently not supported.
                                 Missing item definitions.

                                 case StatType.HP_Precent:
                                 case StatType.MP_Precent:
                                 case StatType.MP_Regen:
                                 case StatType.Holy:
                                 case StatType.Durability:


                            */
                            default:
                                successchance *= (int)tempTo.GemCount;
                                break;

                        }
                    }
                    // Gem is affected by the total added stats on the item.
                    else
                    {
                        successchance *= (int)tempTo.GemCount;
                    }

                    successchance = successchance >= tempFrom.Info.Stats[Stat.CriticalRate] ? 0 : (tempFrom.Info.Stats[Stat.CriticalRate] - successchance) + Stats[Stat.GemRatePercent];

                    //check if combine will succeed
                    bool succeeded = Envir.Random.Next(100) < successchance;
                    canUpgrade = true;

                    byte itemType = (byte)tempTo.Info.Type;

                    if (!ValidGemForItem(tempFrom, itemType))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InvalidCombination), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }

                    if (tempFrom.GetTotal(Stat.MaxDC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxDC] += tempFrom.GetTotal(Stat.MaxDC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxMC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxMC] += tempFrom.GetTotal(Stat.MaxMC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxSC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxSC] += tempFrom.GetTotal(Stat.MaxSC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxAC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxAC] += tempFrom.GetTotal(Stat.MaxAC);
                    }

                    else if (tempFrom.GetTotal(Stat.MaxMAC) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MaxMAC] += tempFrom.GetTotal(Stat.MaxMAC);
                    }

                    else if ((tempFrom.Info.Durability) > 0)
                    {
                        if (succeeded) tempTo.MaxDura = (ushort)Math.Min(ushort.MaxValue, tempTo.MaxDura + tempFrom.MaxDura);
                    }

                    else if (tempFrom.GetTotal(Stat.AttackSpeed) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.AttackSpeed] += tempFrom.GetTotal(Stat.AttackSpeed);
                    }

                    else if (tempFrom.GetTotal(Stat.Agility) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Agility] += tempFrom.GetTotal(Stat.Agility);
                    }

                    else if (tempFrom.GetTotal(Stat.Accuracy) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Accuracy] += tempFrom.GetTotal(Stat.Accuracy);
                    }

                    else if (tempFrom.GetTotal(Stat.PoisonAttack) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.PoisonAttack] += tempFrom.GetTotal(Stat.PoisonAttack);
                    }

                    else if (tempFrom.GetTotal(Stat.Freezing) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Freezing] += tempFrom.GetTotal(Stat.Freezing);
                    }

                    else if (tempFrom.GetTotal(Stat.MagicResist) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.MagicResist] += tempFrom.GetTotal(Stat.MagicResist);
                    }

                    else if (tempFrom.GetTotal(Stat.PoisonResist) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.PoisonResist] += tempFrom.GetTotal(Stat.PoisonResist);
                    }
                    else if (tempFrom.GetTotal(Stat.Luck) > 0)
                    {
                        if (succeeded) tempTo.AddedStats[Stat.Luck] += tempFrom.GetTotal(Stat.Luck);
                    }
                    else
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCombineItems), ChatType.Hint);
                        Enqueue(p);
                        return;
                    }

                    if (!succeeded)
                    {
                        if ((tempFrom.Info.Shape == 3) && (Envir.Random.Next(15) < 3))
                        {
                            //item destroyed
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemHasBeenDestroyed), ChatType.Hint);
                            Report.ItemChanged(array[indexTo], 1, 1, "CombineItem (Item Destroyed)");

                            array[indexTo] = null;
                            p.Destroy = true;
                        }
                        else
                        {
                            //upgrade has no effect
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UpgradeNoEffect), ChatType.Hint);
                        }

                        canUpgrade = false;
                    }
                    break;
                default:
                    Enqueue(p);
                    return;
            }


            switch (grid)
            {
                case MirGridType.Inventory:
                    RefreshBagWeight();
                    break;
                case MirGridType.HeroInventory:
                    Hero.RefreshBagWeight();
                    break;
            }

            if (canRepair && array[indexTo] != null)
            {
                switch (tempTo.Info.Shape)
                {
                    case 1:
                    case 2:
                        {
                            tempTo.MaxDura = (ushort)Math.Max(0, Math.Min(tempTo.MaxDura, tempTo.MaxDura - 100 * Envir.Random.Next(10)));
                        }
                        break;
                    default:
                        break;
                }
                tempTo.CurrentDura = tempTo.MaxDura;
                tempTo.DuraChanged = false;

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemRepaired), ChatType.Hint);
                Enqueue(new S.ItemRepaired { UniqueID = tempTo.UniqueID, MaxDura = tempTo.MaxDura, CurrentDura = tempTo.CurrentDura });
            }

            if (canUpgrade && array[indexTo] != null)
            {
                tempTo.GemCount++;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemUpgraded), ChatType.Hint);
                Enqueue(new S.ItemUpgraded { Item = tempTo });
            }

            if (canSlotUpgrade && array[indexTo] != null)
            {
                tempTo.SetSlotSize(tempTo.Slots.Length + 1);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSocketsIncreased), ChatType.Hint);
                Enqueue(new S.ItemSlotSizeChanged { UniqueID = tempTo.UniqueID, SlotSize = tempTo.Slots.Length });
            }

            if (canSeal && array[indexTo] != null)
            {
                var minutes = tempFrom.CurrentDura;
                tempTo.SealedInfo = new SealedInfo
                {
                    ExpiryDate = Envir.Now.AddMinutes(minutes),
                    NextSealDate = Envir.Now.AddMinutes(minutes).AddMinutes(Settings.ItemSealDelay)
                };

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemSealedFor), Functions.PrintTimeSpanFromSeconds(minutes * 60)), ChatType.Hint);

                Enqueue(new S.ItemSealChanged { UniqueID = tempTo.UniqueID, ExpiryDate = tempTo.SealedInfo.ExpiryDate });
            }

            if (tempFrom.Count > 1) tempFrom.Count--;
            else array[indexFrom] = null;

            Report.ItemCombined(tempFrom, tempTo, indexFrom, indexTo, grid);

            //item merged ok
            TradeUnlock();

            p.Success = true;
            Enqueue(p);
        }
        private bool ValidGemForItem(UserItem Gem, byte itemtype)
        {
            switch (itemtype)
            {
                case 1: //weapon
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Paralize))
                        return true;
                    break;
                case 2: //Armour
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Teleport))
                        return true;
                    break;
                case 4: //Helmet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.ClearRing))
                        return true;
                    break;
                case 5: //necklace
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Protection))
                        return true;
                    break;
                case 6: //bracelet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Revival))
                        return true;
                    break;
                case 7: //ring
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Muscle))
                        return true;
                    break;
                case 8: //amulet
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Flame))
                        return true;
                    break;
                case 9://belt
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Healing))
                        return true;
                    break;
                case 10: //boots
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Probe))
                        return true;
                    break;
                case 11: //stone
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.Skill))
                        return true;
                    break;
                case 12:///torch
                    if (Gem.Info.Unique.HasFlag(SpecialItemMode.NoDuraLoss))
                        return true;
                    break;
            }
            return false;
        }
        //Gems granting multiple stat types are not compatiable with this method.
        private Stat GetGemType(UserItem gem)
        {
            if (gem.GetTotal(Stat.MaxDC) > 0)
                return Stat.MaxDC;

            else if (gem.GetTotal(Stat.MaxMC) > 0)
                return Stat.MaxMC;

            else if (gem.GetTotal(Stat.MaxSC) > 0)
                return Stat.MaxSC;

            else if (gem.GetTotal(Stat.MaxAC) > 0)
                return Stat.MaxAC;

            else if (gem.GetTotal(Stat.MaxMAC) > 0)
                return Stat.MaxMAC;

            else if (gem.GetTotal(Stat.AttackSpeed) > 0)
                return Stat.AttackSpeed;

            else if (gem.GetTotal(Stat.Agility) > 0)
                return Stat.Agility;

            else if (gem.GetTotal(Stat.Accuracy) > 0)
                return Stat.Accuracy;

            else if (gem.GetTotal(Stat.PoisonAttack) > 0)
                return Stat.PoisonAttack;

            else if (gem.GetTotal(Stat.Freezing) > 0)
                return Stat.Freezing;

            else if (gem.GetTotal(Stat.MagicResist) > 0)
                return Stat.MagicResist;

            else if (gem.GetTotal(Stat.PoisonResist) > 0)
                return Stat.PoisonResist;

            else if (gem.GetTotal(Stat.Luck) > 0)
                return Stat.Luck;

            else if (gem.GetTotal(Stat.PoisonRecovery) > 0)
                return Stat.PoisonRecovery;

            else if (gem.GetTotal(Stat.HP) > 0)
                return Stat.HP;

            else if (gem.GetTotal(Stat.MP) > 0)
                return Stat.MP;

            else if (gem.GetTotal(Stat.HealthRecovery) > 0)
                return Stat.HealthRecovery;

            // These may be incomplete. Item definitions may be missing?

            else if (gem.GetTotal(Stat.HPRatePercent) > 0)
                return Stat.HPRatePercent;

            else if (gem.GetTotal(Stat.MPRatePercent) > 0)
                return Stat.MPRatePercent;

            else if (gem.GetTotal(Stat.SpellRecovery) > 0)
                return Stat.SpellRecovery;

            else if (gem.GetTotal(Stat.Holy) > 0)
                return Stat.Holy;

            else if (gem.GetTotal(Stat.Strong) > 0)
                return Stat.Strong;

            else if (gem.GetTotal(Stat.HPDrainRatePercent) > 0)
                return Stat.HPDrainRatePercent;

            return Stat.Unknown;
        }

        public void DeleteItem(ulong id, ushort count)
        {
            var resp = new S.DeleteItem { UniqueID = id, Count = count };

            // 没删成就不回「已删除」，免得客户端先清掉、重登又出来
            if (Dead)
            {
                ReceiveChat("死亡时不能销毁物品。", ChatType.System);
                return;
            }

            UserItem item = null;
            int idx = -1;

            // Only delete from PLAYER inventory (no Hero inventory here)
            var array = Info.Inventory;

            // Find by UniqueID
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i] == null) continue;
                if (array[i].UniqueID != id) continue;
                item = array[i];
                idx = i;
                break;
            }

            if (item == null)
            {
                ReceiveChat("背包里没有这件物品。", ChatType.System);
                return;
            }

            if (count == 0 || count > item.Count) count = item.Count;
            resp.Count = count;

            if (item.RentalInformation != null && item.RentalInformation.BindingFlags != BindMode.None)
            {
                ReceiveChat("租来的物品不能销毁。", ChatType.System);
                return;
            }

            // Adjust or remove
            if (count < item.Count)
                item.Count -= count;
            else
                array[idx] = null;

            Report?.ItemDeleted(item, count, "InventoryDelete");

            RefreshBagWeight();
            Enqueue(resp);
        }

        //Gems granting multiple stat types are not compatible with this method.        
        public void DropItem(ulong id, ushort count, bool isHeroItem)
        {
            S.DropItem p = new S.DropItem { UniqueID = id, Count = count, HeroItem = isHeroItem, Success = false };
            if (Dead || ScriptForbids(ScriptBan.Drop))
            {
                Enqueue(p);
                return;
            }

            if (CurrentMap.Info.NoThrowItem)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CanNotDrop), ChatType.System);
                Enqueue(p);
                return;
            }

            UserItem temp = null;
            int index = -1;
            HeroObject currentHero = null;

            if (!isHeroItem)
            {
                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != id) continue;
                    index = i;
                    break;
                }
            }
            else
            {
                currentHero = Envir.Heroes.FirstOrDefault(h => h.Info.Index == Info.CurrentHeroIndex);

                if (currentHero != null)
                {
                    for (int i = 0; i < currentHero.Info.Inventory.Length; i++)
                    {
                        temp = currentHero.Info.Inventory[i];
                        if (temp == null || temp.UniqueID != id) continue;
                        index = i;
                        break;
                    }
                }
                else
                {
                    Enqueue(p);
                    return;
                }
            }

            if (temp == null || index == -1 || count > temp.Count || count < 1 ||
                (count < temp.Count && temp.Slots.Any(slot => slot != null)))
            {
                Enqueue(p);
                return;
            }

            if (ItemInstanceStore.Blocks(temp, S.InstanceItemRestrictions.Drop) ||
                temp.Info.Bind.HasFlag(BindMode.DontDrop) || SlotBlocks(temp, S.InstanceItemRestrictions.Drop, BindMode.DontDrop))
            {
                Enqueue(p);
                return;
            }

            if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontDrop))
            {
                Enqueue(p);
                return;
            }

            //丢物品前触发 [@HumDropBagItem] / [@HeroDropBagItem]：脚本可以不让丢；跑完再确认东西还在原格子（claude/gom-file-triggers）
            if (!ScriptTriggers.BeforeDropBagItem(this, temp, count, isHeroItem) || Dead ||
                ItemInstanceStore.Blocks(temp, S.InstanceItemRestrictions.Drop) ||
                (isHeroItem ? currentHero.Info.Inventory[index] : Info.Inventory[index]) != temp || count > temp.Count)
            {
                Enqueue(p);
                return;
            }

            if (temp.Count == count)
            {
                if (!temp.Info.Bind.HasFlag(BindMode.DestroyOnDrop) && !ItemInstanceStore.HasMailRule(temp, EtMailRule.DestroyOnDrop))
                {
                    if (!DropItem(temp))
                    {
                        Enqueue(p);
                        return;
                    }
                }
                else ItemInstanceStore.RemoveLostDrop(temp);

                if (p.HeroItem)
                {
                    currentHero.Info.Inventory[index] = null;
                }
                else
                {
                    Info.Inventory[index] = null;
                }

            }
            else
            {
                UserItem temp2 = temp.Clone();
                temp2.UniqueID = Envir.CreateFreshItem(temp.Info).UniqueID;
                ItemInstanceStore.Copy(temp, temp2);
                temp2.Count = count;
                if (!temp.Info.Bind.HasFlag(BindMode.DestroyOnDrop) && !ItemInstanceStore.HasMailRule(temp, EtMailRule.DestroyOnDrop))
                {
                    if (!DropItem(temp2))
                    {
                        ItemInstanceStore.RemoveLostDrop(temp2);
                        Enqueue(p);
                        return;
                    }
                }
                else ItemInstanceStore.RemoveLostDrop(temp2);
                temp.Count -= count;
            }
            p.Success = true;
            Enqueue(p);

            if (p.HeroItem)
            {
                currentHero.RefreshBagWeight();
                currentHero.Report.ItemChangedHero(temp, count, 1);
            }
            else
            {
                RefreshBagWeight();
                Report.ItemChanged(temp, count, 1);
            }
        }
        public void DropGold(uint gold)
        {
            if (ScriptForbids(ScriptBan.Drop)) return;
            if (Settings.ManualDropGoldLimit != 0 && gold > Settings.ManualDropGoldLimit)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ManualDropGoldLimited, Settings.ManualDropGoldLimit), ChatType.System);
                return;
            }
            if (Account.Gold < gold) return;

            ItemObject ob = new ItemObject(this, gold);
            ob.ManualDropper = this;

            if (!ob.Drop(5)) return;
            Account.Gold -= gold;
            Enqueue(new S.LoseGold { Gold = gold });
        }
        internal bool PickupBlockedByScript { get; set; }

        public void PickUp()
        {
            if (Dead || PickupBlockedByScript)
            {
                //Send Fail
                return;
            }

            //按拾取键：开启一段时间的范围拾取（自动拾取关闭时也能用）
            if (Settings.RangePickupEnabled && Settings.RangePickupRange > 0)
            {
                _rangePickupManualUntil = Envir.Time + Settings.RangePickupManualDuration;
                if (!RangeAutoPickupActive) _rangePickupNextTime = 0;
            }

            Cell cell = CurrentMap.GetCell(CurrentLocation);

            bool sendFail = false;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];

                if (ob.Race != ObjectType.Item) continue;

                if (ob.Owner != null && ob.Owner != this && !IsGroupMember(ob.Owner)) //Or Group member.
                {
                    sendFail = true;
                    continue;
                }
                ItemObject item = (ItemObject)ob;

                if (item.Item != null)
                {
                    if (!CanGainItem(item.Item)) continue;

                    if (item.Item.Info.ShowGroupPickup && IsGroupMember(this))
                        for (int j = 0; j < GroupMembers.Count; j++)
                            GroupMembers[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PickedUpItem), Name, item.Item.FriendlyName), ChatType.System);

                    ScriptTriggers.OnPickUp(this, item.Item, item.CurrentLocation); //脚本触发（feature-script-vars）
                    GainItem(item.Item);

                    Report.ItemChanged(item.Item, item.Item.Count, 2);

                    CurrentMap.RemoveObject(ob);
                    ob.Despawn();

                    RecycleSystem.OnPickedUp(this, item.Item);
                    return;
                }

                if (!CanGainGold(item.Gold)) continue;

                GainGold(item.Gold);
                CurrentMap.RemoveObject(ob);
                ob.Despawn();
                return;
            }

            if (sendFail)
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotPickupNotOwner), ChatType.System);

        }

        #region Range pickup (全屏拾取)
        //个人开关：null = 跟随服务端 AutoPickup 设置
        public bool? AutoPickupOverride;
        private long _rangePickupNextTime, _rangePickupManualUntil, _rangePickupFullNoticeTime;

        private bool RangeAutoPickupActive
        {
            get { return AutoPickupOverride ?? Settings.RangePickupAuto; }
        }

        //每帧调用：到点就从范围内挑一件最近的捡起来，物品一件件飞向人物
        private void ProcessRangePickup()
        {
            if (PickupBlockedByScript || !Settings.RangePickupEnabled || Settings.RangePickupRange <= 0) return;
            if (Envir.Time < _rangePickupNextTime) return;
            if (!RangeAutoPickupActive && Envir.Time >= _rangePickupManualUntil) return;

            if (Dead || CurrentMap == null) return;
            if (!Settings.RangePickupInSafeZone && InSafeZone) return;

            bool blocked;
            ItemObject item = FindRangePickupTarget(out blocked);

            if (item == null)
            {
                //没东西可捡：隔一会再扫描，避免每帧都扫一遍
                _rangePickupNextTime = Envir.Time + 300;

                if (blocked && Envir.Time >= _rangePickupFullNoticeTime)
                {
                    _rangePickupFullNoticeTime = Envir.Time + 30 * Settings.Second;
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RangePickupBagFull), ChatType.System);
                }
                return;
            }

            _rangePickupNextTime = Envir.Time + Settings.RangePickupInterval;
            RangePickupItem(item);
        }

        private ItemObject FindRangePickupTarget(out bool blocked)
        {
            blocked = false;
            ItemObject best = null;
            int bestDistance = int.MaxValue;
            int range = Settings.RangePickupRange;

            for (int y = CurrentLocation.Y - range; y <= CurrentLocation.Y + range; y++)
            {
                for (int x = CurrentLocation.X - range; x <= CurrentLocation.X + range; x++)
                {
                    Point location = new Point(x, y);
                    if (!CurrentMap.ValidPoint(location)) continue;

                    Cell cell = CurrentMap.GetCell(location);
                    if (cell?.Objects == null) continue;

                    int distance = Functions.MaxDistance(CurrentLocation, location);
                    if (distance >= bestDistance) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        if (cell.Objects[i] is not ItemObject item) continue;
                        if (!CanRangePickup(item, ref blocked)) continue;

                        best = item;
                        bestDistance = distance;
                        break;
                    }
                }
            }

            return best;
        }

        private bool CanRangePickup(ItemObject item, ref bool blocked)
        {
            if (item.Node == null || item.CurrentMap != CurrentMap) return false;
            if (Envir.Time < item.DropTime + Settings.RangePickupStartDelay) return false;
            if (item.ManualDropper == this) return false;

            //归属保护：别人的东西不捡，和按键拾取同样的规则
            if (item.Owner != null && item.Owner != this && !IsGroupMember(item.Owner)) return false;
            if (Settings.RangePickupOwnOnly && item.Owner == null) return false;

            if (item.Item == null)
            {
                if (!Settings.RangePickupGold) return false;
                if (!CanGainGold(item.Gold)) { blocked = true; return false; }
                return true;
            }

            ItemInfo info = item.Item.Info;
            if (info == null) return false;
            if (info.Grade < Settings.RangePickupMinGrade) return false;
            if (Settings.RangePickupExcludeTypeSet.Contains(info.Type)) return false;
            if (Settings.RangePickupExcludeNameSet.Count > 0 &&
                (Settings.RangePickupExcludeNameSet.Contains(info.Name) || Settings.RangePickupExcludeNameSet.Contains(info.FriendlyName))) return false;

            if (!CanGainItem(item.Item)) { blocked = true; return false; }
            if (Settings.RangePickupCheckWeight && CurrentBagWeight + item.Item.Weight > Stats[Stat.BagWeight]) { blocked = true; return false; }

            return true;
        }

        private void RangePickupItem(ItemObject ob, bool scripted = false)
        {
            Point location = ob.CurrentLocation;
            if (Settings.RangePickupFlyEffect)
            {
                S.ItemFly fly = new S.ItemFly
                {
                    TargetID = ObjectID,
                    From = ob.CurrentLocation,
                    Image = ob.Item != null ? ob.Item.Image : (ushort)0,
                    Gold = ob.Item == null ? ob.Gold : 0,
                    Beam = ob.Item != null ? ItemObject.GetBeamColour(ob.Item) : (byte)0,
                    Duration = Settings.RangePickupFlyTime
                };
                Enqueue(fly);
                Broadcast(fly);
            }

            if (ob.Item != null)
            {
                UserItem userItem = ob.Item;

                if (userItem.Info.ShowGroupPickup && IsGroupMember(this))
                    for (int j = 0; j < GroupMembers.Count; j++)
                        GroupMembers[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PickedUpItem), Name, userItem.FriendlyName), ChatType.System);

                CurrentMap.RemoveObject(ob);
                ob.Despawn();

                ScriptTriggers.OnPickUp(this, userItem, location, scripted); //脚本触发（feature-script-vars）
                GainItem(userItem);
                Report.ItemChanged(userItem, userItem.Count, 2);
                RecycleSystem.OnPickedUp(this, userItem);
            }
            else
            {
                uint gold = ob.Gold;
                CurrentMap.RemoveObject(ob);
                ob.Despawn();
                GainGold(gold);
            }
        }

        public void ToggleAutoPickup()
        {
            AutoPickupOverride = !RangeAutoPickupActive;
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(AutoPickupOverride.Value ? ServerTextKeys.AutoPickupOn : ServerTextKeys.AutoPickupOff), ChatType.System);
        }
        #endregion
        public void RequestItemInfo(int itemIndex)
        {
            if (itemIndex <= 0 || Connection == null) return;

            var info = Envir.GetItemInfo(itemIndex);
            if (info == null) return;

            Connection.CheckItemInfo(info);
        }

        public void RequestMonsterInfo(int monsterIndex)
        {
            if (monsterIndex <= 0 || Connection == null) return;

            var info = Envir.GetMonsterInfo(monsterIndex);
            if (info == null) return;

            Connection.CheckMonsterInfo(info);
        }

        public void RequestNPCInfo(int npcIndex)
        {
            if (npcIndex <= 0 || Connection == null) return;

            var info = Envir.GetNPCInfo(npcIndex);
            if (info == null) return;

            Connection.CheckNPCInfo(info);
        }

        public void RequestMapInfo(int mapIndex)
        {
            var info = Envir.GetMapInfo(mapIndex);
            if (info != null) CheckMapInfo(info);
        }
        public void TeleportToNPC(uint objectID)
        {
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != objectID) continue;

                if (!ob.Info.CanTeleportTo) return;

                uint cost = (uint)Settings.TeleportToNPCCost;
                if (Account.Gold < cost) return;

                Point p = ob.Front;
                if (!CurrentMap.ValidPoint(p))
                {
                    for (int j = 0; j < 7; j++)
                    {
                        p = Functions.PointMove(CurrentLocation, Functions.ShiftDirection(ob.Direction, j), 1);
                        if (CurrentMap.ValidPoint(p)) break;
                    }
                }

                if (CurrentMap.ValidPoint(p))
                {
                    if (!ScriptTriggers.BeforeSocialEvent(this, "ConfirmMove", ("NEWMAP", CurrentMap.Info.FileName),
                        ("MOVETYPE", "NPC"), ("NPCNAME", ob.Name))) return;
                    Map destination = CurrentMap;
                    if (!ScriptTriggers.BeforeEtTeleport(this, destination, p, "NPC") ||
                        CurrentMap != destination || Dead || Account.Gold < cost) return;
                    Account.Gold -= cost;
                    Enqueue(new S.LoseGold { Gold = cost });
                    Teleport(destination, p);
                }

                break;
            }
        }

        private void RecallMentorPartner()
        {
            if (Dead || Info.Mentor <= 0 || Envir.Time < LastRecallTime) return;
            var related = Envir.Partner(Info, mentor: true);
            if (related == null) return;
            var mentor = Envir.GetPlayer(related.Name);
            if (mentor?.Info?.Mentor != Info.Index || mentor.Dead ||
                CurrentMap.Info.NoPosition || mentor.CurrentMap == null || mentor.CurrentMap.Info.NoPosition) return;
            var destination = mentor.CurrentMap;
            if (CurrentMap.Info.NoRecall || destination.Info.NoRecall || !DungeonSystem.CanBeRecalled(this, destination))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecallOnMap), ChatType.System);
                return;
            }
            if (!ScriptTriggers.BeforeSocialEvent(this, "ConfirmDearRecall", ("TARGETNAME", mentor.Name), ("RECALLTYPE", "师徒")) ||
                !ScriptTriggers.BeforeSocialEvent(mentor, "ConfirmDearRecall", ("TARGETNAME", Name), ("RECALLTYPE", "师徒"))) return;
            if (Teleport(destination, mentor.Front) || Teleport(destination, mentor.CurrentLocation))
                LastRecallTime = Envir.Time + 60000;
        }
        public void SearchMap(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length < 2) return;

            S.SearchMapResult p = new S.SearchMapResult();

            Map map = Envir.GetWorldMap(text);
            if (map != null)
            {
                CheckMapInfo(map.Info);
                p.MapIndex = map.Info.Index;
                Enqueue(p);
                return;
            }

            NPCObject npc = Envir.GetWorldMapNPC(text);
            if (npc != null)
            {
                CheckMapInfo(npc.CurrentMap.Info);
                p.MapIndex = npc.CurrentMap.Info.Index;
                p.NPCIndex = npc.ObjectID;
                Enqueue(p);
                return;
            }

            Enqueue(p);
            return;
        }
        private bool IsGroupMember(MapObject player)
        {
            if (player.Race != ObjectType.Player) return false;
            return GroupMembers != null && GroupMembers.Contains(player);
        }
        public override bool CanGainGold(uint gold)
        {
            return (ulong)gold + Account.Gold <= uint.MaxValue;
        }
        public override void WinGold(uint gold)
        {
            if (GroupMembers == null)
            {
                GainGold(gold);
                return;
            }

            uint count = 0;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject player = GroupMembers[i];
                if (player.CurrentMap == CurrentMap && Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) && !player.Dead)
                    count++;
            }

            if (count == 0 || count > gold)
            {
                GainGold(gold);
                return;
            }
            gold = gold / count;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject player = GroupMembers[i];
                if (player.CurrentMap == CurrentMap && Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) && !player.Dead)
                    player.GainGold(gold);
            }
        }
        public void GainGold(uint gold)
        {
            if (gold == 0) return;

            if (((UInt64)Account.Gold + gold) > uint.MaxValue)
                gold = uint.MaxValue - Account.Gold;

            Account.Gold += gold;

            Enqueue(new S.GainedGold { Gold = gold });
        }
        public void GainCredit(uint credit)
        {
            if (credit == 0) return;

            if (((UInt64)Account.Credit + credit) > uint.MaxValue)
                credit = uint.MaxValue - Account.Credit;

            Account.Credit += credit;

            Enqueue(new S.GainedCredit { Credit = credit });
        }
        public void GainItemMail(UserItem item, int reason)
        {
            Envir.MailCharacter(Info, item: item, reason: reason);
        }
        public bool CanRemoveItem(MirGridType grid, UserItem item)
        {
            //Item  Stuck

            UserItem[] array;
            switch (grid)
            {
                case MirGridType.Inventory:
                    array = Info.Inventory;
                    break;
                case MirGridType.Storage:
                    if (!CanAccessStorage()) return false;
                    array = Account.Storage;
                    break;
                case MirGridType.HeroInventory:
                    array = CurrentHero.Inventory;
                    break;
                default:
                    return false;
            }

            if (RidingMount && item.Info.Type != ItemType.Torch && !BagSlotTable.IsBagIndex(Array.IndexOf(Info.Equipment, item))) //背包专属格骑马也能取（claude/bag-side-slots）
            {
                return false;
            }

            return FreeSpace(array) > 0;
        }
        public bool CheckQuestItem(UserItem uItem, ushort count)
        {
            foreach (var item in Info.QuestInventory.Where(item => item != null && item.Info == uItem.Info))
            {
                if (count > item.Count)
                {
                    count -= item.Count;
                    continue;
                }

                if (count > item.Count) continue;
                count = 0;
                break;
            }

            return count <= 0;
        }
        public bool CanGainQuestItem(UserItem item)
        {
            if (FreeSpace(Info.QuestInventory) > 0) return true;

            if (item.Info.StackSize > 1)
            {
                ushort count = item.Count;

                for (int i = 0; i < Info.QuestInventory.Length; i++)
                {
                    UserItem bagItem = Info.QuestInventory[i];

                    if (!ItemInstanceStore.CanStack(item, bagItem) || bagItem.Count >= bagItem.Info.StackSize) continue;

                    if (bagItem.Count + count <= bagItem.Info.StackSize) return true;

                    count -= (ushort)(bagItem.Info.StackSize - bagItem.Count);
                }
            }

            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCarryMoreQuestItems), ChatType.System);

            return false;
        }
        public void GainQuestItem(UserItem item)
        {
            CheckItem(item);

            UserItem clonedItem = item.Clone();

            Enqueue(new S.GainedQuestItem { Item = clonedItem });

            AddQuestItem(item);
        }
        public void TakeQuestItem(ItemInfo uItem, ushort count)
        {
            for (int o = 0; o < Info.QuestInventory.Length; o++)
            {
                UserItem item = Info.QuestInventory[o];
                if (item == null) continue;
                if (item.Info != uItem) continue;

                if (count > item.Count)
                {
                    Enqueue(new S.DeleteQuestItem { UniqueID = item.UniqueID, Count = item.Count });
                    Info.QuestInventory[o] = null;

                    count -= item.Count;
                    continue;
                }

                Enqueue(new S.DeleteQuestItem { UniqueID = item.UniqueID, Count = count });

                if (count == item.Count)
                    Info.QuestInventory[o] = null;
                else
                    item.Count -= count;
                break;
            }
        }

        public void RequestChatItem(ulong id)
        {
            //Enqueue(new S.ChatItemStats { ChatItemId = id, Stats = whatever });
        }

        public bool RefuseClosed(GameFeature feature)
        {
            if (!Settings.Closed(feature)) return false;
            ReceiveChat(GameFeatures.ClosedNotice, ChatType.System);
            return true;
        }

        public override void ReceiveChat(string text, ChatType type)
        {
            Enqueue(new S.Chat { Message = text, Type = type });
        }
        public void ReceiveOutputMessage(string text, OutputMessageType type)
        {
            Enqueue(new S.SendOutputMessage { Message = text, Type = type });
        }
        public void Opendoor(byte Doorindex)
        {
            //todo: add check for sw doors
            if (CurrentMap.OpenDoor(Doorindex))
            {
                Enqueue(new S.Opendoor() { DoorIndex = Doorindex });
                Broadcast(new S.Opendoor() { DoorIndex = Doorindex });
            }
        }

        #region NPC

        public void CallDefaultNPC(DefaultNPCType type, params object[] value)
        {
            string key = string.Empty;

            switch (type)
            {
                case DefaultNPCType.Login:
                    key = "Login";
                    break;
                case DefaultNPCType.UseItem:
                    if (value.Length < 1) return;
                    key = string.Format("UseItem({0})", value[0]);
                    break;
                case DefaultNPCType.Trigger:
                    if (value.Length < 1) return;
                    key = string.Format("Trigger({0})", value[0]);
                    break;
                case DefaultNPCType.MapCoord:
                    if (value.Length < 3) return;
                    key = string.Format("MapCoord({0},{1},{2})", value[0], value[1], value[2]);
                    break;
                case DefaultNPCType.MapEnter:
                    if (value.Length < 1) return;
                    key = string.Format("MapEnter({0})", value[0]);
                    break;
                case DefaultNPCType.Die:
                    key = "Die";
                    break;
                case DefaultNPCType.LevelUp:
                    key = "LevelUp";
                    break;
                case DefaultNPCType.CustomCommand:
                    if (value.Length < 1) return;
                    key = string.Format("CustomCommand({0})", value[0]);
                    break;
                case DefaultNPCType.OnAcceptQuest:
                    if (value.Length < 1) return;
                    key = string.Format("OnAcceptQuest({0})", value[0]);
                    break;
                case DefaultNPCType.OnFinishQuest:
                    if (value.Length < 1) return;
                    key = string.Format("OnFinishQuest({0})", value[0]);
                    break;
                case DefaultNPCType.Daily:
                    key = "Daily";
                    Info.NewDay = false;
                    ScriptVars.SetInt(this, DailyMark(), DailyNumber());
                    break;
                case DefaultNPCType.Client:
                    key = "Client";
                    break;
            }

            key = string.Format("[@_{0}]", key);

            // 自己找上门的事件（升级、换天、进图这些）没有文字时，不能动玩家正开着的对话和商店。
            bool passive = type is DefaultNPCType.LevelUp or DefaultNPCType.Daily or DefaultNPCType.Die or DefaultNPCType.MapEnter or
                DefaultNPCType.MapCoord or DefaultNPCType.OnAcceptQuest or DefaultNPCType.OnFinishQuest;

            DelayedAction action = new DelayedAction(DelayedType.NPC, Envir.Time, Envir.DefaultNPC.LoadedObjectID, Envir.DefaultNPC.ScriptID, key)
            {
                ScriptBackground = passive,
                // 事件和自定义命令不是对旧窗口的回复。客户端主动打开的页，仍要丢掉倒下前排的请求。
                AllowDeadNpc = type != DefaultNPCType.Client || Dead
            };
            ActionList.Add(action);

            if (!passive) Enqueue(new S.NPCUpdate { NPCID = Envir.DefaultNPC.LoadedObjectID });
        }

        /// <summary>刚跑的页要玩家填字或掷骰子。没有文字也算占着对话，不能还给原来的页。</summary>
        internal bool NpcAwaitsReply;
        internal List<S.Roll> PendingNpcRolls;

        // 倒下以前的页不能继续操作。倒下以后新打开的页仍由脚本核对是否有这个选项。
        internal NPCPage DeathDialogPage;
        internal bool CanAnswerNpc(uint id, string key) => !Dead ||
            id == Envir.DefaultNPC.LoadedObjectID && id == NPCObjectID && NPCPage != null && NPCPage == DeathDialogPage &&
            !string.Equals(key, NPCScript.MainKey, StringComparison.OrdinalIgnoreCase);

        public void CallDefaultNPC(string key)
        {
            if (!CanAnswerNpc(NPCObjectID, key) || NPCObjectID != Envir.DefaultNPC.LoadedObjectID) return;

            if (!Envir.Scripts.TryGetValue(NPCScriptID, out var script)) return;
            script.Call(this, NPCObjectID, key);

            CallNPCNextPage();
        }

        public void CallNPC(uint objectID, string key)
        {
            if (Dead) return;

            bool isMain = string.Equals(key, NPCScript.MainKey, StringComparison.OrdinalIgnoreCase);

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != objectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                ob.CheckVisible(this);

                if (!ob.VisibleLog[Info.Index] || !ob.Visible) return;

                if (isMain && !PKRules.CanUseNPC(this, ob)) return; //红名PK规则：[Restrict] RedCanUseNPC

                var scriptID = NPCScriptID;
                if (objectID != NPCObjectID || isMain)
                {
                    scriptID = ob.ScriptID;
                }

                if (!Envir.Scripts.TryGetValue(scriptID, out var script)) return;
                if (isMain) ScriptTriggers.SocialEvent(this, "ClickNPC", ("NPCNAME", ob.Name));
                script.Call(this, objectID, key);

                break;
            }

            CallNPCNextPage();
        }
        private void CallNPCNextPage()
        {
            //process any new npc calls immediately
            for (int i = 0; i < ActionList.Count; i++)
            {
                if (ActionList[i].Type != DelayedType.NPC || ActionList[i].Time != -1) continue;
                var action = ActionList[i];

                ActionList.RemoveAt(i);
                if (action.FlaggedToRemove) continue;

                CompleteNPC(action.Params, action);
            }
        }

        public void BuyItem(ulong index, ushort count, PanelType type)
        {
            if (Dead || count < 1) return;

            if (NPCPage == null ||
                !(String.Equals(NPCPage.Key, NPCScript.BuySellKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyBackKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyUsedKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.PearlBuyKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuyNewKey, StringComparison.CurrentCultureIgnoreCase) ||
                String.Equals(NPCPage.Key, NPCScript.BuySellNewKey, StringComparison.CurrentCultureIgnoreCase))) return;

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                if (type == PanelType.Buy)
                {
                    NPCScript script = NPCScript.Get(NPCScriptID);
                    script.Buy(this, index, count);
                }
            }
        }
        public void CraftItem(ulong index, ushort count, int[] slots)
        {
            if (Dead || count < 1) return;

            if (!IsAtNPC(NPCScript.CraftKey)) return;

            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                NPCObject ob = CurrentMap.NPCs[i];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                NPCScript script = NPCScript.Get(NPCScriptID);
                script.Craft(this, index, count, slots);
            }
        }


        public void SellItem(ulong uniqueID, ushort count)
        {
            S.SellItem p = new S.SellItem { UniqueID = uniqueID, Count = count };

            if (Dead || count == 0)
            {
                Enqueue(p);
                return;
            }

            if (NPCPage == null || !(String.Equals(NPCPage.Key, NPCScript.BuySellKey, StringComparison.CurrentCultureIgnoreCase) || String.Equals(NPCPage.Key, NPCScript.SellKey, StringComparison.CurrentCultureIgnoreCase)))
            {
                Enqueue(p);
                return;
            }

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1 || count > temp.Count ||
                    (count < temp.Count && temp.Slots.Any(slot => slot != null)))
                {
                    Enqueue(p);
                    return;
                }

                if (temp.Info.Bind.HasFlag(BindMode.DontSell) || ItemInstanceStore.HasMailRule(temp, EtMailRule.Sell) ||
                    SlotBlocks(temp, S.InstanceItemRestrictions.Trade, BindMode.DontSell))
                {
                    Enqueue(p);
                    return;
                }

                if (temp.RentalInformation != null && temp.RentalInformation.BindingFlags.HasFlag(BindMode.DontSell))
                {
                    Enqueue(p);
                    return;
                }

                NPCScript script = NPCScript.Get(NPCScriptID);

                if (script.Types.Count != 0 && !script.Types.Contains(temp.Info.Type))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSellItemHere), ChatType.System);
                    Enqueue(p);
                    return;
                }

                uint payout;
                if (temp.Info.StackSize > 1 && count != temp.Count)
                {
                    UserItem item = temp.Clone();
                    item.UniqueID = Envir.CreateFreshItem(temp.Info).UniqueID;
                    item.Count = count;
                    payout = item.ShopSellPrice(Settings.GoodsSellPercent);

                    if (!CanGainGold(payout))
                    {
                        Enqueue(p);
                        return;
                    }

                    ItemInstanceStore.Copy(temp, item); // 限制、名字跟着分出去的那份
                    temp.Count -= count;
                    temp = item;
                }
                else
                {
                    payout = temp.ShopSellPrice(Settings.GoodsSellPercent);
                    if (!CanGainGold(payout))
                    {
                        Enqueue(p);
                        return;
                    }
                    Info.Inventory[index] = null;
                }

                script.Sell(this, temp);

                if (Settings.GoodsOn)
                {
                    var callingNPC = NPCObject.Get(NPCObjectID);

                    if (callingNPC != null)
                    {
                        if (!callingNPC.BuyBack.ContainsKey(Name)) callingNPC.BuyBack[Name] = new List<UserItem>();

                        if (Settings.GoodsBuyBackMaxStored > 0 && callingNPC.BuyBack[Name].Count >= Settings.GoodsBuyBackMaxStored)
                            callingNPC.BuyBack[Name].RemoveAt(0);

                        temp.BuybackExpiryDate = Envir.Now;
                        callingNPC.BuyBack[Name].Add(temp);
                    }
                }

                p.Success = true;
                Enqueue(p);
                GainGold(payout);
                RefreshBagWeight();

                return;
            }

            Enqueue(p);
        }
        public void RepairItem(ulong uniqueID, bool special = false)
        {
            Enqueue(new S.RepairItem { UniqueID = uniqueID });

            if (Dead) return;

            if (NPCPage == null || (!String.Equals(NPCPage.Key, NPCScript.RepairKey, StringComparison.CurrentCultureIgnoreCase) && !special) || (!String.Equals(NPCPage.Key, NPCScript.SRepairKey, StringComparison.CurrentCultureIgnoreCase) && special)) return;

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1) return;

                if (temp.Info.Bind.HasFlag(BindMode.DontRepair) || ItemInstanceStore.HasMailRule(temp, EtMailRule.Repair) || (temp.Info.Bind.HasFlag(BindMode.NoSRepair) && special))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRepairItem), ChatType.System);
                    return;
                }

                NPCScript script = NPCScript.Get(NPCScriptID);

                if (script.Types.Count != 0 && !script.Types.Contains(temp.Info.Type))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRepairItemHere), ChatType.System);
                    return;
                }

                uint cost;
                uint baseCost;
                if (!special)
                {
                    cost = (uint)(temp.RepairPrice() * script.PriceRate(this));
                    baseCost = (uint)(temp.RepairPrice() * script.PriceRate(this, true));
                }
                else
                {
                    int multiplier = SpecialRepairQuoteMultiplier;
                    cost = temp.SpecialRepairPrice(script.PriceRate(this), multiplier);
                    baseCost = temp.SpecialRepairPrice(script.PriceRate(this, true), multiplier);
                }

                var treasury = ob.Conq?.GuildInfo;
                uint tax = treasury != null && cost > baseCost ? treasury.AcceptableTax(cost - baseCost) : 0;
                if (treasury != null) cost = Math.Min(cost, baseCost) + tax;
                if (cost > Account.Gold)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LowGold), ChatType.System);
                    return;
                }

                Account.Gold -= cost;
                Enqueue(new S.LoseGold { Gold = cost });
                treasury?.CreditTax(tax);

                if (!special && Settings.NormalRepairLosesDurability)
                    temp.MaxDura = (ushort)Math.Max(0, temp.MaxDura - (temp.MaxDura - temp.CurrentDura) / 30);

                temp.CurrentDura = temp.MaxDura;
                temp.DuraChanged = false;

                Enqueue(new S.ItemRepaired { UniqueID = uniqueID, MaxDura = temp.MaxDura, CurrentDura = temp.CurrentDura });
                return;
            }
        }
        public void SendStorage()
        {
            if (Settings.RequireStoragePassword && Account != null && Account.HasStoragePassword && !StorageUnlocked)
            {
                Connection.StorageSent = false;
                return;
            }

            if (Connection.StorageSent) return;
            Connection.StorageSent = true;

            for (int i = 0; i < Account.Storage.Length; i++)
            {
                UserItem item = Account.Storage[i];
                if (item == null) continue;
                //CheckItemInfo(item.Info);
                CheckItem(item);
            }

            Enqueue(new S.UserStorage { Storage = Account.Storage }); // Should be no alter before being sent.
        }

        public void ResetStorageUnlock()
        {
            StorageUnlocked = false;
        }

        public void SetStorageUnlocked(bool unlocked)
        {
            StorageUnlocked = unlocked;
        }

        public bool TryUnlockStorage(string password)
        {
            if (Account == null) return false;
            if (!Account.HasStoragePassword)
            {
                StorageUnlocked = true;
                return true;
            }

            if (!Account.ValidateStoragePassword(password)) return false;

            StorageUnlocked = true;
            return true;
        }

        private bool CanAccessStorage()
        {
            if (!Settings.RequireStoragePassword) return true;

            return Account == null || !Account.HasStoragePassword || StorageUnlocked;
        }

        private bool IsAtNPC(string pageKey)
        {
            return !Dead && NPCPage != null &&
                String.Equals(NPCPage.Key, pageKey, StringComparison.CurrentCultureIgnoreCase) &&
                CurrentMap != null && CurrentMap.NPCs.Any(npc => npc.ObjectID == NPCObjectID &&
                    Functions.InRange(npc.CurrentLocation, CurrentLocation, Globals.DataRange));
        }

        #endregion

        #region Consignment
        public void ConsignItem(ulong uniqueID, uint price, MarketPanelType panelType)
        {
            S.ConsignItem p = new S.ConsignItem { UniqueID = uniqueID };

            if (RefuseClosed(GameFeature.Market) || !IsAtNPC(NPCScript.MarketKey))
            {
                Enqueue(p);
                return;
            }

            switch (panelType)
            {
                case MarketPanelType.Consign:
                    {
                        if (price < Globals.MinConsignment || price > Globals.MaxConsignment)
                        {
                            Enqueue(p);
                            return;
                        }

                        if (Account.Gold < Globals.ConsignmentCost)
                        {
                            Enqueue(p);
                            return;
                        }
                    }
                    break;
                case MarketPanelType.Auction:
                    {
                        if (price < Globals.MinStartingBid || price > Globals.MaxStartingBid)
                        {
                            Enqueue(p);
                            return;
                        }

                        if (Account.Gold < Globals.AuctionCost)
                        {
                            Enqueue(p);
                            return;
                        }
                    }
                    break;
                default:
                    Enqueue(p);
                    return;
            }

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                UserItem temp = null;
                int index = -1;

                for (int i = 0; i < Info.Inventory.Length; i++)
                {
                    temp = Info.Inventory[i];
                    if (temp == null || temp.UniqueID != uniqueID) continue;
                    index = i;
                    break;
                }

                if (temp == null || index == -1)
                {
                    Enqueue(p);
                    return;
                }

                if (!CanListMarketItem(temp))
                {
                    if (WearBound(temp)) ReceiveChat(WearBoundNotice, ChatType.System);
                    Enqueue(p);
                    return;
                }

                MarketItemType type = panelType == MarketPanelType.Consign ? MarketItemType.Consign : MarketItemType.Auction;
                uint cost = panelType == MarketPanelType.Consign ? Globals.ConsignmentCost : Globals.AuctionCost;

                //TODO Check Max Consignment.

                AuctionInfo auction = new AuctionInfo(Info, temp, price, type);

                Account.Auctions.AddLast(auction);
                Envir.Auctions.AddFirst(auction);

                p.Success = true;
                Enqueue(p);

                Info.Inventory[index] = null;

                Account.Gold -= cost;

                Enqueue(new S.LoseGold { Gold = cost });
                RefreshBagWeight();
                return;
            }

            Enqueue(p);
        }

        // 装备里镶着的东西也有自己的限制，整件转手时一起算
        internal static bool SlotBlocks(UserItem item, S.InstanceItemRestrictions action, BindMode modes) =>
            item.Slots != null && item.Slots.Any(slot => slot?.Info != null && (ItemInstanceStore.Blocks(slot, action) || (slot.Info.Bind & modes) != 0 ||
                (slot.RentalInformation != null && (slot.RentalInformation.BindingFlags & modes) != 0)));

        /// <summary>限时的已经到期，买到手马上就没了。</summary>
        internal static bool PastExpiry(UserItem item) => item?.ExpireInfo?.ExpiryDate <= Envir.Now;

        // 只认已经写入的穿戴绑定，没穿过的仍可卖。镶在装备里的也一起核对。
        private static bool WearBound(UserItem item) => item is { SoulBoundId: not -1 } ||
            item?.Slots?.Any(part => part is { SoulBoundId: not -1 }) == true;

        private const string WearBoundNotice = "这件物品已经绑定角色，不能交易或上架。";

        internal static bool CanListMarketItem(UserItem item) =>
            item?.Info != null && !WearBound(item) && !ItemInstanceStore.Blocks(item, S.InstanceItemRestrictions.Trade) &&
            !ItemInstanceStore.HasMailRule(item, EtMailRule.Market | EtMailRule.Sell) &&
            !SlotBlocks(item, S.InstanceItemRestrictions.Trade, BindMode.DontSell | BindMode.DontTrade) &&
            (item.Info.Bind & (BindMode.DontSell | BindMode.DontTrade)) == 0 &&
            (item.RentalInformation == null ||
             (item.RentalInformation.BindingFlags & (BindMode.DontSell | BindMode.DontTrade)) == 0);

        private bool Match(AuctionInfo info)
        {
            return info.ItemType != MarketItemType.PersonalStall && (UserMatch || !info.Expired && !info.Sold)
                && (!UserMatch || ((MarketPanelType == MarketPanelType.Auction && info.ItemType == MarketItemType.Auction) || (MarketPanelType != MarketPanelType.Auction && info.ItemType == MarketItemType.Consign)))
                && ((MatchType == ItemType.Nothing || info.Item.Info.Type == MatchType)
                && (info.Item.Info.Shape >= MinShapes && info.Item.Info.Shape <= MaxShapes)
                && (string.IsNullOrWhiteSpace(MatchName) || info.Item.Info.Name.Replace(" ", "").IndexOf(MatchName, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public void MarketPage(int page)
        {
            if (!UserMatch && MarketPanelType != MarketPanelType.GameShop && RefuseClosed(GameFeature.Market)) return;
            if (Dead || Envir.Time < SearchTime || page < 0) return;
            long start = (long)page * 10;
            if (start != 0 && start >= Search.Count) return;

            if (MarketPanelType != MarketPanelType.GameShop)
            {
                bool failed = true;

                if (NPCPage == null || (!String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase)) || page <= PageSent) return;

                SearchTime = Envir.Time + Globals.SearchDelay;

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;
                    if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;
                    failed = false;
                }

                if (failed)
                {
                    return;
                }
            }

            List<AuctionInfo> listings = new List<AuctionInfo>();
            List<ClientAuction> clientListings = new List<ClientAuction>();

            for (long i = start; i < start + 10 && i < Search.Count; i++)
                listings.Add(Search[(int)i]);

            foreach (var listing in listings)
            {
                clientListings.Add(listing.CreateClientAuction(UserMatch));
            }

            for (int i = 0; i < listings.Count; i++)
            {
                CheckItem(listings[i].Item);
            }

            PageSent = page;
            Enqueue(new S.NPCMarketPage { Listings = clientListings });
        }

        public void GetMarket(string name, ItemType type)
        {
            if (!UserMatch && MarketPanelType != MarketPanelType.GameShop && RefuseClosed(GameFeature.Market)) return;
            Search.Clear();
            MatchName = name.Replace(" ", "");
            MatchType = type;
            PageSent = 0;

            long start = Envir.Stopwatch.ElapsedMilliseconds;

            if (MarketPanelType == MarketPanelType.GameShop)
            {
                //Search = Envir.GameShopList.Where(x => (MatchType == ItemType.Nothing || x.Info.Type == MatchType)
                //&& (x.Info.Shape >= MinShapes && x.Info.Shape <= MaxShapes)
                //&& (string.IsNullOrWhiteSpace(MatchName) || x.Info.Name.Replace(" ", "").IndexOf(MatchName, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            }
            else
            {
                LinkedListNode<AuctionInfo> current = UserMatch ? Account.Auctions.First : Envir.Auctions.First;

                while (current != null)
                {
                    if (Match(current.Value)) Search.Add(current.Value);
                    current = current.Next;
                }
            }

            List<AuctionInfo> listings = new List<AuctionInfo>();
            List<ClientAuction> clientListings = new List<ClientAuction>();

            for (int i = 0; i < 10; i++)
            {
                if (i >= Search.Count) break;
                listings.Add(Search[i]);
            }

            foreach (var listing in listings)
            {
                clientListings.Add(listing.CreateClientAuction(UserMatch));
            }

            for (int i = 0; i < listings.Count; i++)
                CheckItem(listings[i].Item);

            Enqueue(new S.NPCMarket { Listings = clientListings, Pages = (Search.Count - 1) / 10 + 1, UserMode = UserMatch });

            MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MsToMatchItems), Envir.Stopwatch.ElapsedMilliseconds - start, MarketPanelType == MarketPanelType.GameShop ? Envir.GameShopList.Count : (UserMatch ? Account.Auctions.Count : Envir.Auctions.Count)));
        }

        public void MarketSearch(string match, ItemType type)
        {
            if (!UserMatch && MarketPanelType != MarketPanelType.GameShop && RefuseClosed(GameFeature.Market)) return;
            if (Dead || Envir.Time < SearchTime) return;

            SearchTime = Envir.Time + Globals.SearchDelay;

            if (MarketPanelType == MarketPanelType.GameShop)
            {
                GetMarket(match, type);
            }
            else
            {
                if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase)) return;

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;

                    if (!Functions.InRange(CurrentLocation, ob.CurrentLocation, Globals.DataRange)) return;

                    GetMarket(match, type);
                }
            }
        }

        public void MarketBuy(ulong auctionID, uint bidPrice = 0)
        {
            if (MarketPanelType != MarketPanelType.GameShop && RefuseClosed(GameFeature.Market)) return;
            if (Dead)
            {
                Enqueue(new S.MarketFail { Reason = 0 });
                return;
            }

            if (MarketPanelType == MarketPanelType.GameShop)
            {
                foreach (AuctionInfo auction in Search)
                {
                    if (auction.AuctionID != auctionID) continue;
                    if (auction.ItemType != MarketItemType.GameShop) continue;

                    if (auction.Price > Account.Credit)
                    {
                        Enqueue(new S.MarketFail { Reason = 4 });
                        return;
                    }

                    if (!CanGainItem(auction.Item))
                    {
                        Enqueue(new S.MarketFail { Reason = 5 });
                        return;
                    }

                    UserItem item = Envir.CreateFreshItem(auction.Item.Info);

                    Account.Credit -= auction.Price;
                    GainItem(item);
                    Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BoughtItemForCredit), auction.Item.FriendlyName, auction.Price) });
                    MarketSearch(MatchName, MatchType);

                    return;
                }
            }
            else
            {
                if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
                {
                    Enqueue(new S.MarketFail { Reason = 1 });
                    return;
                }

                for (int n = 0; n < CurrentMap.NPCs.Count; n++)
                {
                    NPCObject ob = CurrentMap.NPCs[n];
                    if (ob.ObjectID != NPCObjectID) continue;

                    if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                    foreach (AuctionInfo auction in Search)
                    {
                        if (auction.AuctionID != auctionID) continue;
                        if (auction.ItemType != MarketItemType.Consign && auction.ItemType != MarketItemType.Auction) continue;

                        if (auction.Sold)
                        {
                            Enqueue(new S.MarketFail { Reason = 2 });
                            return;
                        }

                        if (auction.Expired || PastExpiry(auction.Item))
                        {
                            Enqueue(new S.MarketFail { Reason = 3 });
                            return;
                        }

                        if (!Envir.Auctions.Contains(auction))
                        {
                            Enqueue(new S.MarketFail { Reason = 3 });
                            return;
                        }

                        if (WearBound(auction.Item))
                        {
                            Enqueue(new S.MarketFail { Reason = 11 });
                            return;
                        }

                        if (!CanGainItem(auction.Item))
                        {
                            Enqueue(new S.MarketFail { Reason = 5 });
                            return;
                        }

                        if (Account.Auctions.Contains(auction))
                        {
                            Enqueue(new S.MarketFail { Reason = 6 });
                            return;
                        }

                        if (auction.Price > Account.Gold || bidPrice > Account.Gold)
                        {
                            Enqueue(new S.MarketFail { Reason = 4 });
                            return;
                        }

                        if (auction.ItemType == MarketItemType.Consign)
                        {
                            auction.Sold = true;

                            Account.Gold -= auction.Price;

                            Enqueue(new S.LoseGold { Gold = auction.Price });
                            GainItem(auction.Item);

                            Envir.MessageAccount(auction.SellerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SoldItemForGold), auction.Item.FriendlyName, AuctionInfo.SellerProceeds(auction.Price)), ChatType.Hint);
                            Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BoughtItemForGold), auction.Item.FriendlyName, auction.Price) });
                            MarketSearch(MatchName, MatchType);
                        }
                        else
                        {
                            if (bidPrice < auction.Price || bidPrice <= auction.CurrentBid)
                            {
                                Enqueue(new S.MarketFail { Reason = 9 });
                                return;
                            }

                            if (auction.CurrentBuyerInfo != null)
                            {
                                string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.OutbidRefundGold), auction.Item.FriendlyName, auction.CurrentBid);

                                Envir.MailCharacter(auction.CurrentBuyerInfo, gold: auction.CurrentBid, customMessage: message);
                            }

                            auction.CurrentBid = bidPrice;
                            auction.CurrentBuyerIndex = Info.Index;
                            auction.CurrentBuyerInfo = Info;

                            Account.Gold -= bidPrice;
                            Enqueue(new S.LoseGold { Gold = bidPrice });

                            Envir.MessageAccount(auction.SellerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SomeoneBidGoldForItem), auction.Item.FriendlyName, auction.CurrentBid), ChatType.Hint);
                            Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouBidGoldForItem), auction.Item.FriendlyName, auction.CurrentBid) });
                            MarketSearch(MatchName, MatchType);
                        }

                        return;
                    }
                }
            }

            Enqueue(new S.MarketFail { Reason = 7 });
        }

        public void MarketSellNow(ulong auctionID)
        {
            if (RefuseClosed(GameFeature.Market)) return;
            if (Dead)
            {
                Enqueue(new S.MarketFail { Reason = 0 });
                return;
            }

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
            {
                Enqueue(new S.MarketFail { Reason = 1 });
                return;
            }

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                foreach (AuctionInfo auction in Account.Auctions)
                {
                    if (auction.AuctionID != auctionID) continue;

                    if (auction.ItemType != MarketItemType.Auction)
                    {
                        return;
                    }

                    if (auction.CurrentBid <= auction.Price || auction.CurrentBuyerInfo == null)
                    {
                        Enqueue(new S.MarketFail { Reason = 9 });
                        return;
                    }

                    if (auction.Sold && auction.Expired)
                    {
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionSoldAndExpired), Account.AccountID));
                        return;
                    }

                    if (auction.Expired || auction.Sold || PastExpiry(auction.Item) || Envir.Now >= auction.ConsignmentDate.AddDays(Globals.ConsignmentLength))
                    {
                        Enqueue(new S.MarketFail { Reason = 10 });
                        return;
                    }

                    uint cost = auction.CurrentBid;

                    uint gold = AuctionInfo.SellerProceeds(cost);

                    if (!CanGainGold(auction.CurrentBid))
                    {
                        Enqueue(new S.MarketFail { Reason = 8 });
                        return;
                    }

                    auction.Sold = true;

                    string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouWonItemForGold), auction.Item.FriendlyName, auction.CurrentBid);

                    Envir.MailCharacter(auction.CurrentBuyerInfo, item: auction.Item, customMessage: message);
                    Envir.MessageAccount(auction.CurrentBuyerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouBoughtItemForGold), auction.Item.FriendlyName, auction.CurrentBid), ChatType.Hint);

                    Account.Auctions.Remove(auction);
                    Envir.Auctions.Remove(auction);
                    GainGold(gold);
                    Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouSoldItemGoldEarningsCommission), auction.Item.FriendlyName, cost, gold, cost - gold) });
                    MarketSearch(MatchName, MatchType);
                    return;
                }

            }

            Enqueue(new S.MarketFail { Reason = 7 });
        }

        public void MarketGetBack(MarketCollectionMode mode, ulong auctionID)
        {
            AuctionInfo GetAuction(ulong auctionID)
            {
                foreach (var auction in Account.Auctions)
                {
                    if (auction.AuctionID == auctionID)
                        return auction;
                }
                return null;
            }

            bool TakeAuction(AuctionInfo auction)
            {
                if (auction.ItemType == MarketItemType.PersonalStall) return false;

                if (auction.Sold && auction.Expired)
                {
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionSoldExpired), Account.AccountID));
                    return false;
                }

                if (mode == MarketCollectionMode.Any || (mode == MarketCollectionMode.Expired && auction.Expired))
                {
                    if (!auction.Sold || auction.Expired)
                    {
                        if (!CanGainItem(auction.Item))
                        {
                            Enqueue(new S.MarketFail { Reason = 5 });
                            return false;
                        }

                        if (auction.CurrentBuyerInfo != null)
                        {
                            string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AuctionOutbidRefund), auction.Item.FriendlyName, auction.CurrentBid);

                            Envir.MailCharacter(auction.CurrentBuyerInfo, gold: auction.CurrentBid, customMessage: message);
                        }

                        GainItem(auction.Item);
                        return true;
                    }
                }

                if (mode == MarketCollectionMode.Any || (mode == MarketCollectionMode.Sold && auction.Sold))
                {
                    uint cost = auction.ItemType == MarketItemType.Consign ? auction.Price : auction.CurrentBid;

                    if (!CanGainGold(cost))
                    {
                        Enqueue(new S.MarketFail { Reason = 8 });
                        return false;
                    }

                    uint gold = AuctionInfo.SellerProceeds(cost);

                    GainGold(gold);
                    Enqueue(new S.MarketSuccess { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SoldItemEarningsCommission), auction.Item.FriendlyName, cost, gold, cost - gold) });
                    return true;
                }

                return false;
            }


            if (Dead)
            {
                Enqueue(new S.MarketFail { Reason = 0 });
                return;
            }

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.MarketKey, StringComparison.CurrentCultureIgnoreCase))
            {
                Enqueue(new S.MarketFail { Reason = 1 });
                return;
            }

            for (int n = 0; n < CurrentMap.NPCs.Count; n++)
            {
                NPCObject ob = CurrentMap.NPCs[n];
                if (ob.ObjectID != NPCObjectID) continue;
                if (!Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange)) return;

                if (mode == 0)
                {
                    var auction = GetAuction(auctionID);
                    if (auction != null)
                    {
                        if (TakeAuction(auction))
                        {
                            Account.Auctions.Remove(auction);
                            Envir.Auctions.Remove(auction);
                            MarketSearch(MatchName, MatchType);
                            return;
                        }
                    }
                }
                else
                {
                    int count = 0;
                    var node = Account.Auctions.First;
                    while (node != null)
                    {
                        var next = node.Next;

                        var auction = node.Value;
                        if (auction != null)
                        {
                            if (TakeAuction(auction))
                            {
                                Account.Auctions.Remove(node);
                                Envir.Auctions.Remove(auction);
                                count++;
                            }
                        }
                        node = next;
                    }

                    if (count > 0)
                    {
                        MarketSearch(MatchName, MatchType);
                        return;
                    }
                }
            }

            Enqueue(new S.MarketFail { Reason = 7 });
        }

        public void RequestUserName(uint id)
        {
            CharacterInfo Character = Envir.GetCharacterInfo((int)id);
            if (Character != null)
                Enqueue(new S.UserName { Id = (uint)Character.Index, Name = Character.Name });
        }

        #endregion

        #region Awakening

        public void Awakening(ulong UniqueID, AwakeType type)
        {
            if (!IsAtNPC(NPCScript.AwakeningKey))
                return;

            if (type <= AwakeType.None || type > AwakeType.HPMP || (int)type > Awake.AwakeMaterials.Count) return;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item == null || item.UniqueID != UniqueID) continue;

                Awake awake = item.Awake;

                if (item.Info.Bind.HasFlag(BindMode.DontUpgrade))
                {
                    Enqueue(new S.Awakening { result = -1, removeID = -1 });
                    return;
                }

                if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
                {
                    Enqueue(new S.Awakening { result = -1, removeID = -1 });
                    return;
                }

                if (!item.Info.CanAwakening)
                {
                    Enqueue(new S.Awakening { result = -1, removeID = -1 });
                    return;
                }

                if (awake.IsMaxLevel())
                {
                    Enqueue(new S.Awakening { result = -2, removeID = -1 });
                    return;
                }

                if (Info.AccountInfo.Gold < item.AwakeningPrice())
                {
                    Enqueue(new S.Awakening { result = -3, removeID = -1 });
                    return;
                }

                AwakeType current = awake.Type;
                bool fits = awake.CheckAwakening(item, type);
                awake.Type = current; //这里只核对，不改物品
                if (!fits)
                {
                    Enqueue(new S.Awakening { result = -1, removeID = -1 });
                    return;
                }

                if (HasAwakeningNeedMaterials(item, type))
                {
                    Info.AccountInfo.Gold -= item.AwakeningPrice();
                    Enqueue(new S.LoseGold { Gold = item.AwakeningPrice() });

                    bool[] isHit;

                    switch (awake.UpgradeAwake(item, type, out isHit))
                    {
                        case -1:
                            Enqueue(new S.Awakening { result = -1, removeID = -1 });
                            break;
                        case 0:
                            AwakeningEffect(false, isHit);
                            Info.Inventory[i] = null;
                            Enqueue(new S.Awakening { result = 0, removeID = (long)item.UniqueID });
                            break;
                        case 1:
                            Enqueue(new S.RefreshItem { Item = item });
                            AwakeningEffect(true, isHit);
                            Enqueue(new S.Awakening { result = 1, removeID = -1 });
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        public void DowngradeAwakening(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.DowngradeKey))
                return;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item != null)
                {
                    if (item.UniqueID == UniqueID)
                    {
                        if (item.RentalInformation != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDowngradeBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                            return;
                        }

                        if (item.Awake.GetAwakeLevel() == 0)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RemoveFailedLevel0), item.FriendlyName), ChatType.System);
                            return;
                        }

                        if (Info.AccountInfo.Gold >= item.DowngradePrice())
                        {
                            Info.AccountInfo.Gold -= item.DowngradePrice();
                            Enqueue(new S.LoseGold { Gold = item.DowngradePrice() });

                            Awake awake = item.Awake;
                            int result = awake.RemoveAwake();
                            switch (result)
                            {
                                case 0:
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RemoveFailedLevel0), item.FriendlyName), ChatType.System);
                                    break;
                                case 1:
                                    ushort maxDura = (Envir.Random.Next(20) == 0) ? (ushort)Math.Max(1000, item.MaxDura - 1000) : item.MaxDura;
                                    if (maxDura < 1000) maxDura = 1000;

                                    Info.Inventory[i].CurrentDura = (Info.Inventory[i].CurrentDura >= maxDura) ? maxDura : Info.Inventory[i].CurrentDura;
                                    Info.Inventory[i].MaxDura = maxDura;
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RemoveSuccessLevel), item.FriendlyName, item.Awake.GetAwakeLevel()), ChatType.System);
                                    Enqueue(new S.RefreshItem { Item = item });
                                    break;
                                default:
                                    break;
                            }
                        }
                    }
                }
            }
        }

        public void DisassembleItem(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.DisassembleKey))
                return;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];

                if (item == null || item.UniqueID != UniqueID)
                    continue;

                if (item.Info.Bind.HasFlag(BindMode.UnableToDisassemble))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDisassemble), item.FriendlyName), ChatType.System);
                    return;
                }

                if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToDisassemble))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToDisassembleBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                    return;
                }

                if (Info.AccountInfo.Gold >= item.DisassemblePrice())
                {
                    List<ItemInfo> dropList = new List<ItemInfo>();
                    foreach (DropInfo drop in Envir.AwakeningDrops)
                    {
                        if (drop.Item.Grade == item.Info.Grade - 1 ||
                            drop.Item.Grade == item.Info.Grade + 1)
                        {
                            if (Envir.Random.Next((drop.Chance <= 0) ? 1 : drop.Chance) == 0)
                            {
                                dropList.Add(drop.Item);
                            }
                        }

                        if (drop.Item.Grade == item.Info.Grade)
                        {
                            dropList.Add(drop.Item);
                        }
                    }

                    if (dropList.Count == 0) continue;

                    UserItem gainItem = Envir.CreateDropItem(dropList[Envir.Random.Next(dropList.Count)]);
                    if (gainItem == null) continue;
                    gainItem.Count = (ushort)Envir.Random.Next(Math.Min(ushort.MaxValue, (int)((((byte)item.Info.Grade * item.Info.RequiredAmount) / 10) + item.Quality())));
                    if (gainItem.Count < 1) gainItem.Count = 1;

                    if (!CanGainItem(gainItem)) return;

                    Enqueue(new S.LoseGold { Gold = item.DisassemblePrice() });
                    Info.AccountInfo.Gold -= item.DisassemblePrice();

                    Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                    Info.Inventory[i] = null;
                    GainItem(gainItem);
                }
            }
        }

        public void ResetAddedItem(ulong UniqueID)
        {
            if (!IsAtNPC(NPCScript.ResetKey))
                return;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem item = Info.Inventory[i];
                if (item != null)
                {
                    if (item.UniqueID == UniqueID)
                    {
                        if (item.RentalInformation != null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToResetBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                            return;
                        }

                        if (item.RefineAdded != 0)
                        {
                            ReceiveChat("这件装备还没试炼，请先试炼再重置附加属性。", ChatType.System);
                            return;
                        }

                        if (Info.AccountInfo.Gold >= item.ResetPrice())
                        {
                            Info.AccountInfo.Gold -= item.ResetPrice();
                            Enqueue(new S.LoseGold { Gold = item.ResetPrice() });

                            UserItem newItem = new UserItem(item.Info);

                            ushort maxDura = (Envir.Random.Next(20) == 0) ? (ushort)Math.Max(1000, item.MaxDura - 1000) : item.MaxDura;
                            if (maxDura < 1000) maxDura = 1000;

                            newItem.UniqueID = item.UniqueID;
                            newItem.ItemIndex = item.ItemIndex;
                            newItem.CurrentDura = (item.CurrentDura >= maxDura) ? maxDura : item.CurrentDura;
                            newItem.MaxDura = maxDura;
                            newItem.Count = item.Count;
                            newItem.Slots = item.Slots;
                            newItem.Awake = item.Awake;
                            newItem.ExpireInfo = item.ExpireInfo;
                            newItem.SealedInfo = item.SealedInfo;
                            newItem.SoulBoundId = item.SoulBoundId;
                            newItem.WeddingRing = item.WeddingRing;
                            newItem.Identified = item.Identified;
                            newItem.Cursed = item.Cursed;
                            newItem.StrengthenLevel = item.StrengthenLevel; //只洗附加属性，强化等级和来历留着
                            newItem.GMMade = item.GMMade;
                            newItem.IsShopItem = item.IsShopItem;

                            Info.Inventory[i] = newItem;

                            Enqueue(new S.RefreshItem { Item = Info.Inventory[i] });
                        }
                    }
                }
            }
        }

        public void AwakeningNeedMaterials(ulong UniqueID, AwakeType type)
        {
            if (type <= AwakeType.None || type > AwakeType.HPMP) return;

            if (Awake.AwakeMaterials.Count < (int)type)
            {
                return;
            }

            foreach (UserItem item in Info.Inventory)
            {
                if (item != null)
                {
                    if (item.UniqueID == UniqueID)
                    {
                        if (item.Info == null || item.Awake == null) return;
                        int grade = (int)item.Info.Grade - 1;
                        var recipe = Awake.AwakeMaterials[(int)type - 1];
                        if (recipe == null || recipe.Length > 2 || (uint)grade >= (uint)Awake.AwakeMaterialRate.Length ||
                            recipe.Any(row => row == null || grade >= row.Count)) return;

                        byte[] materialCount = new byte[2];
                        byte rate = (byte)(Awake.AwakeMaterialRate[grade] * (float)item.Awake.GetAwakeLevel());
                        for (int i = 0; i < recipe.Length; i++)
                            materialCount[i] = (byte)(recipe[i][grade] + rate);

                        ItemInfo[] materials = new ItemInfo[2];

                        foreach (ItemInfo info in Envir.ItemInfoList)
                        {
                            if (item.Info.Grade == info.Grade &&
                                info.Type == ItemType.Awakening)
                            {
                                if (info.Shape == (short)type - 1)
                                {
                                    materials[0] = info;
                                }
                                else if (info.Shape == 100)
                                {
                                    materials[1] = info;
                                }
                            }
                        }

                        Enqueue(new S.AwakeningNeedMaterials { Materials = materials, MaterialsCount = materialCount });
                        break;
                    }
                }
            }
        }

        public void AwakeningEffect(bool isSuccess, bool[] isHit)
        {
            for (int i = 0; i < 5; i++)
            {
                Enqueue(new S.ObjectEffect { ObjectID = ObjectID, Effect = isHit[i] ? SpellEffect.AwakeningHit : SpellEffect.AwakeningMiss, EffectType = 0, DelayTime = (uint)(i * 500) });
                Broadcast(new S.ObjectEffect { ObjectID = ObjectID, Effect = isHit[i] ? SpellEffect.AwakeningHit : SpellEffect.AwakeningMiss, EffectType = 0, DelayTime = (uint)(i * 500) });
            }

            Enqueue(new S.ObjectEffect { ObjectID = ObjectID, Effect = isSuccess ? SpellEffect.AwakeningSuccess : SpellEffect.AwakeningFail, EffectType = 0, DelayTime = 2500 });
            Broadcast(new S.ObjectEffect { ObjectID = ObjectID, Effect = isSuccess ? SpellEffect.AwakeningSuccess : SpellEffect.AwakeningFail, EffectType = 0, DelayTime = 2500 });
        }

        public bool HasAwakeningNeedMaterials(UserItem item, AwakeType type)
        {
            if (type <= AwakeType.None || type > AwakeType.HPMP || (int)type > Awake.AwakeMaterials.Count ||
                (int)item.Info.Grade < 1 || (int)item.Info.Grade > Awake.AwakeMaterialRate.Length)
                return false;

            Awake awake = item.Awake;

            byte[] materialCount = new byte[2];

            int idx = 0;
            foreach (List<byte> material in Awake.AwakeMaterials[(int)type - 1])
            {
                byte materialRate = (byte)(Awake.AwakeMaterialRate[(int)item.Info.Grade - 1] * (float)awake.GetAwakeLevel());
                materialCount[idx] = material[(int)item.Info.Grade - 1];
                materialCount[idx] += materialRate;
                idx++;
            }

            byte[] currentCount = new byte[2] { 0, 0 };

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem materialItem = Info.Inventory[i];
                if (materialItem != null)
                {
                    if (materialItem.Info.Grade == item.Info.Grade &&
                        materialItem.Info.Type == ItemType.Awakening)
                    {
                        if (materialItem.Info.Shape == ((int)type - 1) &&
                            materialCount[0] - currentCount[0] != 0)
                        {
                            if (materialItem.Count <= materialCount[0] - currentCount[0])
                            {
                                currentCount[0] += (byte)materialItem.Count;
                            }
                            else if (materialItem.Count > materialCount[0] - currentCount[0])
                            {
                                currentCount[0] = materialCount[0];
                            }
                        }
                        else if (materialItem.Info.Shape == 100 &&
                            materialCount[1] - currentCount[1] != 0)
                        {
                            if (materialItem.Count <= materialCount[1] - currentCount[1])
                            {
                                currentCount[1] += (byte)materialItem.Count;
                            }
                            else if (materialItem.Count > materialCount[1] - currentCount[1])
                            {
                                currentCount[1] = materialCount[1];
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < materialCount.Length; i++)
            {
                if (materialCount[i] != currentCount[i])
                {
                    Enqueue(new S.Awakening { result = -4, removeID = -1 });
                    return false;
                }
            }

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] != null)
                {
                    if (Info.Inventory[i].Info.Grade == item.Info.Grade &&
                        Info.Inventory[i].Info.Type == ItemType.Awakening)
                    {
                        if (Info.Inventory[i].Info.Shape == ((int)type - 1) &&
                            currentCount[0] > 0)
                        {
                            if (Info.Inventory[i].Count <= currentCount[0])
                            {
                                Enqueue(new S.DeleteItem { UniqueID = Info.Inventory[i].UniqueID, Count = Info.Inventory[i].Count });
                                currentCount[0] -= (byte)Info.Inventory[i].Count;
                                Info.Inventory[i] = null;
                            }
                            else if (Info.Inventory[i].Count > currentCount[0])
                            {
                                Enqueue(new S.DeleteItem { UniqueID = Info.Inventory[i].UniqueID, Count = currentCount[0] });
                                Info.Inventory[i].Count -= currentCount[0];
                                currentCount[0] = 0;
                            }
                        }
                        else if (Info.Inventory[i].Info.Shape == 100 &&
                            currentCount[1] > 0)
                        {
                            if (Info.Inventory[i].Count <= currentCount[1])
                            {
                                Enqueue(new S.DeleteItem { UniqueID = Info.Inventory[i].UniqueID, Count = Info.Inventory[i].Count });
                                currentCount[1] -= (byte)Info.Inventory[i].Count;
                                Info.Inventory[i] = null;
                            }
                            else if (Info.Inventory[i].Count > currentCount[1])
                            {
                                Enqueue(new S.DeleteItem { UniqueID = Info.Inventory[i].UniqueID, Count = currentCount[1] });
                                Info.Inventory[i].Count -= currentCount[1];
                                currentCount[1] = 0;
                            }
                        }
                    }
                }
            }
            return true;
        }

        #endregion

        #region Groups

        public void SwitchGroup(bool allow)
        {
            Enqueue(new S.SwitchGroup { AllowGroup = allow });

            if (AllowGroup == allow) return;
            AllowGroup = allow;

            // If we just disabled grouping and we’re in a party, leave immediately
            if (!AllowGroup && GroupMembers != null)
                LeaveGroup();
        }

        public void LeaveGroup()
        {
            if (GroupMembers == null) return;

            // Take a snapshot BEFORE modifying
            var oldGroup = GroupMembers.ToList();
            string previousLeader = oldGroup.FirstOrDefault()?.Name ?? Name;

            // Remove self from the group list held by remaining members
            GroupMembers.Remove(this);

            // Notify remaining members
            if (GroupMembers.Count > 1)
            {
                Packet p = new S.DeleteMember { Name = Name };
                for (int i = 0; i < GroupMembers.Count; i++)
                    GroupMembers[i]?.Enqueue(p);
            }
            else if (GroupMembers.Count == 1)
            {
                // Last member loses the group UI
                GroupMembers[0].Enqueue(new S.DeleteGroup());
                GroupMembers[0].GroupMembers = null;
            }

            // Clear self
            GroupMembers = null;
            Enqueue(new S.DeleteGroup());
            ScriptTriggers.SocialEvent(this, "LeaveGroup", ("LEADERNAME", previousLeader));

            // --- Immediate RG enforcement ---
            // Self first
            if (!IsGM && CurrentMap?.Info?.RequiredGroup == true)
                CheckGroupValidityOnMap(); // immediate (no grace)

            // Then all other members that were in the party
            for (int i = 0; i < oldGroup.Count; i++)
            {
                var m = oldGroup[i];
                if (m == null || m == this || m.IsGM) continue;

                if (m.CurrentMap?.Info?.RequiredGroup == true)
                    m.CheckGroupValidityOnMap(); // immediate (no grace)
            }
        }

        public void AddMember(string name)
        {
            if (Envir.Time < NextGroupInviteTime) return;
            NextGroupInviteTime = Envir.Time + Settings.GroupInviteDelay;

            if (GroupMembers != null && GroupMembers[0] != this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                return;
            }

            if (GroupMembers != null && GroupMembers.Count >= Globals.MaxGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouGroupMaxMembers), ChatType.System);
                return;
            }

            // New: leader cannot invite on NoGroup maps
            if (CurrentMap != null && CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotInviteOnSoloMaps), ChatType.System);
                return;
            }

            PlayerObject player = Envir.GetPlayer(name);

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotBeFound), name), ChatType.System);
                return;
            }
            if (player == this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotGroupSelf), ChatType.System);
                return;
            }

            if (!player.AllowGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotAllowGroup), name), ChatType.System);
                return;
            }

            if (player.GroupMembers != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyInAnotherGroup), name), ChatType.System);
                return;
            }

            if (player.GroupInvitation != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyReceivingInviteFromOtherPlayer), name), ChatType.System);
                return;
            }

            if (player.CurrentMap != null && player.CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapTargetCannotAccept, player.Name), ChatType.System);
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapCannotAccept), ChatType.System);
                return;
            }

            SwitchGroup(true);
            player.Enqueue(new S.GroupInvite { Name = Name });
            player.GroupInvitation = this;
        }

        public void DelMember(string name)
        {
            if (GroupMembers == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGroup), ChatType.System);
                return;
            }
            if (GroupMembers[0] != this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotGroupLeader), ChatType.System);
                return;
            }

            PlayerObject player = null;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                if (string.Compare(GroupMembers[i].Name, name, StringComparison.OrdinalIgnoreCase) != 0) continue;
                player = GroupMembers[i];
                break;
            }

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInYourGroup), name), ChatType.System);
                return;
            }

            if (player != this)
                ScriptTriggers.SocialEvent(player, "KickGroupMember", ("LEADERNAME", Name));
            player.LeaveGroup(); // will enforce RG for self & others
            if (player != this)
                ScriptTriggers.GroupLeaderMemberEvent(this, player.Name, added: false);
        }

        public void GroupInvite(bool accept)
        {
            if (GroupInvitation == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInvitedToGroup), ChatType.System);
                return;
            }

            if (!accept)
            {
                GroupInvitation.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DeclinedGroupInvite), Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupMembers != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotJoinGroup), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.GroupMembers != null && GroupInvitation.GroupMembers[0] != GroupInvitation)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NoLongerGroupLeader), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.GroupMembers != null && GroupInvitation.GroupMembers.Count >= Globals.MaxGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GroupMaxMembers), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }
            if (!GroupInvitation.AllowGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInAllowGroup), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }
            if (GroupInvitation.Node == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNoLongerOnline), GroupInvitation.Name), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (CurrentMap != null && CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapCannotAccept), ChatType.System);
                GroupInvitation = null;
                return;
            }

            if (GroupInvitation.CurrentMap != null && GroupInvitation.CurrentMap.Info.NoGroup)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapTargetCannotAccept, GroupInvitation.Name), ChatType.System);
                GroupInvitation.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SoloMapCannotAccept), ChatType.System);
                GroupInvitation = null;
                return;
            }

            bool newParty = GroupInvitation.GroupMembers == null;
            if (newParty)
            {
                PlayerObject inviter = GroupInvitation;
                bool allowed = ScriptTriggers.BeforeGroupCreation(inviter, this);
                if (GroupInvitation != inviter) return;
                if (!allowed || GroupMembers != null || inviter.GroupMembers != null ||
                    inviter.Node == null || !inviter.AllowGroup || inviter.CurrentMap?.Info.NoGroup == true)
                {
                    GroupInvitation = null;
                    return;
                }

                GroupInvitation.GroupMembers = new List<PlayerObject> { GroupInvitation };
                GroupInvitation.Enqueue(new S.AddMember { Name = GroupInvitation.Name });
                GroupInvitation.Enqueue(new S.GroupMembersMap { PlayerName = GroupInvitation.Name, PlayerMap = GroupInvitation.CurrentMap.Info.GameTitle });
                GroupInvitation.Enqueue(new S.SendMemberLocation { MemberName = GroupInvitation.Name, MemberLocation = GroupInvitation.CurrentLocation });
            }

            Packet p = new S.AddMember { Name = Name };
            GroupMembers = GroupInvitation.GroupMembers;
            GroupInvitation = null;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject member = GroupMembers[i];

                member.Enqueue(p);
                Enqueue(new S.AddMember { Name = member.Name });

                if (CurrentMap == member.CurrentMap && Functions.InRange(CurrentLocation, member.CurrentLocation, Globals.DataRange))
                {
                    byte time = Math.Min(byte.MaxValue, (byte)Math.Max(5, (RevTime - Envir.Time) / 1000));

                    member.Enqueue(new S.ObjectHealth { ObjectID = ObjectID, Percent = PercentHealth, Expire = time });
                    Enqueue(new S.ObjectHealth { ObjectID = member.ObjectID, Percent = member.PercentHealth, Expire = time });

                    if (Hero != null)
                        member.Enqueue(new S.ObjectHealth { ObjectID = Hero.ObjectID, Percent = Hero.PercentHealth, Expire = time });

                    if (member.Hero != null)
                        Enqueue(new S.ObjectHealth { ObjectID = member.Hero.ObjectID, Percent = member.Hero.PercentHealth, Expire = time });

                    for (int j = 0; j < member.Pets.Count; j++)
                    {
                        MonsterObject pet = member.Pets[j];
                        Enqueue(new S.ObjectHealth { ObjectID = pet.ObjectID, Percent = pet.PercentHealth, Expire = time });
                    }
                }
            }

            GroupMembers.Add(this);
            var leader = GroupMembers[0];
            if (newParty) ScriptTriggers.SocialEvent(leader, "CreateGroup", ("MEMBERNAME", Name));
            ScriptTriggers.SocialEvent(this, "AddGroupMember", ("LEADERNAME", leader.Name), ("MEMBERNAME", Name));
            ScriptTriggers.GroupLeaderMemberEvent(leader, Name, added: true);

            for (int j = 0; j < Pets.Count; j++)
                Pets[j].BroadcastHealthChange();

            Enqueue(p);
            GroupMemberMapNameChanged();
            GetPlayerLocation();

            // --- Immediate RG sanity after join (both sides) ---
            for (int k = 0; k < GroupMembers.Count; k++)
            {
                var member = GroupMembers[k];
                if (member == null || member.IsGM) continue;
                if (member.CurrentMap?.Info?.RequiredGroup == true)
                    member.CheckGroupValidityOnMap(); // immediate; will return if still under-size on RG
            }
        }

        public void GroupMemberMapNameChanged()
        {
            if (GroupMembers == null) return;

            for (int i = 0; i < GroupMembers.Count; i++)
            {
                PlayerObject member = GroupMembers[i];
                member.Enqueue(new S.GroupMembersMap { PlayerName = Name, PlayerMap = CurrentMap.Info.GameTitle });
                Enqueue(new S.GroupMembersMap { PlayerName = member.Name, PlayerMap = member.CurrentMap.Info.GameTitle });
            }
            Enqueue(new S.GroupMembersMap { PlayerName = Name, PlayerMap = CurrentMap.Info.GameTitle });
        }

        private void DisbandGroup(string reason = null)
        {
            var group = GroupMembers;
            if (group == null || group.Count == 0) return;

            // Snapshot so we can enforce after clearing
            var snapshot = group.ToList();

            // Break links first
            foreach (var member in snapshot)
            {
                if (member == null) continue;
                member.GroupMembers = null;
            }

            // Notify clients
            foreach (var member in snapshot)
            {
                if (member == null) continue;
                member.Enqueue(new S.DeleteGroup());
                if (!string.IsNullOrEmpty(reason))
                    member.ReceiveChat(reason, ChatType.System);
            }

            // --- Immediate RG enforcement for all affected players on RG maps ---
            for (int i = 0; i < snapshot.Count; i++)
            {
                var m = snapshot[i];
                if (m == null || m.IsGM) continue;

                if (m.CurrentMap?.Info?.RequiredGroup == true)
                    m.CheckGroupValidityOnMap(); // immediate (no grace)
            }
        }
        private static bool MapHasGroupRequirement(Map map)
        {
            if (map?.Info == null) return false;
            // treat as restricted only if at least 2 are required
            return map.Info.RequiredGroup && map.Info.RequiredGroupSize >= 2;
        }

        private bool IsValidForGroupRequiredMap()
        {
            var info = CurrentMap?.Info;
            if (info == null) return true;
            if (!(info.RequiredGroup && info.RequiredGroupSize > 1)) return true;

            int requiredSize = Math.Max(2, info.RequiredGroupSize);
            int have = GroupMembers?.Count ?? 0;
            return have >= requiredSize;
        }

        private void ForceLeaveGroupRequiredMap()
        {
            if (IsGM || Node == null) return;

            Map targetMap = LastValidMap ?? Envir.GetMap(BindMapIndex);
            Point targetLocation = LastValidLocation != Point.Empty ? LastValidLocation : BindLocation;

            // Fallbacks to ensure non-RG and valid point
            if (targetMap == null || targetMap.Info == null || targetMap.Info.RequiredGroup)
            {
                SetBind(); // ensures a sane, non-RG bind for your server
                targetMap = Envir.GetMap(BindMapIndex);
                targetLocation = BindLocation;
            }
            if (targetMap == null || !targetMap.ValidPoint(targetLocation))
                targetLocation = new Point(targetMap.Width / 2, targetMap.Height / 2);

            Teleport(targetMap, targetLocation);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNoLongerMeetGroupRequirementsForMap), ChatType.System);
        }

        public void CheckGroupValidityOnMap()
        {
            if (IsGM) return;
            if (Node == null || CurrentMap == null) return;

            if (!CurrentMap.Info.RequiredGroup) return;

            int requiredSize = Math.Max(2, CurrentMap.Info.RequiredGroupSize);
            int have = GroupMembers?.Count ?? 0;

            if (have < requiredSize)
                ForceLeaveGroupRequiredMap();
        }

        #endregion

        #region Heroes
        public void NewHero(C.NewHero p)
        {
            if (!Envir.CanCreateHero(p, Connection, IsGM))
                return;

            int heroCount = Info.Heroes.Count(x => x != null);
            if (heroCount >= Info.MaximumHeroCount)
            {
                Enqueue(new S.NewHero { Result = 4 });
                return;
            }

            bool passedItemCheck = true;
            ItemInfo itemInfo = Envir.GetItemInfo(Settings.HeroSealItemName);
            if (itemInfo != null && FreeSpace(Info.Inventory) == 0)
                passedItemCheck = false;

            if (!passedItemCheck)
            {
                Enqueue(new S.NewHero { Result = 6 });
                return;
            }

            var info = new HeroInfo(p) { Index = ++Envir.NextHeroID };
            Envir.HeroList.Add(info);

            if (itemInfo != null)
            {
                UserItem item = Envir.CreateFreshItem(itemInfo);
                item.AddedStats[Stat.Hero] = info.Index;
                GainItem(item);
            }
            else
                AddHero(info);

            Enqueue(new S.NewHero { Result = 10 });
        }
        public override void RefreshMaxExperience()
        {
            MaxExperience = Level < Settings.ExperienceList.Count ? Settings.ExperienceList[Level - 1] : 0;
        }
        public HeroObject GetHero()
        {
            if (HasHero && HeroSpawned)
                return Hero;

            return null;
        }

        public void SetAutoPotValue(Stat stat, uint value)
        {
            if (!HeroSpawned || !Hero.AutoPot) return;

            if (stat == Stat.HP)
                Hero.AutoHPPercent = (byte)Math.Min(99, value);
            else
                Hero.AutoMPPercent = (byte)Math.Min(99, value);

            Enqueue(new S.SetAutoPotValue() { Stat = stat, Value = value });
        }

        public void SetAutoPotItem(MirGridType Grid, int ItemIndex)
        {
            if (!HeroSpawned || !Hero.AutoPot) return;

            if (Envir.GetItemInfo(ItemIndex) == null)
                ItemIndex = 0;

            if (Grid == MirGridType.HeroHPItem)
                Hero.HPItemIndex = ItemIndex;
            else
                Hero.MPItemIndex = ItemIndex;
            Enqueue(new S.SetAutoPotItem() { Grid = Grid, ItemIndex = ItemIndex });
        }

        public void SetHeroBehaviour(HeroBehaviour behaviour)
        {
            if (!HeroSpawned) return;
            if (Info.HeroBehaviour == behaviour) return;

            Info.HeroBehaviour = behaviour;
            Enqueue(new S.SetHeroBehaviour() { Behaviour = behaviour });

            Hero.Target = null;
            Hero.SearchTime = 0;
        }

        public void ChangeHero(int index)
        {
            if (index < 1 || Info.Heroes == null || index >= Info.Heroes.Length) return;
            bool respawn = Info.HeroSpawned;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.None });
            }

            HeroInfo temp = Info.Heroes[index];
            Info.Heroes[index] = Info.Heroes[0];
            Info.Heroes[0] = temp;
            CurrentHero = Info.Heroes[0];

            Enqueue(new S.ChangeHero() { FromIndex = index - 1 });

            if (Info.Heroes[0] == null || !respawn)
            {
                Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.Unsummoned });
                return;
            }

            SummonHero();
        }
        #endregion

        #region Guilds

        internal const string GuildNameHint = "行会名须为 3 至 20 个字符，只能使用汉字、英文字母、数字、下划线和横线。";

        internal static bool TryGuildName(string value, out string name)
        {
            name = value?.Trim() ?? "";
            return name.Length is >= 3 and <= 20 && name.All(c =>
                char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or >= '\u3400' and <= '\u4dbf' or >= '\u4e00' and <= '\u9fff');
        }

        public bool CreateGuild(string guildName)
        {
            if (!TryGuildName(guildName, out guildName))
            {
                ReceiveChat(GuildNameHint, ChatType.System);
                return false;
            }
            if ((MyGuild != null) || (Info.GuildIndex != -1)) return false;
            if (Envir.GetGuild(guildName) != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildAlreadyExists, guildName), ChatType.System);
                return false;
            }

            if (Info.Level < Settings.Guild_RequiredLevel)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LevelNotEnoughCreateGuild), Settings.Guild_RequiredLevel), ChatType.System);
                return false;
            }

            if (!Info.AccountInfo.AdminAccount && String.Equals(guildName, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotCreateNewbieGuild), ChatType.System);
                return false;
            }

            if (!Info.AccountInfo.AdminAccount && Settings.Guild_CreationCostList.Any(cost =>
                !string.IsNullOrEmpty(cost.ItemName) && cost.Item == null))
            {
                ReceiveChat("建会要的东西没配好，请联系管理员。", ChatType.System);
                return false;
            }

            if (!ScriptTriggers.BeforeSocialEvent(this, "CreateGuildBefore", ("GUILDNAME", guildName))) return false;
            if (MyGuild != null || Info.GuildIndex != -1 || Envir.GetGuild(guildName) != null) return false;
            if (!Info.AccountInfo.AdminAccount)
            {
                //check if we have the required items
                for (int i = 0; i < Settings.Guild_CreationCostList.Count; i++)
                {
                    GuildItemVolume Required = Settings.Guild_CreationCostList[i];
                    if (string.IsNullOrEmpty(Required.ItemName))
                    {
                        if (Info.AccountInfo.Gold < Required.Amount)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.InsufficientGoldCreateGuild), Required.Amount), ChatType.System);
                            return false;
                        }
                    }
                    else
                    {
                        ushort count = (ushort)Math.Min(Required.Amount, ushort.MaxValue);

                        foreach (var item in Info.Inventory.Where(item => item != null && item.Info == Required.Item))
                        {
                            if ((Required.Item.Type == ItemType.Ore) && (item.CurrentDura / 1000 > Required.Amount))
                            {
                                count = 0;
                                break;
                            }
                            if (item.Count > count)
                                count = 0;
                            else
                                count = (ushort)(count - item.Count);
                            if (count == 0) break;
                        }
                        if (count != 0)
                        {
                            if (Required.Amount == 1)
                                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RequiredToCreateGuild), Required.Item.FriendlyName), ChatType.System);
                            else
                            {
                                if (Required.Item.Type == ItemType.Ore)
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemPurityRequiredForGuildCreation), Required.Item.FriendlyName, Required.Amount / 1000), ChatType.System);
                                else
                                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.InsufficientNeedCreateGuild), Required.Item.FriendlyName, Required.Amount), ChatType.System);
                            }
                            return false;
                        }
                    }
                }

                //take the required items
                for (int i = 0; i < Settings.Guild_CreationCostList.Count; i++)
                {
                    GuildItemVolume Required = Settings.Guild_CreationCostList[i];
                    if (string.IsNullOrEmpty(Required.ItemName))
                    {
                        if (Info.AccountInfo.Gold >= Required.Amount)
                        {
                            Info.AccountInfo.Gold -= Required.Amount;
                            Enqueue(new S.LoseGold { Gold = Required.Amount });
                        }
                    }
                    else
                    {
                        ushort count = (ushort)Math.Min(Required.Amount, ushort.MaxValue);

                        for (int o = 0; o < Info.Inventory.Length; o++)
                        {
                            UserItem item = Info.Inventory[o];
                            if (item == null) continue;
                            if (item.Info != Required.Item) continue;

                            if ((Required.Item.Type == ItemType.Ore) && (item.CurrentDura / 1000 > Required.Amount))
                            {
                                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                                Info.Inventory[o] = null;
                                break;
                            }
                            if (count > item.Count)
                            {
                                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                                Info.Inventory[o] = null;
                                count -= item.Count;
                                continue;
                            }

                            Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = (ushort)count });
                            if (count == item.Count)
                                Info.Inventory[o] = null;
                            else
                                item.Count -= (ushort)count;
                            break;
                        }
                    }
                }
                RefreshStats();
            }

            //make the guild
            var guildInfo = new GuildInfo(this, guildName) { GuildIndex = ++Envir.NextGuildID };
            Envir.GuildList.Add(guildInfo);

            GuildObject guild = new GuildObject(guildInfo);
            Info.GuildIndex = guildInfo.GuildIndex;

            MyGuild = guild;
            MyGuildRank = guild.FindRank(Name);
            GuildMembersChanged = true;
            GuildNoticeChanged = true;
            GuildCanRequestItems = true;

            //tell us we now have a guild
            BroadcastInfo();
            MyGuild.SendGuildStatus(this);

            return true;
        }

        public void EditGuildMember(string Name, string RankName, byte RankIndex, byte ChangeType)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                return;
            }
            switch (ChangeType)
            {
                case 0: //add member
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanRecruit))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedRecruitMembers), ChatType.System);
                        return;
                    }

                    if (Name == "") return;

                    PlayerObject player = Envir.GetPlayer(Name);
                    if (player == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsNotOnline), Name), ChatType.System);
                        return;
                    }
                    if ((player.MyGuild != null) || (player.MyGuildRank != null) || (player.Info.GuildIndex != -1))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyInGuild), Name), ChatType.System);
                        return;
                    }
                    if (!player.EnableGuildInvite)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.DisablingGuildInvites), Name), ChatType.System);
                        return;
                    }
                    if (player.PendingGuildInvite != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildInvitePending), Name), ChatType.System);
                        return;
                    }

                    if (MyGuild.IsAtWar())
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecruitDuringWar), ChatType.System);
                        return;
                    }

                    player.Enqueue(new S.GuildInvite { Name = MyGuild.Name });
                    player.PendingGuildInvite = MyGuild;
                    break;
                case 1: //delete member
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanKick))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRemoveMembers), ChatType.System);
                        return;
                    }
                    if (Name == "") return;

                    // 把自己请出去和退会是一回事，行会战没打完都不行。
                    if (Name == Info.Name && MyGuild.IsAtWar())
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotLeaveGuildAtWar), ChatType.System);
                        return;
                    }

                    if (!MyGuild.DeleteMember(this, Name))
                    {
                        return;
                    }
                    break;
                case 2: //promote member (and it'll auto create a new rank at bottom if the index > total ranks!)
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeOtherRank), ChatType.System);
                        return;
                    }
                    if (Name == "") return;
                    MyGuild.ChangeRank(this, Name, RankIndex, RankName);
                    break;
                case 3: //change rank name
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    if ((RankName == "") || (RankName.Length < 3))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RankNameTooShort), ChatType.System);
                        return;
                    }
                    if (RankName.Contains("\\") || RankName.Length > 20)
                    {
                        return;
                    }
                    if (!MyGuild.ChangeRankName(this, RankName, RankIndex))
                        return;
                    break;
                case 4: //new rank
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    if (MyGuild.Ranks.Count > 254)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreRankSlotsAvailable), ChatType.System);
                        return;
                    }
                    MyGuild.NewRank(this);
                    break;
                case 5: //change rank setting
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeRank))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotAllowedChangeRank), ChatType.System);
                        return;
                    }
                    int temp;

                    if (!int.TryParse(RankName, out temp))
                    {
                        return;
                    }
                    MyGuild.ChangeRankOption(this, RankIndex, temp, Name);
                    break;
            }
        }
        public void EditGuildNotice(List<string> notice)
        {
            if (TextBanned()) return;
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotInGuild), ChatType.System);
                return;
            }
            if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeNotice))
            {

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNoticeChangeNotAllowed), ChatType.System);
                return;
            }
            if (notice == null || notice.Count > Globals.MaxGuildNoticeLines)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNoticeMaxLines), ChatType.System);
                return;
            }
            if (notice.Any(row => row == null || row.Length > Globals.MaxGuildNoticeLineLength))
            {
                ReceiveChat($"行会公告每行最多 {Globals.MaxGuildNoticeLineLength} 字，请分行后再保存。", ChatType.System);
                return;
            }
            MyGuild.NewNotice(notice);
            ScriptTriggers.SocialEvent(this, "GuildNoticeChanged", ("GUILDNAME", MyGuild.Name),
                ("NOTICE", string.Join(" | ", notice)));
        }
        public void GuildInvite(bool accept)
        {
            if (PendingGuildInvite == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNotInvited), ChatType.System);
                return;
            }
            if (!accept)
            {
                PendingGuildInvite = null;
                return;
            }
            var guild = PendingGuildInvite;
            bool CurrentInvitation() => PendingGuildInvite == guild &&
                Envir.GetGuild(guild.Guildindex) == guild && MyGuild == null && Info.GuildIndex == -1;

            if (!CurrentInvitation())
            {
                PendingGuildInvite = null;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNotInvited), ChatType.System);
                return;
            }
            if (!guild.HasRoom())
            {
                PendingGuildInvite = null;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildInviteFull), guild.Name), ChatType.System);
                return;
            }
            if (guild.IsAtWar())
            {
                PendingGuildInvite = null;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotRecruitDuringWar), ChatType.System);
                return;
            }
            // 入会前的脚本可能修改行会或换发邀请。只消费原来这一份。
            if (!ScriptTriggers.BeforeGuildAdmission(this, guild) || !CurrentInvitation() || !guild.HasRoom())
            {
                if (PendingGuildInvite == guild) PendingGuildInvite = null;
                return;
            }
            guild.NewMember(this);
            Info.GuildIndex = guild.Guildindex;
            MyGuild = guild;
            MyGuildRank = guild.FindRank(Name);
            GuildMembersChanged = true;
            GuildNoticeChanged = true;
            //tell us we now have a guild
            BroadcastInfo();
            MyGuild.SendGuildStatus(this);
            PendingGuildInvite = null;
            EnableGuildInvite = false;
            GuildCanRequestItems = true;
            //refresh guildbuffs
            RefreshStats();
            if (MyGuild.BuffList.Count > 0)
                Enqueue(new S.GuildBuffList() { ActiveBuffs = MyGuild.BuffList });
            ScriptTriggers.PlayerJoinedGuild(this, MyGuild);
        }
        public void RequestGuildInfo(byte Type)
        {
            if (MyGuild == null) return;
            if (MyGuildRank == null) return;
            switch (Type)
            {
                case 0://notice
                    if (GuildNoticeChanged)
                        Enqueue(new S.GuildNoticeChange() { notice = MyGuild.Info.Notice });
                    GuildNoticeChanged = false;
                    break;
                case 1://memberlist
                    if (GuildMembersChanged)
                        Enqueue(new S.GuildMemberChange() { Status = 255, Ranks = MyGuild.Ranks });
                    break;
            }
        }
        public void GuildNameReturn(string Name)
        {
            if (!CanCreateGuild) return;
            CanCreateGuild = false;
            if (Name == "") return; // 客户端取消
            if (MyGuild != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyInGuild), ChatType.System);
                return;
            }
            CreateGuild(Name);
        }
        public void GuildStorageGoldChange(byte type, uint amount)
        {
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotPartOfGuild), ChatType.System);
                return;
            }

            if (!InSafeZone)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseGuildStorageOutsideSafezones), ChatType.System);
                return;
            }

            if (type == 0)//donate
            {
                if (Account.Gold < amount)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientGold), ChatType.System);
                    return;
                }

                if ((MyGuild.Gold + (ulong)amount) > uint.MaxValue)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildGoldLimitReached), ChatType.System);
                    return;
                }

                Account.Gold -= amount;
                MyGuild.Gold += amount;
                Enqueue(new S.LoseGold { Gold = amount });
                MyGuild.SendServerPacket(new S.GuildStorageGoldChange() { Type = 0, Name = Info.Name, Amount = amount });
                MyGuild.NeedSave = true;
            }
            else
            {
                if (MyGuild.Gold < amount)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientGold), ChatType.System);
                    return;
                }

                if (!CanGainGold(amount))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GoldLimitReached), ChatType.System);
                    return;
                }

                if (MyGuildRank.Index != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientRank), ChatType.System);
                    return;
                }

                MyGuild.Gold -= amount;
                GainGold(amount);
                MyGuild.SendServerPacket(new S.GuildStorageGoldChange() { Type = 1, Name = Info.Name, Amount = amount });
                MyGuild.NeedSave = true;
            }
        }

        /// <summary>东西自己、租来的、镶在上面的，有一样不让交易就算。</summary>
        private static bool NoTrade(UserItem item) =>
            WearBound(item) || ItemInstanceStore.Blocks(item, S.InstanceItemRestrictions.Trade) ||
            item.Info.Bind.HasFlag(BindMode.DontTrade) ||
            SlotBlocks(item, S.InstanceItemRestrictions.Trade, BindMode.DontTrade) ||
            item.RentalInformation?.BindingFlags.HasFlag(BindMode.DontTrade) == true;

        public void GuildStorageItemChange(byte type, int from, int to)
        {
            S.GuildStorageItemChange p = new S.GuildStorageItemChange { Type = (byte)(3 + type), From = from, To = to };
            if ((MyGuild == null) || (MyGuildRank == null))
            {
                Enqueue(p);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotPartOfGuild), ChatType.System);
                return;
            }

            if (!InSafeZone && type != 3)
            {
                Enqueue(p);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildStorageOutsideSafezone), ChatType.System);
                return;
            }

            switch (type)
            {
                case 0://store
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanStoreItem))
                    {
                        Enqueue(p);
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoPermissionGuildStorage), ChatType.System);
                        return;
                    }
                    if (from < 0 || from >= Info.Inventory.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (to < 0 || to >= MyGuild.StoredItems.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (Info.Inventory[from] == null)
                    {
                        Enqueue(p);
                        return;
                    }
                    // 行会仓库可以交由他人取走，不属于同账号角色共用的个人仓库。
                    if (ItemInstanceStore.HasAccountOrAddressBinding(Info.Inventory[from]) ||
                        ItemInstanceStore.Blocks(Info.Inventory[from], S.InstanceItemRestrictions.Store) ||
                        Info.Inventory[from].Info.Bind.HasFlag(BindMode.DontStore) ||
                        SlotBlocks(Info.Inventory[from], S.InstanceItemRestrictions.Store, BindMode.DontStore))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (Info.Inventory[from].RentalInformation != null && Info.Inventory[from].RentalInformation.BindingFlags.HasFlag(BindMode.DontStore))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (NoTrade(Info.Inventory[from])) // 放进去别人就能取走，等于交易
                    {
                        Enqueue(p);
                        ReceiveChat(WearBound(Info.Inventory[from]) ? WearBoundNotice :
                            "这件东西不让交易，不能放进行会仓库。", ChatType.System);
                        return;
                    }
                    if (MyGuild.StoredItems[to] != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TargetSlotNotEmpty), ChatType.System);
                        Enqueue(p);
                        return;
                    }
                    MyGuild.StoredItems[to] = new GuildStorageItem() { Item = Info.Inventory[from], UserId = Info.Index };
                    Info.Inventory[from] = null;
                    RefreshBagWeight();
                    MyGuild.SendItemInfo(MyGuild.StoredItems[to].Item);
                    MyGuild.SendServerPacket(new S.GuildStorageItemChange() { Type = 0, User = Info.Index, Item = MyGuild.StoredItems[to], To = to, From = from });
                    MyGuild.NeedSave = true;
                    break;
                case 1://retrieve
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanRetrieveItem))
                    {

                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoPermissionGuildStorageRetrieve), ChatType.System);
                        return;
                    }
                    if (from < 0 || from >= MyGuild.StoredItems.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (to < 0 || to >= Info.Inventory.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (Info.Inventory[to] != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TargetSlotNotEmpty), ChatType.System);
                        Enqueue(p);
                        return;
                    }
                    if (MyGuild.StoredItems[from] == null)
                    {
                        Enqueue(p);
                        return;
                    }
                    //「不能存仓」只管存进去，已经在里面的要能取出来
                    Info.Inventory[to] = MyGuild.StoredItems[from].Item;
                    MyGuild.StoredItems[from] = null;
                    MyGuild.SendServerPacket(new S.GuildStorageItemChange() { Type = 1, User = Info.Index, To = to, From = from });
                    RefreshBagWeight();
                    MyGuild.NeedSave = true;
                    break;
                case 2: // Move Item
                    GuildStorageItem q = null;
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanStoreItem))
                    {
                        Enqueue(p);
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoGuildStorageMovePermission), ChatType.System);
                        return;
                    }
                    if (from < 0 || from >= MyGuild.StoredItems.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (to < 0 || to >= MyGuild.StoredItems.Length)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (MyGuild.StoredItems[from] == null)
                    {
                        Enqueue(p);
                        return;
                    }
                    if (MyGuild.StoredItems[from].Item.Info.Bind.HasFlag(BindMode.DontStore))
                    {
                        Enqueue(p);
                        return;
                    }
                    if (MyGuild.StoredItems[to] != null)
                    {
                        q = MyGuild.StoredItems[to];
                    }
                    MyGuild.StoredItems[to] = MyGuild.StoredItems[from];
                    if (q != null) MyGuild.StoredItems[from] = q;
                    else MyGuild.StoredItems[from] = null;

                    MyGuild.SendItemInfo(MyGuild.StoredItems[to].Item);

                    if (MyGuild.StoredItems[from] != null) MyGuild.SendItemInfo(MyGuild.StoredItems[from].Item);

                    MyGuild.SendServerPacket(new S.GuildStorageItemChange() { Type = 2, User = Info.Index, Item = MyGuild.StoredItems[to], To = to, From = from });
                    MyGuild.NeedSave = true;
                    break;
                case 3://request list
                    if (!GuildCanRequestItems) return;
                    GuildCanRequestItems = false;
                    for (int i = 0; i < MyGuild.StoredItems.Length; i++)
                    {
                        if (MyGuild.StoredItems[i] == null) continue;
                        UserItem item = MyGuild.StoredItems[i].Item;
                        if (item == null) continue;
                        //CheckItemInfo(item.Info);
                        CheckItem(item);
                    }
                    Enqueue(new S.GuildStorageList() { Items = MyGuild.StoredItems });
                    break;
            }

        }
        public void GuildWarReturn(string Name)
        {
            if (MyGuild == null || MyGuildRank != MyGuild.Ranks[0]) return;

            GuildObject enemyGuild = Envir.GetGuild(Name);

            if (enemyGuild == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildNotFound), Name), ChatType.System);
                return;
            }

            if (MyGuild == enemyGuild)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarOwnGuild), ChatType.System);
                return;
            }

            if (enemyGuild.Name == Settings.NewbieGuild)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotWarNewPlayersGuild), ChatType.System);
                return;
            }

            if (MyGuild.WarringGuilds.Contains(enemyGuild))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyAtWarWithGuild), ChatType.System);
                return;
            }

            if (MyGuild.Gold < Settings.Guild_WarCost)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBankFundsInsufficient), ChatType.System);
                return;
            }

            if (MyGuild.GoToWar(enemyGuild))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouStartedWarWith), Name), ChatType.System);
                enemyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasStartedWar), MyGuild.Name), ChatType.System);

                MyGuild.Gold -= Settings.Guild_WarCost;
                MyGuild.NeedSave = true;
                MyGuild.SendServerPacket(new S.GuildStorageGoldChange() { Type = 2, Name = Info.Name, Amount = Settings.Guild_WarCost });
            }
        }

        public override bool AtWar(HumanObject attacker)
        {
            if (CurrentMap.Info.Fight) return true;

            if (MyGuild == null) return false;

            if (attacker is PlayerObject playerAttacker)
            {
                if (attacker == null || playerAttacker.MyGuild == null) return false;

                if (!MyGuild.WarringGuilds.Contains(playerAttacker.MyGuild)) return false;
            }

            return true;
        }
        protected override void CleanUp()
        {
            base.CleanUp();
            Account = null;
        }

        public void GuildBuffUpdate(byte type, int id)
        {
            if (MyGuild == null) return;
            if (MyGuildRank == null) return;
            if (id < 0) return;
            switch (type)
            {
                case 0://request info list
                    if (RequestedGuildBuffInfo) return;
                    Enqueue(new S.GuildBuffList() { GuildBuffs = Settings.Guild_BuffList });
                    break;
                case 1://buy the buff
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanActivateBuff))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoCorrectGuildRank), ChatType.System);
                        return;
                    }
                    GuildBuffInfo BuffInfo = Envir.FindGuildBuffInfo(id);
                    if (BuffInfo == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffNotExist), ChatType.System);
                        return;
                    }
                    if (MyGuild.GetBuff(id) != null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffAlreadyObtained), ChatType.System);
                        return;
                    }
                    if (MyGuild.Info.Level < BuffInfo.LevelRequirement)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildLevelRequirementNotMet, BuffInfo.LevelRequirement), ChatType.System);
                        return;
                    }
                    if (MyGuild.Info.SparePoints < BuffInfo.PointsRequirement)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildSparePointsInsufficient, BuffInfo.PointsRequirement), ChatType.System);
                        return;
                    }
                    uint activationCost = 0;
                    bool requiresGold = BuffInfo.TimeLimit > 0 && BuffInfo.ActivationCost > 0;
                    if (requiresGold)
                    {
                        activationCost = (uint)BuffInfo.ActivationCost;
                        if (MyGuild.Gold < activationCost)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBankFundsInsufficient), ChatType.System);
                            return;
                        }
                    }
                    if (MyGuild.NewBuff(id))
                    {
                        bool hasPointCost = BuffInfo.PointsRequirement > 0;
                        if (requiresGold && hasPointCost)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessPointsGold, Name, BuffInfo.Name, BuffInfo.PointsRequirement, activationCost));
                        }
                        else if (requiresGold)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessGold, Name, BuffInfo.Name, activationCost));
                        }
                        else if (hasPointCost)
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessPoints, Name, BuffInfo.Name, BuffInfo.PointsRequirement));
                        }
                        else
                        {
                            MyGuild.SendMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildBuffPurchaseSuccessFree, Name, BuffInfo.Name));
                        }
                    }
                    break;
                case 2://activate the buff
                    if (!MyGuildRank.Options.HasFlag(GuildRankOptions.CanActivateBuff))
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IncorrectGuildRank), ChatType.System);
                        return;
                    }
                    GuildBuff Buff = MyGuild.GetBuff(id);
                    if (Buff == null)
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.BuffNotObtained), ChatType.System);
                        return;
                    }
                    if ((MyGuild.Gold < Buff.Info.ActivationCost) || (Buff.Active)) return;
                    MyGuild.ActivateBuff(id);
                    break;
            }
        }

        public void GetGuildTerritories(int page)
        {
            if (Dead) return;

            List<ClientGTMap> tempList = new List<ClientGTMap>();

            if (page < 0) return;

            long first = (long)page * 7;
            var max = Math.Min(Envir.GTMapList.Count, first + 7);
            for (long i = first; i < max; i++)
                tempList.Add(Envir.GTMapList[(int)i].ToClientGTMap());

            Enqueue(new S.GuildTerritoryPage { Listings = tempList, length = Envir.GTMapList.Count });
        }

        public void PurchaseGuildTerritory(string owner, int seen = 0)
        {
            var gt = Envir.GTMapList.FirstOrDefault(x => x.Owner == owner);

            if (gt == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.OwnerGuildNotFound), ChatType.System);
                return;
            }

            if (gt.Price <= 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritoryNoLongerForSale), ChatType.System);
                return;
            }

            if (seen > 0 && seen != gt.Price)
            {
                ReceiveChat($"这块领地现在卖 {gt.Price:N0} 金币，和刚才看到的不一样，请看清楚再买。", ChatType.System);
                return;
            }

            if (MyGuild == null || MyGuildRank == null || MyGuildRank.Index != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildLeaderToPurchaseTerritory), ChatType.System);
                return;
            }

            if (gt.Owner == MyGuild.Name)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyOwnTerritory), ChatType.System);
                return;
            }

            if (MyGuild.HasGT)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyOwnATerritory), ChatType.System);
                return;
            }

            if (MyGuild.Gold < gt.Price)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.InsufficientFunds), ChatType.System);
                return;
            }

            MyGuild.Gold -= (uint)gt.Price;
            MyGuild.NeedSave = true;
            MyGuild.SendServerPacket(new S.GuildStorageGoldChange { Type = 2, Amount = (uint)gt.Price });
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildTerritoryPurchaseProcess24Hrs), ChatType.System);

            // 没主的领地主人写的是 None，正好叫这个名字的行会不是卖家
            GuildObject guild = Envir.GetGuild(gt.Owner);
            if (guild != null && guild.GTIndex == gt.Index)
            {
                guild.Gold = (uint)Math.Min(uint.MaxValue, (long)guild.Gold + gt.Price);
                guild.SendServerPacket(new S.GuildStorageGoldChange { Type = 3, Amount = (uint)gt.Price });
                guild.EndGT();
                guild.SendServerPacket(new S.Chat
                {
                    Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritorySold),
                    Type = ChatType.System
                });
            }

            MyGuild.GTIndex = gt.Index;
            MyGuild.GTRent = DateTime.Now.AddDays(Settings.GTDays + 1);
            MyGuild.GTBegin = DateTime.Now.AddDays(1);
            MyGuild.GTKey = Envir.Random.Next(100, int.MaxValue - 100);
            MyGuild.GTPrice = 0;
            gt.Owner = MyGuild.Name;
            gt.Leader = MyGuild.Ranks[0].Members[0].Name;
            if (MyGuild.Ranks[0].Members.Count > 1)
                gt.Leader2 = MyGuild.Ranks[0].Members[1].Name;
            gt.Price = 0;
            gt.Key = MyGuild.GTKey;
            gt.Days = (Envir.Now - MyGuild.GTRent).Days;
            gt.Begin = (int)Math.Max(0, (MyGuild.GTBegin - Envir.Now).TotalSeconds);
        }
        #endregion

        #region Trading

        public void DepositTradeItem(int from, int to)
        {
            S.DepositTradeItem p = new S.DepositTradeItem { From = from, To = to, Success = false };

            if (from < 0 || from >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Trade.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Inventory[from];

            if (temp == null || TradePartner == null) //没有交易对象就不收
            {
                Enqueue(p);
                return;
            }

            if (NoTrade(temp))
            {
                if (WearBound(temp)) ReceiveChat(WearBoundNotice, ChatType.System);
                Enqueue(p);
                return;
            }

            if (Info.Trade[to] == null)
            {
                Info.Trade[to] = temp;
                Info.Inventory[from] = null;
                RefreshBagWeight();
                TradeItem();

                Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.Trade, from, to);

                p.Success = true;
                Enqueue(p);
                return;
            }
            Enqueue(p);

        }
        public void RetrieveTradeItem(int from, int to)
        {
            S.RetrieveTradeItem p = new S.RetrieveTradeItem { From = from, To = to, Success = false };

            if (from < 0 || from >= Info.Trade.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Trade[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (Info.Inventory[to] == null)
            {
                Info.Inventory[to] = temp;
                Info.Trade[from] = null;

                p.Success = true;
                RefreshBagWeight();
                TradeItem();

                Report.ItemMoved(temp, MirGridType.Trade, MirGridType.Inventory, from, to);
            }

            Enqueue(p);
        }



        public void TradeRequest()
        {
            if (Envir.Time < NextTradeTime || ScriptForbids(ScriptBan.Trade)) return;
            NextTradeTime = Envir.Time + Settings.TradeDelay;

            if (TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyTrading), ChatType.System);
                return;
            }

            Point target = Functions.PointMove(CurrentLocation, Direction, 1);

            if (!CurrentMap.ValidPoint(target)) return;
            Cell cell = CurrentMap.GetCell(target);
            PlayerObject player = null;

            if (cell.Objects == null || cell.Objects.Count == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceToTrade), ChatType.System);
                return;
            }

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Envir.GetPlayer(ob.Name);
            }

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceToTrade), ChatType.System);
                return;
            }

            if (player != null)
            {
                if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceToTrade), ChatType.System);
                    return;
                }

                if (player == this)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotTradeWithSelf), ChatType.System);
                    return;
                }

                if (player.Dead || Dead)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotTradeWhenDead), ChatType.System);
                    return;
                }

                if (player.TradeInvitation != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyHasTradeInvitation), player.Info.Name), ChatType.System);
                    return;
                }

                if (!player.AllowTrade)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotAllowingTrade), player.Info.Name), ChatType.System);
                    return;
                }

                if (!PKRules.CanTrade(this, player)) return; //红名PK规则：[Restrict] RedCanTrade

                if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotInTradeRange), player.Info.Name), ChatType.System);
                    return;
                }

                if (player.TradePartner != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyTrading), player.Info.Name), ChatType.System);
                    return;
                }

                player.TradeInvitation = this;
                player.Enqueue(new S.TradeRequest { Name = Info.Name });
            }
        }
        // 角色名和编号相同也可能换过连接，邀请只对原来在线的那一次有效。
        private bool OnlineForTrade => Node != null && Info?.Player == this && Account != null &&
            Connection is { Connected: true, Disconnecting: false, Stage: GameStage.Game } && Connection.Player == this;

        public void TradeReply(bool accept)
        {
            if (TradeInvitation == null) return;
            if (!TradeInvitation.OnlineForTrade)
            {
                TradeInvitation = null;
                if (accept) ReceiveChat("对方不在线。", ChatType.System);
                return;
            }

            if (accept && ScriptForbids(ScriptBan.Trade)) accept = false;
            if (!accept)
            {
                TradeInvitation.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRefusedTrade), Info.Name), ChatType.System);
                TradeInvitation = null;
                return;
            }

            if (TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyTrading), ChatType.System);
                TradeInvitation = null;
                return;
            }

            if (TradeInvitation.TradePartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyTrading), TradeInvitation.Info.Name), ChatType.System);
                TradeInvitation = null;
                return;
            }

            if (Dead || TradeInvitation.Dead)
            {
                TradeInvitation = null;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotTradeWhenDead), ChatType.System);
                return;
            }

            TradePartner = TradeInvitation;
            TradeInvitation.TradePartner = this;
            Array.Clear(_currencyOffer);
            Array.Clear(TradePartner._currencyOffer);
            TradeInvitation = null;

            Enqueue(new S.TradeAccept { Name = TradePartner.Info.Name });
            TradePartner.Enqueue(new S.TradeAccept { Name = Info.Name });
        }
        public void TradeGold(uint amount)
        {
            TradeUnlock();

            if (TradePartner == null) return;

            if (amount < 1 || Account.Gold < amount)
            {
                return;
            }

            if ((ulong)TradeGoldAmount + amount > uint.MaxValue) return;

            TradeGoldAmount += amount;
            Account.Gold -= amount;

            Enqueue(new S.LoseGold { Gold = amount });
            TradePartner.Enqueue(new S.TradeGold { Amount = TradeGoldAmount });
        }
        public void TradeItem()
        {
            TradeUnlock();

            if (TradePartner == null) return;

            for (int i = 0; i < Info.Trade.Length; i++)
            {
                UserItem u = Info.Trade[i];
                if (u == null) continue;

                //TradePartner.CheckItemInfo(u.Info);
                TradePartner.CheckItem(u);
            }

            TradePartner.Enqueue(new S.TradeItem { TradeItems = Info.Trade });
        }

        public void TradeUnlock()
        {
            TradeLocked = false;

            if (TradePartner != null)
            {
                TradePartner.TradeLocked = false;
            }
        }

        private bool CheckTradePair()
        {
            var other = TradePartner;
            if (other == null)
            {
                TradeCancel();
                return false;
            }
            if (other.TradePartner != this || other.Info == null || other.Account == null)
            {
                // 对方已清理或在和别人交易，只退回自己的这一份。
                TradePartner = null;
                TradeCancel();
                Enqueue(new S.TradeCancel());
                return false;
            }
            if (OnlineForTrade && other.OnlineForTrade && !Dead && !other.Dead) return true;
            TradeCancel();
            return false;
        }

        public void TradeConfirm(bool confirm)
        {
            if (!confirm)
            {
                TradeLocked = false;
                return;
            }

            if (!CheckTradePair()) return;
            if (ScriptForbids(ScriptBan.Trade) || TradePartner.ScriptForbids(ScriptBan.Trade))
            {
                TradeCancel();
                return;
            }

            if (!Functions.InRange(TradePartner.CurrentLocation, CurrentLocation, Globals.DataRange) || TradePartner.CurrentMap != CurrentMap ||
                !Functions.FacingEachOther(Direction, CurrentLocation, TradePartner.Direction, TradePartner.CurrentLocation))
            {
                TradeCancel();
                return;
            }

            TradeLocked = true;

            if (TradeLocked && !TradePartner.TradeLocked)
            {
                TradePartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerWaitingConfirmTrade), Info.Name), ChatType.System);
            }

            if (!TradeLocked || !TradePartner.TradeLocked) return;

            PlayerObject other = TradePartner;
            if (_checkingTradeScript || other._checkingTradeScript) return;
            _checkingTradeScript = true;
            bool permitted;
            try
            {
                permitted = ScriptTriggers.BeforeSocialEvent(this, "TradeBefore", ("TARGETNAME", other.Name)) &&
                    ScriptTriggers.BeforeSocialEvent(other, "TradeBefore", ("TARGETNAME", Name));
            }
            finally { _checkingTradeScript = false; }
            if (TradePartner != other || !CheckTradePair() || !TradeLocked || !other.TradeLocked) return;
            if (!permitted)
            {
                Enqueue(new S.TradeCancel { Unlock = true });
                other.Enqueue(new S.TradeCancel { Unlock = true });
                TradeUnlock();
                return;
            }
            PlayerObject[] TradePair = new PlayerObject[2] { TradePartner, this };

            bool CanTrade = true;
            UserItem u;

            //check if both people can accept the others items
            for (int p = 0; p < 2; p++)
            {
                int o = p == 0 ? 1 : 0;

                if (!TradePair[o].CanGainItems(TradePair[p].Info.Trade))
                {
                    CanTrade = false;
                    TradePair[p].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TradingPartnerCannotAcceptAllItems), ChatType.System);
                    TradePair[p].Enqueue(new S.TradeCancel { Unlock = true });

                    TradePair[o].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableAcceptAllItems), ChatType.System);
                    TradePair[o].Enqueue(new S.TradeCancel { Unlock = true });

                    TradeUnlock();
                    return;
                }

                if (!TradePair[o].CanGainGold(TradePair[p].TradeGoldAmount))
                {
                    CanTrade = false;
                    TradePair[p].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PartnerCannotAcceptMoreGold), ChatType.System);
                    TradePair[p].Enqueue(new S.TradeCancel { Unlock = true });

                    TradePair[o].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableAcceptMoreGold), ChatType.System);
                    TradePair[o].Enqueue(new S.TradeCancel { Unlock = true });

                    TradeUnlock();
                    return;
                }
            }

            if (!TryPrepareCurrencyTrade(TradePartner, out long[] ownBalances, out long[] otherBalances))
            {
                const string message = "货币禁止交易、余额不足或收款方超过上限。请重新确认报价。";
                ReceiveChat(message, ChatType.System);
                TradePartner.ReceiveChat(message, ChatType.System);
                Enqueue(new S.TradeCancel { Unlock = true });
                TradePartner.Enqueue(new S.TradeCancel { Unlock = true });
                TradeUnlock();
                return;
            }

            //swap items
            if (CanTrade)
            {
                var received = new (ulong LastId, ulong Count)[TradePair.Length];
                for (int p = 0; p < 2; p++)
                {
                    int o = p == 0 ? 1 : 0;

                    for (int i = 0; i < TradePair[p].Info.Trade.Length; i++)
                    {
                        u = TradePair[p].Info.Trade[i];

                        if (u == null) continue;

                        received[o] = (u.UniqueID, received[o].Count + u.Count);
                        TradePair[o].GainItem(u);
                        TradePair[p].Info.Trade[i] = null;

                        Report.ItemMoved(u, MirGridType.Trade, MirGridType.Inventory, i, -99, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TradeFromTo), TradePair[p].Name, TradePair[o].Name));
                    }

                    if (TradePair[p].TradeGoldAmount > 0)
                    {
                        Report.GoldChanged(TradePair[p].TradeGoldAmount, true, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TradeFromTo), TradePair[p].Name, TradePair[o].Name));

                        TradePair[o].GainGold(TradePair[p].TradeGoldAmount);
                        TradePair[p].TradeGoldAmount = 0;
                    }

                }

                if (ownBalances != null)
                {
                    for (int slot = 0; slot < CurrencySystem.Count; slot++)
                    {
                        CurrencySystem.SetBalance(this, slot, ownBalances[slot]);
                        CurrencySystem.SetBalance(TradePartner, slot, otherBalances[slot]);
                    }
                }

                foreach (PlayerObject trader in TradePair)
                {
                    trader.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TradeSuccessful), ChatType.System);
                    trader.Enqueue(new S.TradeConfirm());

                    Array.Clear(trader._currencyOffer);
                    trader.TradeLocked = false;
                    trader.TradePartner = null;
                }
                for (int p = 0; p < TradePair.Length; p++)
                    ScriptTriggers.PlayerTradeCompleted(TradePair[p], TradePair[1 - p].Name, received[p].LastId, received[p].Count);
            }
        }
        public void TradeCancel() => TradeCancel(offline: false);

        private void TradeCancel(bool offline)
        {
            Array.Clear(_currencyOffer);
            if (TradePartner != null) Array.Clear(TradePartner._currencyOffer);
            TradeUnlock();

            if (TradePartner == null)
            {
                ReturnLooseTrade();
                return;
            }

            PlayerObject[] TradePair = new PlayerObject[2] { TradePartner, this };

            for (int p = 0; p < 2; p++)
            {
                if (TradePair[p] != null)
                {
                    for (int t = 0; t < TradePair[p].Info.Trade.Length; t++)
                    {
                        UserItem temp = TradePair[p].Info.Trade[t];

                        if (temp == null) continue;

                        if (FreeSpace(TradePair[p].Info.Inventory) < 1)
                        {
                            TradePair[p].GainItemMail(temp, 1);
                            Report.ItemMailed(temp, temp.Count, 1);

                            TradePair[p].Enqueue(new S.DeleteItem { UniqueID = temp.UniqueID, Count = temp.Count });
                            TradePair[p].Info.Trade[t] = null;
                            continue;
                        }

                        for (int i = 0; i < TradePair[p].Info.Inventory.Length; i++)
                        {
                            if (TradePair[p].Info.Inventory[i] != null) continue;

                            //Put item back in inventory
                            if (TradePair[p].CanGainItem(temp))
                            {
                                TradePair[p].RetrieveTradeItem(t, i);
                            }
                            else //Send item to mailbox if it can no longer be stored
                            {
                                TradePair[p].GainItemMail(temp, 1);
                                Report.ItemMailed(temp, temp.Count, 1);

                                TradePair[p].Enqueue(new S.DeleteItem { UniqueID = temp.UniqueID, Count = temp.Count });
                            }

                            TradePair[p].Info.Trade[t] = null;

                            break;
                        }
                    }

                    //Put back deposited gold
                    if (TradePair[p].TradeGoldAmount > 0)
                    {
                        Report.GoldChanged(TradePair[p].TradeGoldAmount, false);

                        TradePair[p].RefundGold(TradePair[p].TradeGoldAmount);
                        TradePair[p].TradeGoldAmount = 0;
                    }

                    TradePair[p].TradeLocked = false;
                    TradePair[p].TradePartner = null;

                    TradePair[p].Enqueue(new S.TradeCancel { PartnerOffline = offline && TradePair[p] != this });
                }
            }
        }

        #endregion        

        #region Fishing

        public void FishingCast(bool cast, bool cancel = false)
        {
            UserItem rod = Info.Equipment[(int)EquipmentSlot.Weapon];

            byte flexibilityStat = 0;
            sbyte successStat = 0;
            byte nibbleMin = 0, nibbleMax = 0;
            byte failedAddSuccessMin = 0, failedAddSuccessMax = 0;
            FishingProgressMax = Settings.FishingAttempts;//30;

            if (rod == null || !rod.Info.IsFishingRod || rod.CurrentDura == 0)
            {
                Fishing = false;
                return;
            }

            Point fishingPoint = Functions.PointMove(CurrentLocation, Direction, 3);

            if (CurrentMap == null || fishingPoint.X < 0 || fishingPoint.Y < 0 ||
                fishingPoint.X >= CurrentMap.Width || fishingPoint.Y >= CurrentMap.Height)
            {
                Fishing = false;
                return;
            }

            Cell fishingCell = CurrentMap.Cells[fishingPoint.X, fishingPoint.Y];

            if (fishingCell.FishingAttribute < 0)
            {
                Fishing = false;
                return;
            }

            flexibilityStat = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, flexibilityStat + rod.Info.Stats[Stat.CriticalRate])));
            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + rod.Info.Stats[Stat.MaxAC])));

            if (cast)
            {
                if (Fishing) return;
                bool hooked = GetFishingItem(FishingSlot.Hook) != null;
                if (!hooked || GetBait(1) == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(hooked ? ServerTextKeys.YouNeedBait : ServerTextKeys.NeedHook), ChatType.System);
                    return;
                }
                DamageItem(rod, 1, true);
            }

            if (GetFishingItem(FishingSlot.Reel) is not { CurrentDura: > 0 })
            {
                FishingAutocast = false;
                FishingAutoReelChance = 0;
            }
            UserItem hook = GetFishingItem(FishingSlot.Hook);

            if (hook == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedHook), ChatType.System);
                return;
            }
            else
            {
                DamagedFishingItem(FishingSlot.Hook, 1);
            }

            foreach (UserItem temp in rod.Slots)
            {
                if (temp == null) continue;

                ItemInfo realItem = Functions.GetRealItem(temp.Info, Info.Level, Info.Class, Envir.ItemInfoList);

                switch (realItem.Type)
                {
                    case ItemType.Hook:
                        {
                            flexibilityStat = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, flexibilityStat + temp.AddedStats[Stat.CriticalRate] + realItem.Stats[Stat.CriticalRate])));
                        }
                        break;
                    case ItemType.Float:
                        {
                            nibbleMin = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, nibbleMin + realItem.Stats[Stat.MinAC])));
                            nibbleMax = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, nibbleMax + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Bait:
                        {
                            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Finder:
                        {
                            failedAddSuccessMin = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, failedAddSuccessMin + realItem.Stats[Stat.MinAC])));
                            failedAddSuccessMax = (byte)Math.Max(byte.MinValue, (Math.Min(byte.MaxValue, failedAddSuccessMax + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    case ItemType.Reel:
                        {
                            FishingAutoReelChance = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, FishingAutoReelChance + realItem.Stats[Stat.MaxMAC])));
                            successStat = (sbyte)Math.Max(sbyte.MinValue, (Math.Min(sbyte.MaxValue, successStat + realItem.Stats[Stat.MaxAC])));
                        }
                        break;
                    default:
                        break;
                }
            }

            FishingNibbleChance = 5 + Envir.Random.Next(nibbleMin, nibbleMax);

            if (cast) FishingChance = Settings.FishingSuccessStart + (int)successStat + (FishingChanceCounter != 0 ? Envir.Random.Next(failedAddSuccessMin, failedAddSuccessMax) : 0) + (FishingChanceCounter * Settings.FishingSuccessMultiplier); //10 //10
            if (FishingChanceCounter != 0) DamagedFishingItem(FishingSlot.Finder, 1);
            FishingChance += Stats[Stat.FishRatePercent];

            FishingChance = Math.Min(100, Math.Max(0, FishingChance));
            FishingNibbleChance = Math.Min(100, Math.Max(0, FishingNibbleChance));
            FishingAutoReelChance = Math.Min(100, Math.Max(0, FishingAutoReelChance));

            FishingTime = Envir.Time + FishingCastDelay + Settings.FishingDelay;

            if (cast)
            {
                if (Fishing) return;

                _fishCounter = 0;
                FishFound = false;

                UserItem item = GetBait(1);

                if (item == null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedBait), ChatType.System);
                    return;
                }

                ConsumeItem(item, 1);
                Fishing = true;
            }
            else
            {
                if (!Fishing)
                {
                    Enqueue(GetFishInfo());
                    return;
                }

                Fishing = false;

                if (FishingProgress > 99)
                {
                    FishingChanceCounter++;
                }

                if (FishFound)
                {
                    int getChance = FishingChance + Envir.Random.Next(10, 24) + (FishingProgress > 50 ? flexibilityStat / 2 : 0);
                    getChance = Math.Min(100, Math.Max(0, getChance));

                    if (Envir.Random.Next(0, 100) <= getChance)
                    {
                        FishingChanceCounter = 0;

                        UserItem dropItem = null;
                        UserItem reel = GetFishingItem(FishingSlot.Reel);

                        foreach (DropInfo drop in Envir.FishingDrops.Where(x => x.Type == fishingCell.FishingAttribute))
                        {
                            var reward = drop.AttemptDrop(EXPOwner?.Stats[Stat.ItemDropRatePercent] ?? 0, EXPOwner?.Stats[Stat.GoldDropRatePercent] ?? 0, 1, this);

                            if (reward != null)
                            {
                                foreach (var dropitems in reward.Items)
                                {
                                    dropItem = Envir.CreateDropItem(drop.Item);
                                    break;
                                }
                            }
                        }

                        if (dropItem == null)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FishGotAway), ChatType.System);
                        }
                        else if (FreeSpace(Info.Inventory) < 1)
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoBagSpace), ChatType.System);
                            cancel = true;
                        }
                        else
                        {
                            GainItem(dropItem);
                            Report.ItemChanged(dropItem, dropItem.Count, 2);
                        }

                        if (Envir.Random.Next(100 - Settings.FishingMobSpawnChance) == 0)
                        {
                            MonsterObject mob = MonsterObject.GetMonster(Envir.GetMonsterInfo(Settings.FishingMonster));

                            if (mob == null) return;

                            mob.Spawn(CurrentMap, Back);
                        }

                        DamagedFishingItem(FishingSlot.Reel, 1);

                        if (!FishingAutocast || reel == null || reel.CurrentDura == 0)
                        {
                            FishingAutocast = false;
                            cancel = true;
                        }
                    }
                    else
                    {
                        ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FishGotAway), ChatType.System);
                    }
                }

                FishFound = false;
                FishFirstFound = false;
            }

            Enqueue(GetFishInfo());
            Broadcast(GetFishInfo());

            if (FishingAutocast && !cast && !cancel)
            {
                FishingTime = Envir.Time + (FishingCastDelay * 2);
                FishingFoundTime = Envir.Time;
                FishingAutoReelChance = 0;
                FishingNibbleChance = 0;
                FishFirstFound = false;

                FishingCast(true);
            }
        }
        public void FishingChangeAutocast(bool autoCast)
        {
            UserItem rod = Info.Equipment[(int)EquipmentSlot.Weapon];

            if (rod == null || !rod.Info.IsFishingRod) return;

            UserItem reel = GetFishingItem(FishingSlot.Reel);

            if (reel == null)
            {
                FishingAutocast = false;
                return;
            }

            FishingAutocast = autoCast;
        }
        public void UpdateFish()
        {
            if (FishFound != true && FishFirstFound != true)
            {
                FishFound = Envir.Random.Next(0, 100) <= FishingNibbleChance;
                FishingFoundTime = FishFound ? Envir.Time + 3000 : Envir.Time;

                if (FishFound)
                {
                    FishFirstFound = true;
                    DamagedFishingItem(FishingSlot.Float, 1);
                }
            }
            else
            {
                if (FishingAutoReelChance != 0 && Envir.Random.Next(0, 100) <= FishingAutoReelChance)
                {
                    FishingCast(false);
                }
            }

            if (FishingFoundTime < Envir.Time)
                FishFound = false;

            FishingTime = Envir.Time + FishingDelay;

            Enqueue(GetFishInfo());

            if (FishingProgress > 100)
            {
                FishingCast(false);
            }
        }
        Packet GetFishInfo()
        {
            FishingProgress = _fishCounter > 0 ? (int)(((decimal)_fishCounter / FishingProgressMax) * 100) : 0;

            return new S.FishingUpdate
            {
                ObjectID = ObjectID,
                Fishing = Fishing,
                ProgressPercent = FishingProgress,
                FishingPoint = Functions.PointMove(CurrentLocation, Direction, 3),
                ChancePercent = FishingChance,
                FoundFish = FishFound
            };
        }

        #endregion

        #region Quests

        public void AcceptQuest(int index)
        {
            bool canAccept = true;

            if (CurrentQuests.Exists(e => e.Index == index)) return; //e.Info.NpcIndex == npcIndex && 

            QuestInfo info = Envir.QuestInfoList.FirstOrDefault(d => d.Index == index);
            if (info == null || Dead) return;

            NPCObject npc = null;

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (CurrentMap.NPCs[i].ObjectID != info.NpcIndex) continue;

                if (!Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange)) break;
                npc = CurrentMap.NPCs[i];
                break;
            }
            if (npc == null || !npc.VisibleLog.TryGetValue(Info.Index, out bool visible) || !visible || !npc.Visible) return;

            if (!info.CanAccept(this))
            {
                canAccept = false;
            }

            if (CurrentQuests.Count >= Globals.MaxConcurrentQuests)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MaximumQuestsTaken), ChatType.System);
                return;
            }

            if (CompletedQuests.Contains(index))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.QuestAlreadyCompleted), ChatType.System);
                return;
            }

            //check previous chained quests have been completed
            QuestInfo tempInfo = info;
            while (tempInfo != null && tempInfo.RequiredQuest != 0)
            {
                if (!CompletedQuests.Contains(tempInfo.RequiredQuest))
                {
                    canAccept = false;
                    break;
                }

                tempInfo = Envir.QuestInfoList.FirstOrDefault(d => d.Index == tempInfo.RequiredQuest);
            }

            if (!canAccept)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CouldNotAcceptQuest), ChatType.System);
                return;
            }

            if (info.CarryItems.Count > 0)
            {
                var carry = info.CarryItems.Select(c => (Task: c, Limit: info.StackLimit(c, c.Item))).ToList();
                if (carry.Any(c => c.Limit == 0)) return;

                foreach (var (task, limit) in carry)
                {
                    ushort count = task.Count;
                    while (count > 0)
                    {
                        UserItem item = Envir.CreateFreshItem(task.Item);
                        item.Count = Math.Min(count, limit);
                        count -= item.Count;

                        if (!CanGainQuestItem(item))
                        {
                            RecalculateQuestBag();
                            return;
                        }

                        GainQuestItem(item);

                        Report.ItemChanged(item, item.Count, 2);
                    }
                }
            }

            QuestProgressInfo quest = new QuestProgressInfo(index);

            quest.Init(this);
            quest.ProcessItem(Info.QuestInventory);

            SendUpdateQuest(quest, QuestState.Add, true);

            CallDefaultNPC(DefaultNPCType.OnAcceptQuest, index);
        }

        public void FinishQuest(int questIndex, int selectedItemIndex = -1)
        {
            if (Dead) return;

            QuestProgressInfo quest = CurrentQuests.FirstOrDefault(e => e.Info.Index == questIndex);

            if (quest == null || !quest.Completed) return;

            if (quest.Info.ItemTasks.Count > 0)
            {
                //别的任务可能刚收走同样的东西，交之前按任务包重新数一遍
                quest.ProcessItem(Info.QuestInventory);
                if (!quest.CheckCompleted())
                {
                    quest.EndDateTime = DateTime.MaxValue;
                    ReceiveChat("任务物品不够，还差几个。", ChatType.System);
                    SendUpdateQuest(quest, QuestState.Update);
                    return;
                }
            }

            NPCObject npc = null;

            for (int i = CurrentMap.NPCs.Count - 1; i >= 0; i--)
            {
                if (CurrentMap.NPCs[i].ObjectID != quest.Info.FinishNpcIndex) continue;

                if (!Functions.InRange(CurrentMap.NPCs[i].CurrentLocation, CurrentLocation, Globals.DataRange)) break;
                npc = CurrentMap.NPCs[i];
                break;
            }
            if (npc == null || !npc.VisibleLog.TryGetValue(Info.Index, out bool visible) || !visible || !npc.Visible) return;

            var rewards = quest.Info.FixedRewardsFor(this);
            if ((uint)selectedItemIndex < (uint)quest.Info.SelectRewards.Count)
                rewards.Add(quest.Info.SelectRewards[selectedItemIndex]);

            var rewardItems = new List<UserItem>();
            foreach (var reward in rewards)
            {
                ushort limit = quest.Info.StackLimit(reward, reward.Item);
                if (limit == 0) return;
                ushort count = reward.Count;
                while (count > 0)
                {
                    var item = Envir.CreateFreshItem(reward.Item);
                    item.Count = Math.Min(count, limit);
                    count -= item.Count;
                    rewardItems.Add(item);
                }
            }

            if (rewardItems.Count != 0 && !CanReceiveDelivery(rewardItems))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotHandInQuestBagFull), ChatType.System);
                return;
            }

            if (quest.Info.Type != QuestType.Repeatable)
            {
                Info.CompletedQuests.Add(quest.Index);
                GetCompletedQuests();
            }

            SendUpdateQuest(quest, QuestState.Remove);

            if (quest.Info.CarryItems.Count > 0)
            {
                foreach (QuestItemTask carryItem in quest.Info.CarryItems)
                {
                    TakeQuestItem(carryItem.Item, carryItem.Count);
                }
            }

            foreach (QuestItemTask iTask in quest.Info.ItemTasks)
            {
                TakeQuestItem(iTask.Item, iTask.Count);
            }

            if (quest.Info.ItemTasks.Count > 0 || quest.Info.CarryItems.Count > 0)
                RefreshQuestItems(item => quest.Info.ItemTasks.Any(t => t.Item == item) || quest.Info.CarryItems.Any(t => t.Item == item));

            foreach (UserItem item in rewardItems)
            {
                GainItem(item);
            }

            RecalculateQuestBag();

            GainGold((uint)(quest.Info.GoldReward * Settings.DropRate));
            GainExp((uint)(quest.Info.ExpReward * Settings.ExpRate));
            GainCredit(quest.Info.CreditReward);

            CallDefaultNPC(DefaultNPCType.OnFinishQuest, questIndex);
        }
        public void AbandonQuest(int questIndex)
        {
            QuestProgressInfo quest = CurrentQuests.FirstOrDefault(e => e.Info.Index == questIndex);

            if (quest == null) return;

            SendUpdateQuest(quest, QuestState.Remove);

            RecalculateQuestBag();
        }
        public void ShareQuest(int questIndex)
        {
            bool shared = false;

            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead && player != this))
                {
                    player.Enqueue(new S.ShareQuest { QuestIndex = questIndex, SharerName = Name });
                    shared = true;
                }
            }

            if (!shared)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.QuestNotShared), ChatType.System);
            }
        }

        public void CheckGroupQuestKill(MonsterInfo mInfo)
        {
            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead))
                {
                    player.CheckNeedQuestKill(mInfo);
                }
            }
            else
                CheckNeedQuestKill(mInfo);
        }
        public override bool CheckGroupQuestItem(UserItem item, bool gainItem = true)
        {
            bool itemCollected = false;

            if (GroupMembers != null)
            {
                foreach (PlayerObject player in GroupMembers.
                    Where(player => player != null && player.Node != null && player.CurrentMap == CurrentMap &&
                        Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) &&
                        !player.Dead))
                {
                    UserItem share = item;
                    if (gainItem)
                    {
                        //每个人各得一份，不能几个任务包里放同一件
                        share = item.Clone();
                        share.UniqueID = Interlocked.Increment(ref Envir.NextUserItemID);
                    }
                    if (player.CheckNeedQuestItem(share, gainItem))
                    {
                        itemCollected = true;
                        player.Report.ItemChanged(item, item.Count, 2, "CheckGroupQuestItem (WinQuestItem)");
                    }
                }
            }
            else
            {
                if (CheckNeedQuestItem(item, gainItem))
                {
                    itemCollected = true;
                    Report.ItemChanged(item, item.Count, 2, "CheckGroupQuestItem (WinQuestItem)");
                }
            }

            return itemCollected;
        }

        public bool CheckNeedQuestItem(UserItem item, bool gainItem = true)
        {
            if (!CurrentQuests.Any(q => q.ItemTaskCount.Count > 0 && q.NeedItem(item.Info)) || !CanGainQuestItem(item)) return false;
            if (!gainItem) return true;

            ushort count = item.Count;
            GainQuestItem(item);
            Enqueue(new S.SendOutputMessage { Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouFound, item.FriendlyName), Type = OutputMessageType.Quest });
            RefreshQuestItems(info => info == item.Info);
            Report.ItemChanged(item, count, 2, "CheckNeedQuestItem (WinQuestItem)");
            return true;
        }

        // 任务包只增减一份。用到这件东西的任务都从包里重数，包括刚从已齐变成未齐的任务。
        private void RefreshQuestItems(Func<ItemInfo, bool> changed)
        {
            foreach (var quest in CurrentQuests)
            {
                if (!quest.ItemTaskCount.Any(t => changed(t.Info.Item))) continue;
                quest.ProcessItem(Info.QuestInventory);
                if (quest.Completed && quest.ItemTaskCount.Any(t => !t.Complete))
                    quest.EndDateTime = DateTime.MaxValue;
                SendUpdateQuest(quest, QuestState.Update);
            }
        }

        public bool CheckNeedQuestFlag(int flagNumber)
        {
            foreach (QuestProgressInfo quest in CurrentQuests.
                Where(e => e.FlagTaskSet.Count > 0).
                Where(e => e.NeedFlag(flagNumber)))
            {
                quest.ProcessFlag(Info.Flags);

                //Enqueue(new S.SendOutputMessage { Message = string.Format("Location visited."), Type = OutputMessageType.Quest });

                SendUpdateQuest(quest, QuestState.Update);
                return true;
            }

            return false;
        }
        public void CheckNeedQuestKill(MonsterInfo mInfo)
        {
            foreach (QuestProgressInfo quest in CurrentQuests.
                    Where(e => e.KillTaskCount.Count > 0).
                    Where(quest => quest.NeedKill(mInfo)))
            {
                quest.ProcessKill(mInfo);

                Enqueue(new S.SendOutputMessage { Message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouKilled), mInfo.GameName), Type = OutputMessageType.Quest });

                SendUpdateQuest(quest, QuestState.Update);
            }
        }

        public void RecalculateQuestBag()
        {
            for (int i = Info.QuestInventory.Length - 1; i >= 0; i--)
            {
                UserItem itm = Info.QuestInventory[i];

                if (itm == null) continue;

                bool itemRequired = false;
                bool isCarryItem = false;

                foreach (QuestProgressInfo quest in CurrentQuests)
                {
                    foreach (QuestItemTask carryItem in quest.Info.CarryItems)
                    {
                        if (carryItem.Item == itm.Info)
                        {
                            isCarryItem = true;
                            break;
                        }
                    }

                    foreach (QuestItemTask task in quest.Info.ItemTasks)
                    {
                        if (task.Item == itm.Info)
                        {
                            itemRequired = true;
                            break;
                        }
                    }
                }

                if (!itemRequired && !isCarryItem)
                {
                    Info.QuestInventory[i] = null;
                    Enqueue(new S.DeleteQuestItem { UniqueID = itm.UniqueID, Count = itm.Count });
                }
            }
        }

        public void SendUpdateQuest(QuestProgressInfo quest, QuestState state, bool trackQuest = false)
        {
            quest.CheckCompleted();

            switch (state)
            {
                case QuestState.Add:
                    if (!CurrentQuests.Contains(quest))
                    {
                        CurrentQuests.Add(quest);
                    }
                    quest.SetTimer();
                    break;
                case QuestState.Remove:
                    if (CurrentQuests.Contains(quest))
                    {
                        CurrentQuests.Remove(quest);
                    }
                    quest.RemoveTimer();
                    break;
            }

            Enqueue(new S.ChangeQuest
            {
                Quest = quest.CreateClientQuestProgress(),
                QuestState = state,
                TrackQuest = trackQuest
            });
        }

        public void GetCompletedQuests()
        {
            Enqueue(new S.CompleteQuest
            {
                CompletedQuests = CompletedQuests
            });
        }

        #endregion

        #region Mail

        public void SendMail(string name, string message)
        {
            if (TextBanned()) return;
            if (Envir.Time < NextMailTime)
            {
                //not even an error: users shouldnt be sending mails so fast only bots do.
                return;
            }

            if (message.Length > 500)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TextExceedsMailLimit), ChatType.System);
                return;
            }

            CharacterInfo player = Envir.GetCharacterInfo(name);

            if (player == null || player.Deleted) //删掉的角色收不了信
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindPlayer), name), ChatType.System);
                return;
            }

            if (player.Mail.Count >= Settings.MailCapacity)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecipientsMailboxFull), ChatType.System);
                return;
            }

            if (player.Friends.Any(e => e.Info == Info && e.Blocked))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerNotAcceptingMail), ChatType.System);
                return;
            }

            if (Info.Friends.Any(e => e.Info == player && e.Blocked))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMailPlayerOnBlacklist), ChatType.System);
                return;
            }

            //sent from player
            MailInfo mail = new MailInfo(player.Index, true)
            {
                Sender = Info.Name,
                Message = message,
                Gold = 0
            };

            mail.Send();
            NextMailTime = Envir.Time + 10000;
        }

        public void SendMail(string name, string message, uint gold, ulong[] items, bool stamped)
        {
            if (!string.IsNullOrWhiteSpace(message) && TextBanned())
            {
                Enqueue(new S.MailSent { Result = -1 });
                return;
            }
            if (Envir.Time < NextMailTime)
            {
                //not even an error: users shouldnt be sending mails so fast only bots do.
                return;
            }

            if (message.Length > 500)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TextExceedsMailSizeLimit), ChatType.System);
                return;
            }

            CharacterInfo player = Envir.GetCharacterInfo(name);

            if (player == null || player.Deleted) //删掉的角色收不了信
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotFindPlayer), name), ChatType.System);
                return;
            }

            if (player.Mail.Count >= Settings.MailCapacity)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RecipientsMailboxFull), ChatType.System);
                return;
            }

            if (items == null || items.Length != 5)
            {
                Enqueue(new S.MailSent { Result = -1 });
                return;
            }

            int stampIndex = -1;
            if (stamped)
            {
                stampIndex = Array.FindIndex(Info.Inventory, item => item != null &&
                    item.Info.Type == ItemType.Nothing && item.Info.Shape == 1 && item.Count > 0 &&
                    !items.Contains(item.UniqueID));
                if (stampIndex < 0)
                {
                    Enqueue(new S.MailSent { Result = -1 });
                    return;
                }
            }

            // Validate the entire parcel before consuming its stamp, items, or gold.
            List<UserItem> giftItems = new List<UserItem>();
            List<int> giftSlots = new List<int>();
            for (int j = 0; j < items.Length; j++)
            {
                if (items[j] == 0) continue;
                if ((!stamped && j > 0) || giftItems.Any(item => item.UniqueID == items[j]))
                {
                    Enqueue(new S.MailSent { Result = -1 });
                    return;
                }

                int slot = Array.FindIndex(Info.Inventory, item => item != null && item.UniqueID == items[j]);
                if (slot < 0)
                {
                    Enqueue(new S.MailSent { Result = -1 });
                    return;
                }
                UserItem item = Info.Inventory[slot];
                if (WearBound(item))
                {
                    ReceiveChat("这件装备已经绑定角色，不能邮寄。", ChatType.System);
                    Enqueue(new S.MailSent { Result = -1 });
                    return;
                }
                if (ItemInstanceStore.Blocks(item, S.InstanceItemRestrictions.Trade) ||
                    item.Info.Bind.HasFlag(BindMode.DontTrade) || item.Info.Bind.HasFlag(BindMode.NoMail) ||
                    SlotBlocks(item, S.InstanceItemRestrictions.Trade, BindMode.DontTrade | BindMode.NoMail) ||
                    (item.RentalInformation != null &&
                     (item.RentalInformation.BindingFlags.HasFlag(BindMode.DontTrade) ||
                      item.RentalInformation.BindingFlags.HasFlag(BindMode.NoMail))))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotBeMailed), item.FriendlyName), ChatType.System);
                    Enqueue(new S.MailSent { Result = -1 });
                    return;
                }
                giftItems.Add(item);
                giftSlots.Add(slot);
            }

            ulong requiredGold = (ulong)gold + GetMailCost(items, gold, stamped);
            if (requiredGold > Account.Gold)
            {
                Enqueue(new S.MailSent { Result = -1 });
                return;
            }
            uint totalGold = (uint)requiredGold;

            if (stampIndex >= 0)
            {
                UserItem stamp = Info.Inventory[stampIndex];
                if (stamp.Count > 1) stamp.Count--;
                else Info.Inventory[stampIndex] = null;
                Enqueue(new S.DeleteItem { UniqueID = stamp.UniqueID, Count = 1 });
            }
            foreach (int slot in giftSlots)
            {
                UserItem item = Info.Inventory[slot];
                Info.Inventory[slot] = null;
                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
            }

            if (totalGold > 0)
            {
                Account.Gold -= totalGold;
                Enqueue(new S.LoseGold { Gold = totalGold });
            }

            //Create parcel
            MailInfo mail = new MailInfo(player.Index, true)
            {
                MailID = ++Envir.NextMailID,
                Sender = Info.Name,
                Message = message,
                Gold = gold,
                Items = giftItems
            };

            mail.Send();
            NextMailTime = Envir.Time + 10000;

            RefreshBagWeight();
            Enqueue(new S.MailSent { Result = 1 });
        }

        public void ReadMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            bool first = !mail.Opened;
            mail.DateOpened = Envir.Now;

            GetMail();
            if (first && mail.EtId.HasValue)
                ScriptTriggers.SocialEvent(this, "ReadMail", ("LASTMAILOPTYPEID", mail.EtId.Value.ToString()));
        }

        public void CollectMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);
            if (mail == null || !mail.Parcel) return;
            if (mail.Credit > 0 && Connection.ScriptUiVersion < C.ClientVersion.EtMailVersion)
            {
                ReceiveChat("请更新客户端后提取这封邮件的元宝。", ChatType.System);
                return;
            }
            if (mail.Credit > uint.MaxValue - Account.Credit)
            {
                ReceiveChat("元宝余额会超过上限，附件已保留。", ChatType.System);
                return;
            }

            if (mail.Items.Any(item => ItemInstanceStore.AdditionalBindingMismatch(item, this)))
            {
                ReceiveChat("邮件附件的账号或连接地址绑定不符。", ChatType.System);
                return;
            }

            if (!CanGainGold(mail.Gold))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GoldLimitReached), ChatType.System);
                return;
            }

            if (!ReceiveDelivery(mail.Items)) return;

            if (mail.Gold > 0) GainGold(mail.Gold);

            if (mail.Credit > 0) GainCredit(mail.Credit);
            mail.Items.Clear();
            mail.Gold = 0;
            mail.Credit = 0;
            mail.Collected = true;

            Enqueue(new S.ParcelCollected { Result = 1 });
            GetMail();
            if (mail.EtId.HasValue)
                ScriptTriggers.SocialEvent(this, "GetMailItem", ("LASTMAILOPTYPEID", mail.EtId.Value.ToString()));
        }

        public bool ReceiveDelivery(IReadOnlyList<UserItem> items)
        {
            if (items.Count == 0) return true;

            if (!CanReceiveDelivery(items))
            {
                ReceiveChat("背包已满。", ChatType.System);
                return false;
            }

            foreach (UserItem item in items) GainItem(item);
            return true;
        }

        public void DeleteMail(ulong mailID)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            if (mail.EtId.HasValue && mail.Parcel)
            {
                ReceiveChat("请先提取奖励附件，再删除邮件。", ChatType.System);
                GetMail();
                return;
            }
            if (mail.Items.Any(ItemInstanceStore.HasAccountOrAddressBinding))
            {
                ReceiveChat("请先领回绑定装备，再删除邮件。", ChatType.System);
                GetMail();
                return;
            }
            if (mail.Parcel)
            {
                ReceiveChat("请先领走里面的东西，再删除邮件。", ChatType.System);
                GetMail();
                return;
            }

            Info.Mail.Remove(mail);

            GetMail();
        }

        public void LockMail(ulong mailID, bool lockMail)
        {
            MailInfo mail = Info.Mail.SingleOrDefault(e => e.MailID == mailID);

            if (mail == null) return;

            mail.Locked = lockMail;

            GetMail();
        }

        public uint GetMailCost(ulong[] items, uint gold, bool stamped)
        {
            ulong cost = 0;

            if (!Settings.MailFreeWithStamp || !stamped)
            {
                if (gold > 0 && Settings.MailCostPer1KGold > 0)
                {
                    cost += (ulong)(gold / 1000) * Settings.MailCostPer1KGold;
                }

                if (items != null && items.Length > 0 && Settings.MailItemInsurancePercentage > 0)
                {
                    for (int j = 0; j < Math.Min(items.Length, stamped ? 5 : 1); j++)
                    {
                        if (items[j] < 1) continue;

                        for (int i = 0; i < Info.Inventory.Length; i++)
                        {
                            UserItem item = Info.Inventory[i];

                            if (item == null || items[j] != item.UniqueID) continue;

                            cost += (ulong)Math.Clamp(Math.Floor((double)item.Price() / 100 * Settings.MailItemInsurancePercentage), 0, uint.MaxValue);
                        }
                    }
                }
            }


            return (uint)Math.Min(cost, uint.MaxValue);
        }

        public void GetMail()
        {
            List<ClientMail> mail = new List<ClientMail>();

            HashSet<int> shown = VisibleMail(Info.Mail, (int)Math.Min(Settings.MailCapacity, int.MaxValue));

            for (int i = 0; i < Info.Mail.Count; i++)
            {
                if (!shown.Contains(i)) continue;
                foreach (UserItem itm in Info.Mail[i].Items)
                {
                    CheckItem(itm);
                }

                mail.Add(Info.Mail[i].CreateClientMail(Connection.ScriptUiVersion >= C.ClientVersion.EtMailVersion));
            }

            //foreach (MailInfo m in Info.Mail)
            //{
            //    foreach (UserItem itm in m.Items)
            //    {
            //        CheckItem(itm);
            //    }

            //    mail.Add(m.CreateClientMail());
            //}

            NewMail = false;

            Enqueue(new S.ReceiveMail { Mail = mail });
        }

        // 信太多时只发一部分：附件还没领的先占位置，剩下的位置给最新的信，顺序不变
        internal static HashSet<int> VisibleMail(List<MailInfo> mail, int capacity) =>
            Enumerable.Range(0, mail.Count).OrderByDescending(i => mail[i].Parcel).ThenByDescending(i => i).Take(capacity).ToHashSet();

        public int GetMailAwaitingCollectionAmount()
        {
            int count = 0;
            for (int i = 0; i < Info.Mail.Count; i++)
            {
                if (!Info.Mail[i].Collected) count++;
            }

            return count;
        }

        #endregion

        #region IntelligentCreatures

        public void SummonIntelligentCreature(IntelligentCreatureType pType)
        {
            if (pType == IntelligentCreatureType.None) return;

            if (Dead) return;

            if (CurrentMap?.Info?.NoIntelligentCreatures == true)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IntelligentCreaturesCannotBeSummonedOnMap), ChatType.System);
                return;
            }

            if (CreatureSummoned == true || SummonedCreatureType != IntelligentCreatureType.None) return;

            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                MonsterInfo mInfo = Envir.GetMonsterInfo(64, (byte)pType);
                if (mInfo == null) return;

                MonsterObject monster = MonsterObject.GetMonster(mInfo);

                if (monster == null) return;
                monster.PetLevel = 0;
                monster.Master = this;
                monster.MaxPetLevel = 7;
                monster.Direction = Direction;
                monster.ActionTime = Envir.Time + 1000;

                var pet = (IntelligentCreatureObject)monster;

                pet.CreatureInfo = Info.IntelligentCreatures[i];
                pet.CreatureRules = new IntelligentCreatureRules
                {
                    MinimalFullness = Info.IntelligentCreatures[i].Info.MinimalFullness,
                    MousePickupEnabled = Info.IntelligentCreatures[i].Info.MousePickupEnabled,
                    MousePickupRange = Info.IntelligentCreatures[i].Info.MousePickupRange,
                    AutoPickupEnabled = Info.IntelligentCreatures[i].Info.AutoPickupEnabled,
                    AutoPickupRange = Info.IntelligentCreatures[i].Info.AutoPickupRange,
                    SemiAutoPickupEnabled = Info.IntelligentCreatures[i].Info.SemiAutoPickupEnabled,
                    SemiAutoPickupRange = Info.IntelligentCreatures[i].Info.SemiAutoPickupRange,
                    CanProduceBlackStone = Info.IntelligentCreatures[i].Info.CanProduceBlackStone
                };

                if (!CurrentMap.ValidPoint(Front)) return;
                monster.Spawn(CurrentMap, Front);
                Pets.Add(monster);

                CreatureSummoned = true;
                SummonedCreatureType = pType;

                ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureSummoned), Info.IntelligentCreatures[i].CustomName)), ChatType.System);
                break;
            }

            //update client
            GetCreaturesInfo();
        }

        public void UnSummonIntelligentCreature(IntelligentCreatureType pType, bool doUpdate = true)
        {
            if (pType == IntelligentCreatureType.None) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;
                if (doUpdate) ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureDismissed), pet.CustomName), ChatType.System);

                pet.Die();

                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
                break;
            }

            //update client
            if (doUpdate) GetCreaturesInfo();
        }

        public void ReleaseIntelligentCreature(IntelligentCreatureType pType, bool doUpdate = true)
        {
            if (pType == IntelligentCreatureType.None) return;

            //remove creature
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                if (doUpdate) ReceiveChat((GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureReleased), Info.IntelligentCreatures[i].CustomName)), ChatType.System);

                Info.IntelligentCreatures.Remove(Info.IntelligentCreatures[i]);
                break;
            }

            //re-arrange slots
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                Info.IntelligentCreatures[i].SlotIndex = i;

            //update client
            if (doUpdate) GetCreaturesInfo();
        }

        public void UpdateSummonedCreature(IntelligentCreatureType pType)
        {
            if (pType == IntelligentCreatureType.None) return;

            UserIntelligentCreature creatureInfo = null;
            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
            {
                if (Info.IntelligentCreatures[i].PetType != pType) continue;

                creatureInfo = Info.IntelligentCreatures[i];
                break;
            }
            if (creatureInfo == null) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;

                pet.CustomName = creatureInfo.CustomName;
                pet.ItemFilter = creatureInfo.Filter;
                pet.CurrentPickupMode = creatureInfo.petMode;
                break;
            }
        }

        public void RefreshCreaturesTimeLeft()
        {
            if (Info.IntelligentCreatures.Count == 0) return;

            if (Envir.Time > CreatureTimeLeftTicker)
            {
                //ExpireTime
                List<int> releasedPets = new List<int>();
                CreatureTimeLeftTicker = Envir.Time + Settings.Second;

                for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                {
                    if (Info.IntelligentCreatures[i].Expire == DateTime.MinValue) continue; //permanent

                    if (Info.IntelligentCreatures[i].Expire < Envir.Now)
                    {
                        //Info.IntelligentCreatures[i].ExpireTime = 0;

                        if (CreatureSummoned && SummonedCreatureType == Info.IntelligentCreatures[i].PetType)
                        {
                            UnSummonIntelligentCreature(SummonedCreatureType, false);
                        }

                        releasedPets.Add(i);
                    }
                }

                for (int i = (releasedPets.Count - 1); i >= 0; i--)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CreatureExpired), Info.IntelligentCreatures[releasedPets[i]].CustomName), ChatType.System);
                    ReleaseIntelligentCreature(Info.IntelligentCreatures[releasedPets[i]].PetType, false);
                }

                if (SendIntelligentCreatureUpdates && CreatureSummoned && SummonedCreatureType != IntelligentCreatureType.None)
                {
                    //update client
                    GetCreaturesInfo();
                }
            }
        }

        public void RefreshCreatureSummoned()
        {
            if (SummonedCreatureType == IntelligentCreatureType.None || !CreatureSummoned)
            {
                //make sure both are in the unsummoned state
                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
                return;
            }

            bool petFound = false;
            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;
                petFound = true;
                break;
            }

            if (!petFound)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.SummonedCreatureNotExist), Name, SummonedCreatureType.ToString()));
                CreatureSummoned = false;
                SummonedCreatureType = IntelligentCreatureType.None;
            }
        }

        public void IntelligentCreaturePickup(bool mousemode, Point atlocation)
        {
            if (!CreatureSummoned) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;

                pet.ManualPickup(mousemode, atlocation);
                break;
            }
        }

        public void IntelligentCreatureGainPearls(int amount)
        {
            Info.PearlCount += amount;
            if (Info.PearlCount > int.MaxValue) Info.PearlCount = int.MaxValue;
        }

        public void IntelligentCreatureLosePearls(int amount)
        {
            Info.PearlCount -= amount;
            if (Info.PearlCount < 0) Info.PearlCount = 0;
        }

        public void IntelligentCreatureProducePearl()
        {
            Info.PearlCount++;
        }
        public bool IntelligentCreatureProduceBlackStone()
        {
            ItemInfo iInfo = Envir.GetItemInfo(Settings.CreatureBlackStoneName);
            if (iInfo == null) return false;

            UserItem item = Envir.CreateDropItem(iInfo);
            item.Count = 1;

            if (!CanGainItem(item))
            {
                MailInfo mail = new MailInfo(Info.Index)
                {
                    MailID = ++Envir.NextMailID,
                    Sender = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailSender),
                    Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetProducedBlackStoneInventoryFull),
                    Items = new List<UserItem> { item },
                };

                mail.Send();
                return false;
            }

            GainItem(item);
            return true;
        }

        public void IntelligentCreatureSay(IntelligentCreatureType pType, string message)
        {
            if (!CreatureSummoned || message == "") return;
            if (pType != SummonedCreatureType) return;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != pType) continue;

                Enqueue(new S.ObjectChat { ObjectID = Pets[i].ObjectID, Text = message, Type = ChatType.Normal });
                return;
            }
        }

        // 一叠里拿走一个腾不出格子，背包没空位时先不开
        private bool StackNeedsSpace(UserItem item, Packet p)
        {
            if (item.Count < 2 || FreeSpace(Info.Inventory) > 0) return false;
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreSpace), ChatType.System);
            Enqueue(p);
            return true;
        }

        private bool ScriptGivesItem(int shape)
        {
            string key = $"[@_USEITEM({shape})]";
            return NPCScript.Get(Envir.DefaultNPC.ScriptID)?.NPCPages.Any(page => string.Equals(page.Key, key, StringComparison.OrdinalIgnoreCase) &&
                page.SegmentList.Any(segment => segment.ActList.Any(act => act.Type == ActionType.GiveItem) ||
                    segment.ElseActList.Any(act => act.Type == ActionType.GiveItem))) == true;
        }

        public void StrongboxRewardItem(int boxtype)
        {
            int highRate = int.MaxValue;
            UserItem dropItem = null;

            foreach (DropInfo drop in Envir.StrongboxDrops)
            {
                int rate = (int)(Envir.Random.Next(0, drop.Chance) / Settings.DropRate);
                if (rate < 1) rate = 1;

                if (highRate > rate)
                {
                    highRate = rate;
                    dropItem = Envir.CreateFreshItem(drop.Item);
                }
            }

            if (dropItem == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NothingFound), ChatType.System);
                return;
            }

            if (dropItem.Info.Type == ItemType.Pets && dropItem.Info.Shape == 26)
            {
                dropItem = CreateDynamicWonderDrug(boxtype, dropItem);
            }
            else
                dropItem = Envir.CreateDropItem(dropItem.Info);

            if (FreeSpace(Info.Inventory) < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreSpace), ChatType.System);
                return;
            }

            if (dropItem != null) GainItem(dropItem);
        }

        public void BlackstoneRewardItem()
        {
            int highRate = int.MaxValue;
            UserItem dropItem = null;
            foreach (DropInfo drop in Envir.BlackstoneDrops)
            {
                int rate = (int)(Envir.Random.Next(0, drop.Chance) / Settings.DropRate); if (rate < 1) rate = 1;

                if (highRate > rate)
                {
                    highRate = rate;
                    dropItem = Envir.CreateDropItem(drop.Item);
                }
            }
            if (FreeSpace(Info.Inventory) < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMoreSpace), ChatType.System);
                return;
            }
            if (dropItem != null) GainItem(dropItem);
        }

        private UserItem CreateDynamicWonderDrug(int boxtype, UserItem dropitem)
        {
            dropitem.CurrentDura = (ushort)1;//* 3600
            switch ((int)dropitem.Info.Effect)
            {
                case 0://exp low/med/high
                    dropitem.AddedStats[Stat.ExpRatePercent] = 5;
                    if (boxtype > 0) dropitem.AddedStats[Stat.ExpRatePercent] = 10;
                    if (boxtype > 1) dropitem.AddedStats[Stat.ExpRatePercent] = 20;
                    break;
                case 1://drop low/med/high
                    dropitem.AddedStats[Stat.ItemDropRatePercent] = 10;
                    if (boxtype > 0) dropitem.AddedStats[Stat.ItemDropRatePercent] = 20;
                    if (boxtype > 1) dropitem.AddedStats[Stat.ItemDropRatePercent] = 50;
                    break;
                case 2://hp low/med/high
                    dropitem.AddedStats[Stat.HP] = 50;
                    if (boxtype > 0) dropitem.AddedStats[Stat.HP] = 100;
                    if (boxtype > 1) dropitem.AddedStats[Stat.HP] = 200;
                    break;
                case 3://mp low/med/high
                    dropitem.AddedStats[Stat.MP] = 50;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MP] = 100;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MP] = 200;
                    break;
                case 4://ac low/med/high
                    dropitem.AddedStats[Stat.MaxAC] = 1;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MaxAC] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MaxAC] = 5;
                    break;
                case 5://amc low/med/high
                    dropitem.AddedStats[Stat.MaxMAC] = 1;
                    if (boxtype > 0) dropitem.AddedStats[Stat.MaxMAC] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.MaxMAC] = 5;
                    break;
                case 6://speed low/med/high
                    dropitem.AddedStats[Stat.AttackSpeed] = 2;
                    if (boxtype > 0) dropitem.AddedStats[Stat.AttackSpeed] = 3;
                    if (boxtype > 1) dropitem.AddedStats[Stat.AttackSpeed] = 4;
                    break;
            }

            return dropitem;
        }

        private IntelligentCreatureObject GetCreatureByName(string creatureName)
        {
            if (!CreatureSummoned || creatureName == "") return null;
            if (SummonedCreatureType == IntelligentCreatureType.None) return null;

            for (int i = 0; i < Pets.Count; i++)
            {
                if (Pets[i].Race != ObjectType.Creature) continue;

                var pet = (IntelligentCreatureObject)Pets[i];
                if (pet.PetType != SummonedCreatureType) continue;

                return (pet);
            }
            return null;
        }

        private void GetCreaturesInfo()
        {
            S.UpdateIntelligentCreatureList packet = new S.UpdateIntelligentCreatureList
            {
                CreatureSummoned = CreatureSummoned,
                SummonedCreatureType = SummonedCreatureType,
                PearlCount = Info.PearlCount,
            };

            for (int i = 0; i < Info.IntelligentCreatures.Count; i++)
                packet.CreatureList.Add(Info.IntelligentCreatures[i].CreateClientIntelligentCreature());

            Enqueue(packet);
        }


        #endregion

        #region Friends
        private const int MaxFriends = 100;

        public void AddFriend(string name, bool blocked = false)
        {
            CharacterInfo info = Envir.GetCharacterInfo(name);

            if (info == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerDoesNotExist), ChatType.System);
                return;
            }

            if (info == Info)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotAddYourself), ChatType.System);
                return;
            }

            if (Info.Friends.Count >= MaxFriends)
            {
                ReceiveChat($"好友和黑名单加起来最多 {MaxFriends} 个。", ChatType.System);
                return;
            }

            if (Info.Friends.Any(e => e.Index == info.Index))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PlayerAlreadyAdded), ChatType.System);
                return;
            }

            FriendInfo friend = new FriendInfo(info, blocked);

            Info.Friends.Add(friend);

            GetFriends();
        }

        public void RemoveFriend(int index)
        {
            FriendInfo friend = Info.Friends.FirstOrDefault(e => e.Index == index);

            if (friend == null)
            {
                return;
            }

            Info.Friends.Remove(friend);

            GetFriends();
        }

        public void AddMemo(int index, string memo)
        {
            if (string.IsNullOrEmpty(memo) || memo.Length > 200) return;

            FriendInfo friend = Info.Friends.FirstOrDefault(e => e.Index == index);

            if (friend == null)
            {
                return;
            }

            friend.Memo = memo;

            GetFriends();
        }

        public void GetFriends()
        {
            List<ClientFriend> friends = new List<ClientFriend>();

            foreach (FriendInfo friend in Info.Friends)
            {
                if (friend.Info != null)
                {
                    friends.Add(friend.CreateClientFriend());
                }
            }

            Enqueue(new S.FriendUpdate { Friends = friends });
        }

        #endregion

        #region Refining

        public void DepositRefineItem(int from, int to)
        {

            S.DepositRefineItem p = new S.DepositRefineItem { From = from, To = to, Success = false };

            if (NPCPage == null || !String.Equals(NPCPage.Key, NPCScript.RefineKey, StringComparison.CurrentCultureIgnoreCase))
            {
                Enqueue(p);
                return;
            }
            NPCObject ob = null;
            for (int i = 0; i < CurrentMap.NPCs.Count; i++)
            {
                if (CurrentMap.NPCs[i].ObjectID != NPCObjectID) continue;
                ob = CurrentMap.NPCs[i];
                break;
            }

            if (ob == null || !Functions.InRange(ob.CurrentLocation, CurrentLocation, Globals.DataRange))
            {
                Enqueue(p);
                return;
            }


            if (from < 0 || from >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Refine.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Inventory[from];

            if (!CanUseAsMaterial(temp))
            {
                Enqueue(p);
                return;
            }

            if (Info.Refine[to] == null)
            {
                Info.Refine[to] = temp;
                Info.Inventory[from] = null;
                RefreshBagWeight();

                Report.ItemMoved(temp, MirGridType.Inventory, MirGridType.Refine, from, to);

                p.Success = true;
                Enqueue(p);
                return;
            }
            Enqueue(p);

        }
        public void RetrieveRefineItem(int from, int to)
        {
            S.RetrieveRefineItem p = new S.RetrieveRefineItem { From = from, To = to, Success = false };

            if (from < 0 || from >= Info.Refine.Length)
            {
                Enqueue(p);
                return;
            }

            if (to < 0 || to >= Info.Inventory.Length)
            {
                Enqueue(p);
                return;
            }

            UserItem temp = Info.Refine[from];

            if (temp == null)
            {
                Enqueue(p);
                return;
            }

            if (Info.Inventory[to] == null)
            {
                Info.Inventory[to] = temp;
                Info.Refine[from] = null;

                Report.ItemMoved(temp, MirGridType.Refine, MirGridType.Inventory, from, to);

                p.Success = true;
                RefreshBagWeight();
                Enqueue(p);

                return;
            }
            Enqueue(p);
        }
        public void RefineCancel()
        {
            for (int t = 0; t < Info.Refine.Length; t++)
            {
                UserItem temp = Info.Refine[t];

                if (temp == null) continue;

                for (int i = 0; i <= Info.Inventory.Length; i++) //走到最后一格后面 = 背包满了，也寄邮件
                {
                    if (i < Info.Inventory.Length && Info.Inventory[i] != null) continue;

                    //Put item back in inventory
                    if (i < Info.Inventory.Length && CanGainItem(temp))
                    {
                        RetrieveRefineItem(t, i);
                    }
                    else //Send item via mail if it can no longer be stored
                    {
                        Enqueue(new S.DeleteItem { UniqueID = temp.UniqueID, Count = temp.Count });

                        MailInfo mail = new MailInfo(Info.Index)
                        {
                            MailID = ++Envir.NextMailID,
                            Sender = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailSender),
                            Message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RefiningCancelledItemNotReturned),
                            Items = new List<UserItem> { temp },
                        };

                        mail.Send();
                    }

                    Info.Refine[t] = null;

                    break;
                }
            }
        }
        public void RefineItem(ulong uniqueID)
        {
            lock (WeaponUpgradeRules.Sync) RefineItemWithSettings(uniqueID);
        }
        private void RefineItemWithSettings(ulong uniqueID)
        {
            Enqueue(new S.RepairItem { UniqueID = uniqueID }); //CHECK THIS.

            if (Dead) return;

            if (!IsAtNPC(NPCScript.RefineKey) || Info.CurrentRefine != null) return;

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] == null || Info.Inventory[i].UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return;

            if (Info.Inventory[index].RefineAdded != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CheckBeforeRefine), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            if ((Info.Inventory[index].Info.Type != ItemType.Weapon) && (Settings.OnlyRefineWeapon))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            if (Info.Inventory[index].Info.Bind.HasFlag(BindMode.DontUpgrade))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            if (Info.Inventory[index].RentalInformation != null && Info.Inventory[index].RentalInformation.BindingFlags.HasFlag(BindMode.DontUpgrade))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemCannotBeRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            var rules = WeaponUpgradeRules.Current;
            UserItem selected = Info.Inventory[index];
            if (selected.Info.Type == ItemType.Weapon && WeaponUpgradeRules.Room(selected, rules.MaxPoints) == 0)
            {
                ReceiveChat("该武器已达升级点数上限，未收取费用和材料。", ChatType.System);
                return;
            }
            if (Info.Refine.Any(material => material != null && !CanUseAsMaterial(material)))
            {
                ReceiveChat("精炼栏有不能使用的材料，请先取回。未收取费用和材料。", ChatType.System);
                return;
            }
            var oreTemplate = WeaponUpgradeRules.Material(Envir, false);
            if (oreTemplate == null || selected.Info.Type == ItemType.Weapon && !WeaponUpgradeRules.TryProtection(Envir, out _))
            {
                ReceiveChat("精炼材料设置有误，请联系管理员。未扣除费用和材料。", ChatType.System);
                return;
            }
            if (RefineMaterialProblem(oreTemplate) is { } problem)
            {
                ReceiveChat(problem + "未收取费用和材料。", ChatType.System);
                return;
            }
            long totalCost = selected.Info.RequiredAmount * 10L * Settings.RefineCost;
            if (totalCost is < 0 or > uint.MaxValue || Settings.RefineTime < 0)
            {
                ReceiveChat("精炼费用或时间不正确，未收取费用和材料。", ChatType.System);
                return;
            }
            uint cost = (uint)totalCost;

            if (cost > Account.Gold)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotEnoughGoldToRefine), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            Account.Gold -= cost;
            Enqueue(new S.LoseGold { Gold = cost });

            //START OF FORMULA

            Info.CurrentRefine = Info.Inventory[index];
            Info.Inventory[index] = null;
            Info.CollectTime = Envir.Time + (long)Settings.RefineTime * Settings.Minute;
            Enqueue(new S.RefineItem { UniqueID = uniqueID });


            short orePurity = 0;
            byte oreAmount = 0;
            byte itemAmount = 0;
            short totalDC = 0;
            short totalMC = 0;
            short totalSC = 0;
            short requiredLevel = 0;
            short durability = 0;
            short currentDura = 0;
            short addedStats = 0;
            UserItem ingredient;

            for (int i = 0; i < Info.Refine.Length; i++)
            {
                ingredient = Info.Refine[i];

                if (ingredient == null) continue;
                if (ingredient.Info.Type == ItemType.Weapon)
                {
                    Info.Refine[i] = null;
                    continue;
                }

                if ((ingredient.Info.Stats[Stat.MaxDC] > 0) || (ingredient.Info.Stats[Stat.MaxMC] > 0) || (ingredient.Info.Stats[Stat.MaxSC] > 0))
                {
                    totalDC += (short)(ingredient.Info.Stats[Stat.MinDC] + ingredient.Info.Stats[Stat.MaxDC] + ingredient.AddedStats[Stat.MaxDC]);
                    totalMC += (short)(ingredient.Info.Stats[Stat.MinMC] + ingredient.Info.Stats[Stat.MaxMC] + ingredient.AddedStats[Stat.MaxMC]);
                    totalSC += (short)(ingredient.Info.Stats[Stat.MinSC] + ingredient.Info.Stats[Stat.MaxSC] + ingredient.AddedStats[Stat.MaxSC]);
                    requiredLevel += ingredient.Info.RequiredAmount;
                    if (Math.Floor(ingredient.MaxDura / 1000M) == Math.Floor(ingredient.Info.Durability / 1000M)) durability++;
                    if (Math.Floor(ingredient.CurrentDura / 1000M) == Math.Floor(ingredient.MaxDura / 1000M)) currentDura++;
                    itemAmount++;
                }

                // 原底板按矿石的英文基础名接受不同纯度编号，同名判断始终先用引擎解析模板。
                if (IsRefineOre(ingredient, oreTemplate))
                {
                    orePurity += (short)Math.Floor(ingredient.CurrentDura / 1000M);
                    oreAmount++;
                }

                Info.Refine[i] = null;
            }

            if ((totalDC == 0) && (totalMC == 0) && (totalSC == 0))
            {
                Info.CurrentRefine.RefineSuccessChance = 0;
                Info.CurrentRefine.RefinedValue = RefinedValue.None;
                Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;
                rules.Submit(Info.CurrentRefine, Envir.Now);

                if (Settings.RefineTime == 0)
                {
                    CollectRefine();
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
                }

                return;
            }

            if (oreAmount == 0)
            {
                Info.CurrentRefine.RefineSuccessChance = 0;
                Info.CurrentRefine.RefinedValue = RefinedValue.None;
                Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;
                rules.Submit(Info.CurrentRefine, Envir.Now);
                if (Settings.RefineTime == 0)
                {
                    CollectRefine();
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
                }
                return;
            }


            short refineStat = 0;

            if ((totalDC > totalMC) && (totalDC > totalSC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.DC;
                refineStat = totalDC;
            }

            if ((totalMC > totalDC) && (totalMC > totalSC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.MC;
                refineStat = totalMC;
            }

            if ((totalSC > totalDC) && (totalSC > totalMC))
            {
                Info.CurrentRefine.RefinedValue = RefinedValue.SC;
                refineStat = totalSC;
            }

            Info.CurrentRefine.RefineAdded = Settings.RefineIncrease;


            int itemSuccess = 0; //Chance out of 35%

            itemSuccess += (refineStat * 5) - Info.CurrentRefine.Info.RequiredAmount;
            itemSuccess += 5;
            if (itemSuccess > 10) itemSuccess = 10;
            if (itemSuccess < 0) itemSuccess = 0; //10%


            if ((requiredLevel / itemAmount) > (Info.CurrentRefine.Info.RequiredAmount - 5)) itemSuccess += 10; //20%
            if (durability == itemAmount) itemSuccess += 10; //30%
            if (currentDura == itemAmount) itemSuccess += 5; //35%

            int oreSuccess = 0; //Chance out of 35%

            if (oreAmount >= itemAmount) oreSuccess += 15; //15%
            if ((orePurity / oreAmount) >= (refineStat / itemAmount)) oreSuccess += 15; //30%
            if (orePurity == refineStat) oreSuccess += 5; //35%

            int luckSuccess = (Info.CurrentRefine.AddedStats[Stat.Luck] + 5); //Chance out of 10%
            if (luckSuccess > 10) luckSuccess = 10;
            if (luckSuccess < 0) luckSuccess = 0;


            int baseSuccess = Settings.RefineBaseChance; //20% as standard

            int successChance = (itemSuccess + oreSuccess + luckSuccess + baseSuccess);

            addedStats = (byte)(Info.CurrentRefine.AddedStats[Stat.MaxDC] + Info.CurrentRefine.AddedStats[Stat.MaxMC] + Info.CurrentRefine.AddedStats[Stat.MaxSC]);
            if (Info.CurrentRefine.Info.Type == ItemType.Weapon) addedStats = (short)(addedStats * Settings.RefineWepStatReduce);
            else addedStats = (short)(addedStats * Settings.RefineItemStatReduce);
            if (addedStats > 50) addedStats = 50;

            successChance -= addedStats;

            Info.CurrentRefine.RefineSuccessChance = successChance;
            rules.Submit(Info.CurrentRefine, Envir.Now);

            //END OF FORMULA

            if (Settings.RefineTime == 0)
            {
                CollectRefine();
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemRefiningCheckLater), Info.CurrentRefine.FriendlyName, Settings.RefineTime), ChatType.System);
            }
        }
        public void CollectRefine()
        {
            S.NPCCollectRefine p = new S.NPCCollectRefine { Success = false };

            if (Info.CurrentRefine == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotRefiningItems), ChatType.System);
                Enqueue(p);
                return;
            }

            if (!WeaponUpgradeRules.TryRead(Info.CurrentRefine, out var pending))
            {
                ReceiveChat("武器升级记录不匹配，请联系管理员。原武器保留在 NPC 处。", ChatType.System);
                Enqueue(p);
                return;
            }
            bool expired = pending?.DeadlineUtc is DateTime deadline && deadline <= Envir.Now;
            // 有期限的订单按同一个 UTC 时钟计算完工及失效。无期限旧单保持原有在线计时。
            if (pending?.ReadyUtc is DateTime ready)
                Info.CollectTime = Envir.Time + Math.Max(0L, (long)(ready - Envir.Now).TotalMilliseconds);
            if (!expired && Info.CollectTime > Envir.Time)
            {
                long remaining = Info.CollectTime - Envir.Time;
                string message = remaining < Settings.Minute
                    ? $"{Info.CurrentRefine.FriendlyName} 还需 {RemainingSeconds(remaining)} 秒即可领取。"
                    : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemReadyInMinutes, Info.CurrentRefine.FriendlyName, remaining / Settings.Minute);
                ReceiveChat(message, ChatType.System);
                Enqueue(p);
                return;
            }

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                if (Info.Inventory[i] != null) continue;
                index = i;
                break;
            }

            if (index == -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BagNoRoomForItem), Info.CurrentRefine.FriendlyName), ChatType.System);
                Enqueue(p);
                return;
            }

            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemReturned), ChatType.System);
            p.Success = true;

            // 过期只作废本次升级。留在 NPC 的原武器仍可领取，背包满时不改变它。
            if (expired)
            {
                Info.CurrentRefine.RefineAdded = 0;
                Info.CurrentRefine.RefinedValue = RefinedValue.None;
                Info.CurrentRefine.RefineSuccessChance = 0;
                WeaponUpgradeRules.Clear(Info.CurrentRefine);
                ReceiveChat("升级已过期，原武器已返还。", ChatType.System);
            }
            GainItem(Info.CurrentRefine);
            ScriptTriggers.WeaponEvent(this, "GetBackupgWeapon", Info.CurrentRefine); //claude/gom-cmd3-triggers

            Info.CurrentRefine = null;
            Info.CollectTime = 0;
            Enqueue(p);
        }
        public void CheckRefine(ulong uniqueID)
        {
            lock (WeaponUpgradeRules.Sync) CheckRefineWithSettings(uniqueID);
        }
        private void CheckRefineWithSettings(ulong uniqueID)
        {
            if (Dead) return;

            if (!IsAtNPC(NPCScript.RefineCheckKey)) return;

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                UserItem temp = Info.Inventory[i];
                if (temp == null || temp.UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return;

            if (Info.Inventory[index].RefineAdded == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NoCheckNotRefined), Info.Inventory[index].FriendlyName), ChatType.System);
                return;
            }

            UserItem item = Info.Inventory[index];
            ItemInfo protection = null;
            if (item.Info.Type == ItemType.Weapon && !WeaponUpgradeRules.TryProtection(Envir, out protection))
            {
                ReceiveChat("精炼保护物设置有误，请联系管理员。武器保留，修正后可继续试炼。", ChatType.System);
                return;
            }
            if (!WeaponUpgradeRules.TryRead(item, out var ticket))
            {
                ReceiveChat("武器升级记录不匹配，请联系管理员。原武器和试炼机会保留。", ChatType.System);
                return;
            }
            int room = WeaponUpgradeRules.Room(item, ticket?.MaxPoints ?? 0);
            RefinedValue result;
            int increase;
            if (ticket?.Roll is { } rate)
            {
                result = Envir.Random.Next(100) < rate.Success ? item.RefinedValue : RefinedValue.None;
                increase = rate.Points(Envir.Random.Next(100));
            }
            else
            {
                // 旧单和未启用自定义机率的系别保持原有材料公式、暴击及随机区间。
                result = Envir.Random.Next(1, 100) <= (ticket?.OldChance ?? item.RefineSuccessChance)
                    ? item.RefinedValue : RefinedValue.None;
                increase = item.RefineAdded;
                if (Envir.Random.Next(1, 100) < Settings.RefineCritChance)
                    increase = Math.Min(byte.MaxValue, increase * Settings.RefineCritIncrease);
            }
            increase = Math.Min(increase, room);
            if (ticket != null) WeaponUpgradeRules.Clear(item);
            item.RefineAdded = 0;
            item.RefinedValue = RefinedValue.None;
            item.RefineSuccessChance = 0;
            if (room == 0)
            {
                ReceiveChat("武器已达升级点数上限，原属性保留。", ChatType.System);
                Enqueue(new S.ItemUpgraded { Item = item });
                return;
            }

            bool improved = increase > 0 && result != RefinedValue.None;
            switch (result)
            {
                case RefinedValue.DC when increase > 0:
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CongratulationsExtraDC, item.FriendlyName, increase), ChatType.System);
                    item.AddedStats[Stat.MaxDC] = (int)Math.Min(int.MaxValue, (long)item.AddedStats[Stat.MaxDC] + increase);
                    break;
                case RefinedValue.MC when increase > 0:
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CongratulationsExtraMC, item.FriendlyName, increase), ChatType.System);
                    item.AddedStats[Stat.MaxMC] = (int)Math.Min(int.MaxValue, (long)item.AddedStats[Stat.MaxMC] + increase);
                    break;
                case RefinedValue.SC when increase > 0:
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CongratulationsExtraSC, item.FriendlyName, increase), ChatType.System);
                    item.AddedStats[Stat.MaxSC] = (int)Math.Min(int.MaxValue, (long)item.AddedStats[Stat.MaxSC] + increase);
                    break;
                default:
                    bool weapon = item.Info.Type == ItemType.Weapon;
                    if (!weapon || Settings.RefineFailureBreakWeapon)
                    {
                        if (!weapon || !StrengthenSystem.TryConsumeMaterials(this, protection, Settings.RefineProtectionCount, item))
                        {
                            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemSmashedOnTest, item.FriendlyName), ChatType.System);
                            Enqueue(new S.RefineItem { UniqueID = uniqueID });
                            Info.Inventory[index] = null;
                            ScriptTriggers.WeaponEvent(this, "WeaponRefineBroke", item);
                            return;
                        }

                        ReceiveChat("精炼失败，保护物已消耗，武器保留。", ChatType.System);
                    }
                    else
                    {
                        ReceiveChat("精炼失败，装备和原属性保留。", ChatType.System);
                    }
                    break;
            }

            Enqueue(new S.ItemUpgraded { Item = item });
            ScriptTriggers.WeaponEvent(this, improved ? "WeaponRefineSuccess" : "WeaponRefineFail", item);
        }

        #endregion

        #region Relationship

        public void NPCDivorce()
        {
            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotMarried), ChatType.System);
                return;
            }

            CharacterInfo lover = Envir.Partner(Info, mentor: false);
            if (lover == null) return;
            PlayerObject player = Envir.GetPlayer(lover.Name);

            Info.Married = 0;
            Info.MarriedDate = Envir.Now;

            if (Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                Enqueue(new S.RefreshItem { Item = Info.Equipment[(int)EquipmentSlot.RingL] });
            }

            GetRelationship(false);

            lover.Married = 0;
            lover.MarriedDate = Envir.Now;
            if (lover.Equipment[(int)EquipmentSlot.RingL] != null)
                lover.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;

            if (player != null)
            {
                player.GetRelationship(false);
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ForcefullyDivorced), ChatType.System);
                if (player.Info.Equipment[(int)EquipmentSlot.RingL] != null)
                    player.Enqueue(new S.RefreshItem { Item = player.Info.Equipment[(int)EquipmentSlot.RingL] });
            }
        }

        // 没结婚的人，左手戒指上不该还有婚戒的记号
        private void ClearStrayWeddingMark()
        {
            if (Info.Married == 0 && Info.Equipment[(int)EquipmentSlot.RingL] is { } ring) ring.WeddingRing = -1;
        }

        // 别人租给我的东西到期要还，不能当婚戒
        private bool RentedRing(UserItem ring)
        {
            if (ring.RentalInformation is not { RentalLocked: false }) return false;
            ReceiveChat("租来的戒指不能当婚戒。", ChatType.System);
            return true;
        }

        public bool CheckMakeWeddingRing()
        {
            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedMarriedForWeddingRing), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL] == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedRingOnLeftFinger), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing != -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.AlreadyWearingWeddingRing), ChatType.System);
                return false;
            }

            if (Info.Equipment[(int)EquipmentSlot.RingL].Info.Bind.HasFlag(BindMode.NoWeddingRing))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseRingType), ChatType.System);
                return false;
            }

            return !RentedRing(Info.Equipment[(int)EquipmentSlot.RingL]);
        }

        public void MakeWeddingRing()
        {
            if (CheckMakeWeddingRing())
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = Info.Married;
                Enqueue(new S.RefreshItem { Item = Info.Equipment[(int)EquipmentSlot.RingL] });
            }
        }

        public void ReplaceWeddingRing(ulong uniqueID)
        {
            if (Dead) return;

            if (!IsAtNPC(NPCScript.ReplaceWedRingKey)) return;

            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedMarriedForWeddingRing), ChatType.System);
                return;
            }

            UserItem temp = null;
            UserItem CurrentRing = Info.Equipment[(int)EquipmentSlot.RingL];

            if (CurrentRing == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotWearingUpgradeRing), ChatType.System);
                return;
            }

            if (CurrentRing.WeddingRing == -1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotWearingWeddingRingUpgrade), ChatType.System);
                return;
            }

            int index = -1;

            for (int i = 0; i < Info.Inventory.Length; i++)
            {
                temp = Info.Inventory[i];
                if (temp == null || temp.UniqueID != uniqueID) continue;
                index = i;
                break;
            }

            if (index == -1) return;

            temp = Info.Inventory[index];


            if (temp.Info.Type != ItemType.Ring)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotReplaceWeddingRing), ChatType.System);
                return;
            }

            if (!CanEquipItem(temp, (int)EquipmentSlot.RingL))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotEquipItemInUse), ChatType.System);
                return;
            }

            if (temp.Info.Bind.HasFlag(BindMode.NoWeddingRing))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotUseRingType), ChatType.System);
                return;
            }

            if (RentedRing(temp) || RentedRing(CurrentRing)) return;

            uint cost = (uint)((Info.Inventory[index].Info.RequiredAmount * 10) * Settings.ReplaceWedRingCost);

            if (cost > Account.Gold)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NotEnoughGoldForWeddingRing), ChatType.System);
                return;
            }

            Account.Gold -= cost;
            Enqueue(new S.LoseGold { Gold = cost });


            temp.WeddingRing = Info.Married;
            CurrentRing.WeddingRing = -1;

            Info.Equipment[(int)EquipmentSlot.RingL] = temp;
            Info.Inventory[index] = CurrentRing;

            Enqueue(new S.EquipItem { Grid = MirGridType.Inventory, UniqueID = temp.UniqueID, To = (int)EquipmentSlot.RingL, Success = true });

            Enqueue(new S.RefreshItem { Item = Info.Inventory[index] });
            Enqueue(new S.RefreshItem { Item = Info.Equipment[(int)EquipmentSlot.RingL] });
            RefreshStats();
        }

        public void MarriageRequest()
        {

            if (Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyMarried), ChatType.System);
                return;
            }

            if (Info.MarriedDate.AddDays(Settings.MarriageCooldown) > Envir.Now)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MarriageCooldownAfterDivorce), Settings.MarriageCooldown), ChatType.System);
                return;
            }

            if (Info.Level < Settings.MarriageLevelRequired)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NeedLevelToMarry), Settings.MarriageLevelRequired), ChatType.System);
                return;
            }

            Point target = Functions.PointMove(CurrentLocation, Direction, 1);

            if (!CurrentMap.ValidPoint(target)) return;
            Cell cell = CurrentMap.GetCell(target);
            PlayerObject player = null;

            if (cell.Objects == null || cell.Objects.Count < 1) return;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Envir.GetPlayer(ob.Name);
            }



            if (player != null)
            {


                if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedFaceEachOtherForMarriage), ChatType.System);
                    return;
                }

                if (player.Level < Settings.MarriageLevelRequired)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LoverMinLevelMarriage), Settings.MarriageLevelRequired), ChatType.System);
                    return;
                }

                if (player.Info.MarriedDate.AddDays(Settings.MarriageCooldown) > Envir.Now)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MarriageCooldownAfterDivorceOther), player.Name, Settings.MarriageCooldown), ChatType.System);
                    return;
                }

                if (!player.AllowMarriage && !ScriptAsks) //脚本仪式在页面里问对方（claude/gom-marry-master）
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ProposalNotAllowed), ChatType.System);
                    return;
                }

                if (player == this)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantMarryYourself), ChatType.System);
                    return;
                }

                if (player.Dead || Dead)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotMarryDeadPlayer), ChatType.System);
                    return;
                }

                if (player.MarriageProposal != null)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.AlreadyHasMarriageInvitation), player.Info.Name), ChatType.System);
                    return;
                }

                if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotWithinMarriageRange), player.Info.Name), ChatType.System);
                    return;
                }

                if (player.Info.Married != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyMarried), player.Info.Name), ChatType.System);
                    return;
                }

                player.MarriageProposal = this;
                if (!ScriptAsks) player.Enqueue(new S.MarriageRequest { Name = Info.Name });
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerForMarriageRequest), ChatType.System);
                return;
            }
        }

        public void MarriageReply(bool accept)
        {
            if (MarriageProposal == null || MarriageProposal.Info == null)
            {
                MarriageProposal = null;
                return;
            }

            if (!accept)
            {
                MarriageProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRefusedToMarryYou), Info.Name), ChatType.System);
                MarriageProposal = null;
                return;
            }

            if (Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyMarried), ChatType.System);
                MarriageProposal = null;
                return;
            }

            if (MarriageProposal.Info.Married != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyMarried), MarriageProposal.Info.Name), ChatType.System);
                MarriageProposal = null;
                return;
            }


            MarriageProposal.Info.Married = Info.Index;
            MarriageProposal.Info.MarriedDate = Envir.Now;

            Info.Married = MarriageProposal.Info.Index;
            Info.MarriedDate = Envir.Now;

            GetRelationship(false);
            MarriageProposal.GetRelationship(false);

            MarriageProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsMarriedTo), Info.Name), ChatType.System);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CongratulationsMarriedTo), MarriageProposal.Info.Name), ChatType.System);

            MarriageProposal = null;
        }

        public void DivorceRequest()
        {

            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotMarried), ChatType.System);
                return;
            }


            Point target = Functions.PointMove(CurrentLocation, Direction, 1);
            if (!CurrentMap.ValidPoint(target)) return;
            Cell cell = CurrentMap.GetCell(target);
            PlayerObject player = null;

            if (cell.Objects == null || cell.Objects.Count < 1) return;

            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob.Race != ObjectType.Player) continue;

                player = Envir.GetPlayer(ob.Name);
            }

            if (player == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                return;
            }

            if (player != null)
            {
                if (!Functions.FacingEachOther(Direction, CurrentLocation, player.Direction, player.CurrentLocation))
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                    return;
                }

                if (player == this)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantDivorceSelf), ChatType.System);
                    return;
                }

                if (player.Dead || Dead)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CantDivorceDeadPlayer), ChatType.System); //GOT TO HERE, NEED TO KEEP WORKING ON IT.
                    return;
                }

                if (player.Info.Index != Info.Married)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouNotMarriedTo), player.Info.Name), ChatType.System);
                    return;
                }

                if (!Functions.InRange(player.CurrentLocation, CurrentLocation, Globals.DataRange) || player.CurrentMap != CurrentMap)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.NotInDivorceRange), player.Info.Name), ChatType.System);
                    return;
                }

                player.DivorceProposal = this;
                if (!ScriptAsks) player.Enqueue(new S.DivorceRequest { Name = Info.Name });
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FaceLoverToDivorce), ChatType.System);
                return;
            }
        }

        public void DivorceReply(bool accept)
        {
            if (DivorceProposal == null || DivorceProposal.Info == null)
            {
                DivorceProposal = null;
                return;
            }

            if (!accept)
            {
                DivorceProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.HasRefusedDivorceYou), Info.Name), ChatType.System);
                DivorceProposal = null;
                return;
            }

            if (Info.Married == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNotRequireDivorce), ChatType.System);
                DivorceProposal = null;
                return;
            }

            // 提的人要还是现在的配偶
            if (DivorceProposal.Info.Index != Info.Married || DivorceProposal.Info.Married != Info.Index)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouNotMarriedTo), DivorceProposal.Info.Name), ChatType.System);
                DivorceProposal = null;
                return;
            }

            DivorceProposal.Info.Married = 0;
            DivorceProposal.Info.MarriedDate = Envir.Now;
            if (DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                DivorceProposal.Enqueue(new S.RefreshItem { Item = DivorceProposal.Info.Equipment[(int)EquipmentSlot.RingL] });
            }

            Info.Married = 0;
            Info.MarriedDate = Envir.Now;
            if (Info.Equipment[(int)EquipmentSlot.RingL] != null)
            {
                Info.Equipment[(int)EquipmentSlot.RingL].WeddingRing = -1;
                Enqueue(new S.RefreshItem { Item = Info.Equipment[(int)EquipmentSlot.RingL] });
            }

            DivorceProposal.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreDivorced), Info.Name), ChatType.System);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreDivorced), ChatType.System);

            GetRelationship(false);
            DivorceProposal.GetRelationship(false);
            DivorceProposal = null;
        }

        public void GetRelationship(bool CheckOnline = true)
        {
            if (Info.Married == 0)
            {
                Enqueue(new S.LoverUpdate { Name = "", Date = Info.MarriedDate, MapName = "", MarriedDays = 0 });
            }
            else
            {
                CharacterInfo Lover = Envir.Partner(Info, mentor: false);
                if (Lover == null) return;

                PlayerObject player = Envir.GetPlayer(Lover.Name);

                if (player == null)
                    Enqueue(new S.LoverUpdate { Name = Lover.Name, Date = Info.MarriedDate, MapName = "", MarriedDays = (short)(Envir.Now - Info.MarriedDate).TotalDays });
                else
                {
                    Enqueue(new S.LoverUpdate { Name = Lover.Name, Date = Info.MarriedDate, MapName = player.CurrentMap.Info.GameTitle, MarriedDays = (short)(Envir.Now - Info.MarriedDate).TotalDays });
                    if (CheckOnline)
                    {
                        player.GetRelationship(false);
                        player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasComeOnline), Info.Name), ChatType.System);
                    }
                }
            }
        }
        public void LogoutRelationship()
        {
            if (Info.Married == 0) return;
            CharacterInfo lover = Envir.Partner(Info, mentor: false);

            if (lover == null) return;

            PlayerObject player = Envir.GetPlayer(lover.Name);
            if (player != null)
            {
                player.Enqueue(new S.LoverUpdate { Name = Info.Name, Date = player.Info.MarriedDate, MapName = "", MarriedDays = (short)(Envir.Now - Info.MarriedDate).TotalDays });
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasGoneOffline), Info.Name), ChatType.System);
            }
        }

        #endregion

        #region Mentorship

        public void MentorBreak(bool force = false)
        {
            if (Info.Mentor == 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NoMentorship), ChatType.System);
                return;
            }

            CharacterInfo partner = Envir.Partner(Info, mentor: true);
            if (partner == null) return;
            PlayerObject partnerP = Envir.GetPlayer(partner.Name);

            if (force)
            {
                Info.MentorDate = Envir.Now.AddDays(Settings.MentorLength);
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouHaveMentorshipCooldown), Settings.MentorLength), ChatType.System);
            }
            else
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentorshipExpired), ChatType.System);
            }

            if (Info.IsMentor)
            {
                if (partnerP != null)
                {
                    Info.MentorExp += partnerP.MenteeEXP;
                    partnerP.MenteeEXP = 0;
                }
            }
            else
            {
                // 师父不在线也照样记给他。
                partner.MentorExp += MenteeEXP;
                MenteeEXP = 0;
            }

            Info.Mentor = 0;
            GetMentor(false);

            if (Info.IsMentor && Info.MentorExp > 0)
            {
                GainExp((uint)Info.MentorExp);
                Info.MentorExp = 0;
            }

            partner.Mentor = 0;

            if (partnerP != null)
            {
                partnerP.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentorshipExpired), ChatType.System);
                partnerP.GetMentor(false);
                if (partner.IsMentor && partner.MentorExp > 0)
                {
                    partnerP.GainExp((uint)partner.MentorExp);
                    Info.MentorExp = 0;
                }
            }
            else
            {
                if (partner.IsMentor && partner.MentorExp > 0)
                {
                    partner.Experience += partner.MentorExp;
                    partner.MentorExp = 0;
                }
            }

            Info.IsMentor = false;
            partner.IsMentor = false;
            Info.MentorExp = 0;
            partner.MentorExp = 0;
        }

        public void AddMentor(string Name)
        {
            if (Info.Mentor != 0)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyHaveMentor), ChatType.System);
                return;
            }

            if (Info.Name == Name)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCantMentorYourself), ChatType.System);
                return;
            }

            if (Info.MentorDate > Envir.Now)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCantStartNewMentorship), ChatType.System);
                return;
            }

            PlayerObject mentor = Envir.GetPlayer(Name);

            if (mentor == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotFindPlayerByName), Name), ChatType.System);
            }
            else
            {
                // 他正在考虑别人的申请，不去顶掉。
                if (mentor.MentorRequest != null && mentor.MentorRequest != this && mentor.MentorRequest.Node != null)
                {
                    ReceiveChat($"{mentor.Info.Name} 正在考虑别人的拜师申请，等一下再试。", ChatType.System);
                    return;
                }

                if (!mentor.AllowMentor && !ScriptAsks)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNotAllowMentorRequests), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (mentor.Info.MentorDate > Envir.Now)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCantStartMentorshipYet), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (mentor.Info.Mentor != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsAlreadyMentor), mentor.Info.Name), ChatType.System);
                    return;
                }

                if (Info.Class != mentor.Info.Class)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.MentoredBySameClass), ChatType.System);
                    return;
                }
                if ((Info.Level + Settings.MentorLevelGap) > mentor.Level)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouCanBeMentoredByHigherLevel), Settings.MentorLevelGap), ChatType.System);
                    return;
                }

                mentor.MentorRequest = this;
                if (!ScriptAsks) mentor.Enqueue(new S.MentorRequest { Name = Info.Name, Level = Info.Level });
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RequestSent), ChatType.System);
            }

        }

        public void MentorReply(bool accept)
        {
            if (MentorRequest == null || MentorRequest.Info == null)
            {
                MentorRequest = null;
                return;
            }

            if (!accept)
            {
                MentorRequest.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerRefusedMentor), Info.Name), ChatType.System);
                MentorRequest = null;
                return;
            }

            if (Info.Mentor != 0)
            {
                MentorRequest = null;
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAlreadyHaveStudent), ChatType.System);
                return;
            }

            string studentName = MentorRequest.Info.Name;
            PlayerObject student = Envir.GetPlayer(studentName);
            MentorRequest = null;

            if (student == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerNoLongerOnline), studentName), ChatType.System);
                return;
            }
            else
            {
                if (student.Info.Mentor != 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerAlreadyHasMentor), student.Info.Name), ChatType.System);
                    return;
                }
                if (Info.Class != student.Info.Class)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCanOnlyMentorSameClass), ChatType.System);
                    return;
                }
                if ((Info.Level - Settings.MentorLevelGap) < student.Level)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouCanMentorBelowLevel), Settings.MentorLevelGap), ChatType.System);
                    return;
                }

                student.Info.Mentor = Info.Index;
                student.Info.IsMentor = false;
                Info.Mentor = student.Info.Index;
                Info.IsMentor = true;
                student.Info.MentorDate = Envir.Now;
                Info.MentorDate = Envir.Now;

                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreMentorOf), student.Info.Name), ChatType.System);
                student.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouAreMentoredBy), Info.Name), ChatType.System);
                GetMentor(false);
                student.GetMentor(false);
            }
        }

        public void GetMentor(bool CheckOnline = true)
        {
            if (Info.Mentor == 0)
            {
                Enqueue(new S.MentorUpdate { Name = "", Level = 0, Online = false, MenteeEXP = 0 });
            }
            else
            {
                CharacterInfo mentor = Envir.Partner(Info, mentor: true);
                if (mentor == null) return;

                PlayerObject player = Envir.GetPlayer(mentor.Name);

                Enqueue(new S.MentorUpdate { Name = mentor.Name, Level = mentor.Level, Online = player != null, MenteeEXP = Info.MentorExp });

                if (player != null && CheckOnline)
                {
                    player.GetMentor(false);
                    player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasComeOnline), Info.Name), ChatType.System);
                }
            }
        }

        public void LogoutMentor()
        {
            if (Info.Mentor == 0) return;

            CharacterInfo mentor = Envir.Partner(Info, mentor: true);

            if (mentor == null) return;

            PlayerObject player = Envir.GetPlayer(mentor.Name);

            if (!Info.IsMentor)
            {
                mentor.MentorExp += MenteeEXP;
            }

            if (player != null)
            {
                player.Enqueue(new S.MentorUpdate { Name = Info.Name, Level = Info.Level, Online = false, MenteeEXP = mentor.MentorExp });
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasGoneOffline), Info.Name), ChatType.System);
            }
        }

        #endregion

        #region Gameshop

        public void GameShopStock(GameShopItem item)
        {
            int purchased;
            int StockLevel;

            if (item.iStock) //Invididual Stock
            {
                Info.GSpurchases.TryGetValue(item.GIndex, out purchased);
            }
            else //Server Stock
            {
                Envir.GameshopLog.TryGetValue(item.GIndex, out purchased);
            }

            if (item.Stock - purchased >= 0)
            {
                StockLevel = item.Stock - purchased;
                Enqueue(new S.GameShopStock { GIndex = item.GIndex, StockLevel = StockLevel });
            }

        }

        private int _gameShopPricePercent = 100;
        private HashSet<int> _gameShopFixedPriceIds = new();
        private bool _gameShopPriceListAvailable;

        internal void SetGameShopPriceRate(int percent)
        {
            if (_gameShopPricePercent == percent) return;

            _gameShopPricePercent = percent;
            if (_gameShopPriceListAvailable && Connection?.ScriptUiVersion >= C.ClientVersion.ShopQuoteUiVersion)
                GetGameShop();
        }

        private uint GameShopQuote(GameShopItem product, uint basePrice)
        {
            if (_gameShopPricePercent == 100 || _gameShopFixedPriceIds == null ||
                _gameShopFixedPriceIds.Contains(product.GIndex) || Connection == null || Connection.ScriptUiVersion < C.ClientVersion.ShopQuoteUiVersion)
                return basePrice;

            return (uint)(((ulong)basePrice * (uint)_gameShopPricePercent + 99) / 100);
        }

        public void GameshopBuy(int GIndex, byte Quantity, int PType)
        {
            if (Settings.GameShopBuyIntervalSeconds > 0 && Info.LastGameShopPurchase is long lastPurchase)
            {
                long remaining = Settings.GameShopBuyIntervalSeconds * Settings.Second - (Envir.Time - lastPurchase);
                if (remaining > 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameShopPurchaseInterval,
                        (remaining + Settings.Second - 1) / Settings.Second), ChatType.System);
                    return;
                }
            }
            if (Quantity < 1 || Quantity > 99) return;

            List<GameShopItem> shopList = Envir.GameShopList;
            GameShopItem Product = null;

            int purchased;
            bool stockAvailable = false;
            bool canAfford = false;
            uint CreditCost = 0;
            uint GoldCost = 0;

            for (int i = 0; i < shopList.Count; i++)
            {
                if (shopList[i].GIndex == GIndex)
                {
                    Product = shopList[i];
                    break;
                }
            }

            if (Product == null || Product.Info == null || Product.Count < 1 || Product.Info.StackSize < 1)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouBuyItemNotInShop), ChatType.System);
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyNonexistentItem), Info.Name));
                return;
            }

            if (((decimal)(Quantity * Product.Count) / Product.Info.StackSize) > 5) return;

            if (Product.Stock != 0)
            {

                if (Product.iStock) //Invididual Stock
                {
                    Info.GSpurchases.TryGetValue(Product.GIndex, out purchased);
                }
                else //Server Stock
                {
                    Envir.GameshopLog.TryGetValue(Product.GIndex, out purchased);
                }

                if (Product.Stock - purchased - Quantity >= 0)
                {
                    stockAvailable = true;
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouBuyMoreThanAvailable), ChatType.System);
                    GameShopStock(Product);
                    MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemStockUnavailable), Info.Name, Product.Info.FriendlyName, Quantity));
                    return;
                }
            }
            else
            {
                stockAvailable = true;
            }

            if (stockAvailable)
            {
                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemStockAvailable), Info.Name, Product.Info.FriendlyName, Quantity));

                if (PType == 0)
                {
                    var cost = (ulong)GameShopQuote(Product, Product.CreditPrice) * Quantity;
                    if (Product.CanBuyCredit && cost <= Account.Credit)
                    {
                        canAfford = true;
                        CreditCost = (uint)cost;
                    }
                }
                else if (PType == 1)
                {
                    var goldcost = (ulong)GameShopQuote(Product, Product.GoldPrice) * Quantity;
                    if (Product.CanBuyGold && goldcost <= Account.Gold)
                    {
                        canAfford = true;
                        GoldCost = (uint)goldcost;
                    }
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouDontHaveEnoughCurrency), ChatType.System);
                    MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemNotEnoughCurrency), Info.Name, Product.Info.FriendlyName, Quantity));
                    return;
                }
            }
            else
            {
                return;
            }

            if (canAfford)
            {
                ItemInfo itemInfo = Envir.GetItemInfo(Product.ItemIndex);
                if (itemInfo == null || itemInfo.StackSize == 0)
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouBuyItemNotInShop), ChatType.System);
                    return;
                }

                var items = Envir.CreateFreshItemStacks(itemInfo, Quantity * Product.Count);
                if (!ReceiveDelivery(items)) return;
                Info.LastGameShopPurchase = Envir.Time;

                MessageQueue.EnqueueDebugging(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerBuyItemEnoughCurrency), Info.Name, Product.Info.FriendlyName, Quantity, PType));
                if (PType == 0)
                {
                    Account.Credit -= CreditCost;
                    Report.CreditChanged(CreditCost, true, Product.Info.FriendlyName);
                    if (CreditCost != 0) Enqueue(new S.LoseCredit { Credit = CreditCost });

                }
                if (PType == 1)
                {
                    Account.Gold -= GoldCost;
                    Report.GoldChanged(GoldCost, true, Product.Info.FriendlyName);
                    if (GoldCost != 0) Enqueue(new S.LoseGold { Gold = GoldCost });
                }

                if (Product.iStock && Product.Stock != 0)
                {
                    Info.GSpurchases.TryGetValue(Product.GIndex, out purchased);
                    if (purchased == 0)
                    {
                        Info.GSpurchases[Product.GIndex] = Quantity;
                    }
                    else
                    {
                        Info.GSpurchases[Product.GIndex] += Quantity;
                    }
                }

                Envir.GameshopLog.TryGetValue(Product.GIndex, out purchased);
                if (purchased == 0)
                {
                    Envir.GameshopLog[Product.GIndex] = Quantity;
                }
                else
                {
                    Envir.GameshopLog[Product.GIndex] += Quantity;
                }

                if (Product.Stock != 0) GameShopStock(Product);
            }
            else
            {
                return;
            }

            Report.ItemGSBought(Product, Quantity, CreditCost, GoldCost);
            ScriptTriggers.PersonBought(this, Product, Quantity, CreditCost, GoldCost);
            ReceiveChat("商城购买已放入背包。", ChatType.Hint);
        }

        public void GetGameShop()
        {
            bool refreshing = _gameShopPriceListAvailable;
            if (!refreshing)
            {
                _gameShopPriceListAvailable = true;
                _gameShopFixedPriceIds = Settings.TryReadShopFixedPriceIds(Settings.GameShopFixedPriceIds, out var ids) ? ids : null;
            }

            int purchased;
            int stockLevel;

            for (int i = 0; i < Envir.GameShopList.Count; i++)
            {
                var item = Envir.GameShopList[i];
                uint goldPrice = GameShopQuote(item, item.GoldPrice);
                uint creditPrice = GameShopQuote(item, item.CreditPrice);
                var quoted = goldPrice != item.GoldPrice || creditPrice != item.CreditPrice
                    ? item.WithQuote(goldPrice, creditPrice)
                    : item;
                string description = Connection?.ScriptUiVersion >= C.ClientVersion.ShopDescriptionUiVersion
                    ? GameShopDescriptions.Get(item) : "";

                if (item.Stock != 0)
                {
                    if (item.iStock) //Individual Stock
                    {
                        Info.GSpurchases.TryGetValue(item.GIndex, out purchased);
                    }
                    else //Server Stock
                    {
                        Envir.GameshopLog.TryGetValue(item.GIndex, out purchased);
                    }

                    if (item.Stock - purchased >= 0)
                    {
                        stockLevel = item.Stock - purchased;
                        if (stockLevel > 0 || !refreshing)
                            Enqueue(new S.GameShopInfo { Item = quoted, StockLevel = stockLevel, Description = description });
                    }
                }
                else
                {
                    Enqueue(new S.GameShopInfo { Item = quoted, StockLevel = item.Stock, Description = description });
                }
            }
        }

        #endregion

        #region ConquestWall
        public void CheckConquest(bool checkPalace = false)
        {
            if (CurrentMap.tempConquest == null && CurrentMap.Conquest != null)
            {
                ConquestObject swi = CurrentMap.GetConquest(CurrentLocation);
                if (swi != null)
                    EnterSabuk();
                else
                    LeaveSabuk();
            }
            else if (CurrentMap.tempConquest != null)
            {
                if (checkPalace && CurrentMap == CurrentMap.tempConquest.PalaceMap && CurrentMap.tempConquest.GameType == ConquestGame.CapturePalace)
                {
                    CurrentMap.tempConquest.TakeConquest(this);
                    // 占下来要是停战了，按停战后的样子重新算一次。
                    if (CurrentMap.tempConquest == null)
                    {
                        CheckConquest();
                        return;
                    }
                }

                EnterSabuk();
            }
        }
        public void EnterSabuk()
        {
            if (WarZone) return;
            WarZone = true;
            RefreshNameColour();
        }

        public void LeaveSabuk()
        {
            if (!WarZone) return;
            WarZone = false;
            RefreshNameColour();
        }
        #endregion

        #region Rental

        public void GetRentedItems()
        {
            Enqueue(new S.GetRentedItems { RentedItems = Info.RentedItems });
        }

        public void ItemRentalRequest()
        {
            if (Dead)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableRentItemsWhileDead), ChatType.System);
                return;
            }

            if (ItemRentalPartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouAreRentingItem), ChatType.System);
                return;
            }

            var targetPosition = Functions.PointMove(CurrentLocation, Direction, 1);
            if (!CurrentMap.ValidPoint(targetPosition)) return;
            var targetCell = CurrentMap.GetCell(targetPosition);
            PlayerObject targetPlayer = null;

            if (targetCell.Objects == null || targetCell.Objects.Count < 1)
                return;

            foreach (var mapObject in targetCell.Objects)
            {
                if (mapObject.Race != ObjectType.Player)
                    continue;

                targetPlayer = Envir.GetPlayer(mapObject.Name);
            }

            if (targetPlayer == null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerToRentItem), ChatType.System);
                return;
            }

            if (Info.RentedItems.Count >= 3)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableRentMoreThan3Items), ChatType.System);
                return;
            }

            if (targetPlayer.Info.HasRentedItem)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableToRentItems), targetPlayer.Name), ChatType.System);
                return;
            }

            if (!Functions.FacingEachOther(Direction, CurrentLocation, targetPlayer.Direction,
                targetPlayer.CurrentLocation))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.FacePlayerToRentItem), ChatType.System);
                return;
            }

            if (targetPlayer == this)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotRentItemsYourself), ChatType.System);
                return;
            }

            if (targetPlayer.Dead)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableRentItemsToPlayerWhileDead), targetPlayer.Name), ChatType.System);
                return;
            }

            if (!Functions.InRange(targetPlayer.CurrentLocation, CurrentLocation, Globals.DataRange)
                || targetPlayer.CurrentMap != CurrentMap)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.TargetNotInRange), targetPlayer.Name), ChatType.System);
                return;
            }

            if (targetPlayer.ItemRentalPartner != null)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerIsBusy), targetPlayer.Name), ChatType.System);
                return;
            }

            ItemRentalPartner = targetPlayer;
            targetPlayer.ItemRentalPartner = this;

            Enqueue(new S.ItemRentalRequest { Name = targetPlayer.Name, Renting = false });
            ItemRentalPartner.Enqueue(new S.ItemRentalRequest { Name = Name, Renting = true });
        }

        public void SetItemRentalFee(uint amount)
        {
            if (ItemRentalFeeLocked)
                return;

            if ((ulong)amount + ItemRentalFeeAmount >= uint.MaxValue)
                return;

            if (Account.Gold < amount)
                return;

            if (ItemRentalPartner == null)
                return;

            ItemRentalFeeAmount += amount;
            Account.Gold -= amount;

            Enqueue(new S.LoseGold { Gold = amount });
            ItemRentalPartner.Enqueue(new S.ItemRentalFee { Amount = amount });
        }

        public void SetItemRentalPeriodLength(uint days)
        {
            if (days < 1 || days > 30)
                return;

            if (ItemRentalItemLocked)
                return;

            if (ItemRentalPartner == null || RentalTermsLocked())
                return;

            ItemRentalPeriodLength = days;
            ItemRentalPartner.Enqueue(new S.ItemRentalPeriod { Days = days });
        }

        public void DepositRentalItem(int from, int to)
        {
            var packet = new S.DepositRentalItem { From = from, To = to, Success = false };

            if (ItemRentalItemLocked || ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this || RentalTermsLocked())
            {
                Enqueue(packet);
                return;
            }

            if (from < 0 || from >= Info.Inventory.Length)
            {
                Enqueue(packet);
                return;
            }

            // TODO: Change this check.
            if (to < 0 || to >= 1)
            {
                Enqueue(packet);
                return;
            }

            var item = Info.Inventory[from];

            if (item == null)
            {
                Enqueue(packet);
                return;
            }

            if (item.RentalInformation?.RentalLocked == true)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRentUntil), item.FriendlyName, item.RentalInformation.ExpiryDate), ChatType.System);
                Enqueue(packet);
                return;
            }

            if (item.Info.Bind.HasFlag(BindMode.UnableToRent))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRent), item.FriendlyName), ChatType.System);
                Enqueue(packet);
                return;
            }

            if (item.RentalInformation != null && item.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToRent))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UnableToRentBelongsTo), item.FriendlyName, item.RentalInformation.OwnerName), ChatType.System);
                Enqueue(packet);
                return;
            }

            if (ItemRentalDepositedItem == null)
            {
                ItemRentalDepositedItem = item;
                Info.Inventory[from] = null;

                packet.Success = true;
                RefreshBagWeight();
                UpdateRentalItem();
                Report.ItemMoved(item, MirGridType.Inventory, MirGridType.Renting, from, to);
            }

            Enqueue(packet);
        }

        public void RetrieveRentalItem(int from, int to)
        {
            var packet = new S.RetrieveRentalItem { From = from, To = to, Success = false };

            if (ItemRentalItemLocked || RentalTermsLocked())
            {
                Enqueue(packet);
                return;
            }

            // TODO: Change this check.
            if (from < 0 || from >= 1)
            {
                Enqueue(packet);
                return;
            }

            if (to < 0 || to >= Info.Inventory.Length)
            {
                Enqueue(packet);
                return;
            }

            var item = ItemRentalDepositedItem;

            if (item == null)
            {
                Enqueue(packet);
                return;
            }

            if (Info.Inventory[to] == null)
            {
                Info.Inventory[to] = item;
                ItemRentalDepositedItem = null;

                packet.Success = true;
                RefreshBagWeight();
                UpdateRentalItem();
                Report.ItemMoved(item, MirGridType.Renting, MirGridType.Inventory, from, to);
            }

            Enqueue(packet);
        }

        // 对方按看到的物品和天数锁了租金，之后不能再换
        private bool RentalTermsLocked()
        {
            if (ItemRentalPartner?.ItemRentalFeeLocked != true) return false;
            ReceiveChat("对方已经锁定租金，要改请先取消这次租借。", ChatType.System);
            return true;
        }

        private void UpdateRentalItem()
        {
            if (ItemRentalPartner == null)
                return;

            if (ItemRentalDepositedItem != null)
                ItemRentalPartner.CheckItem(ItemRentalDepositedItem);

            ItemRentalPartner.Enqueue(new S.UpdateRentalItem { LoanItem = ItemRentalDepositedItem });
        }

        public void CancelItemRental()
        {
            if (ItemRentalPartner == null)
                return;

            ItemRentalRemoveLocks();

            var rentalPair = new[]  {
                ItemRentalPartner,
                this
            };

            for (var i = 0; i < 2; i++)
            {
                if (rentalPair[i] == null)
                    continue;

                if (rentalPair[i].ItemRentalDepositedItem != null)
                {
                    var item = rentalPair[i].ItemRentalDepositedItem;

                    if (FreeSpace(rentalPair[i].Info.Inventory) < 1)
                    {
                        rentalPair[i].GainItemMail(item, 1);
                        rentalPair[i].Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                        rentalPair[i].ItemRentalDepositedItem = null;

                        Report.ItemMailed(item, item.Count, 1);
                    }

                    for (var j = 0; j < rentalPair[i].Info.Inventory.Length; j++)
                    {
                        if (rentalPair[i].Info.Inventory[j] != null)
                            continue;

                        if (rentalPair[i].CanGainItem(item))
                            rentalPair[i].RetrieveRentalItem(0, j);
                        else
                        {
                            rentalPair[i].GainItemMail(item, 1);
                            rentalPair[i].Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });

                            Report.ItemMailed(item, item.Count, 1);
                        }

                        rentalPair[i].ItemRentalDepositedItem = null;

                        break;
                    }
                }

                if (rentalPair[i].ItemRentalFeeAmount > 0)
                {
                    rentalPair[i].RefundGold(rentalPair[i].ItemRentalFeeAmount);
                    rentalPair[i].ItemRentalFeeAmount = 0;

                    Report.GoldChanged(rentalPair[i].ItemRentalFeeAmount, false);
                }

                rentalPair[i].ItemRentalPartner = null;
                rentalPair[i].Enqueue(new S.CancelItemRental());
            }
        }

        public void ItemRentalLockFee()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this) return;

            S.ItemRentalLock p = new S.ItemRentalLock { Success = false, GoldLocked = false, ItemLocked = false };

            if (ItemRentalFeeAmount > 0 && ItemRentalPartner.ItemRentalDepositedItem == null)
                ReceiveChat("对方还没有放上物品。", ChatType.System);
            else if (ItemRentalFeeAmount > 0)
            {
                ItemRentalFeeLocked = true;
                p.GoldLocked = true;
                p.Success = true;

                ItemRentalPartner.Enqueue(new S.ItemRentalPartnerLock { GoldLocked = ItemRentalFeeLocked });
            }

            if (ItemRentalFeeLocked && ItemRentalPartner.ItemRentalItemLocked)
                ItemRentalPartner.Enqueue(new S.CanConfirmItemRental());
            else if (ItemRentalFeeLocked && !ItemRentalPartner.ItemRentalItemLocked)
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLockedRentalFee), Name), ChatType.System);

            Enqueue(p);
        }

        public void ItemRentalLockItem()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this) return;

            S.ItemRentalLock p = new S.ItemRentalLock { Success = false, GoldLocked = false, ItemLocked = false };

            if (ItemRentalDepositedItem != null)
            {
                ItemRentalItemLocked = true;
                p.ItemLocked = true;
                p.Success = true;

                ItemRentalPartner.Enqueue(new S.ItemRentalPartnerLock { ItemLocked = ItemRentalItemLocked });
            }

            if (ItemRentalItemLocked && ItemRentalPartner.ItemRentalFeeLocked)
                Enqueue(new S.CanConfirmItemRental());
            else if (ItemRentalItemLocked && !ItemRentalPartner.ItemRentalFeeLocked)
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerLockedRentalItem), Name), ChatType.System);


            Enqueue(p);
        }

        private void ItemRentalRemoveLocks()
        {
            ItemRentalFeeLocked = false;
            ItemRentalItemLocked = false;

            if (ItemRentalPartner == null)
                return;

            ItemRentalPartner.ItemRentalFeeLocked = false;
            ItemRentalPartner.ItemRentalItemLocked = false;
        }

        public void ConfirmItemRental()
        {
            if (ItemRentalPartner == null || ItemRentalPartner.ItemRentalPartner != this ||
                ItemRentalPartner == this || Dead || ItemRentalPartner.Dead)
            {
                CancelItemRental();
                return;
            }

            if (Info.RentedItems.Count >= 3)
            {
                CancelItemRental();
                return;
            }

            if (ItemRentalPartner.Info.HasRentedItem)
            {
                CancelItemRental();
                return;
            }

            if (ItemRentalDepositedItem == null)
                return;

            if (ItemRentalPartner.ItemRentalFeeAmount <= 0)
                return;

            if (ItemRentalDepositedItem.Info.Bind.HasFlag(BindMode.UnableToRent))
                return;

            if (ItemRentalDepositedItem.RentalInformation != null &&
                ItemRentalDepositedItem.RentalInformation.BindingFlags.HasFlag(BindMode.UnableToRent))
                return;

            if (!Functions.InRange(ItemRentalPartner.CurrentLocation, CurrentLocation, Globals.DataRange)
                || ItemRentalPartner.CurrentMap != CurrentMap || !Functions.FacingEachOther(Direction, CurrentLocation,
                    ItemRentalPartner.Direction, ItemRentalPartner.CurrentLocation))
            {
                CancelItemRental();
                return;
            }

            if (!ItemRentalItemLocked || !ItemRentalPartner.ItemRentalFeeLocked ||
                ItemRentalPeriodLength < 1 || ItemRentalPeriodLength > 30)
                return;

            if (!ItemRentalPartner.CanGainItem(ItemRentalDepositedItem))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableReceiveItem), ItemRentalPartner.Name), ChatType.System);
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.UnableToAcceptRentalItem), ChatType.System);
                CancelItemRental(); //押着的东西和租金一起退
                return;
            }

            if (!CanGainGold(ItemRentalPartner.ItemRentalFeeAmount))
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotReceiveMoreGold), ChatType.System);
                ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerUnableReceiveGold), Name), ChatType.System);
                CancelItemRental();
                return;
            }

            var item = ItemRentalDepositedItem;
            item.RentalInformation = new RentalInformation
            {
                OwnerName = Name,
                ExpiryDate = Envir.Now.AddDays(ItemRentalPeriodLength),
                BindingFlags = BindMode.DontDrop | BindMode.DontStore | BindMode.DontSell | BindMode.DontTrade | BindMode.UnableToRent | BindMode.DontUpgrade | BindMode.UnableToDisassemble
            };

            var itemRentalInformation = new ItemRentalInformation
            {
                ItemId = item.UniqueID,
                ItemName = item.FriendlyName,
                RentingPlayerName = ItemRentalPartner.Name,
                ItemReturnDate = item.RentalInformation.ExpiryDate,

            };

            Info.RentedItems.Add(itemRentalInformation);
            ItemRentalDepositedItem = null;

            ItemRentalPartner.GainItem(item);
            ItemRentalPartner.Info.HasRentedItem = true;
            ItemRentalPartner.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouHaveRentedFromUntil), item.FriendlyName, Name, item.RentalInformation.ExpiryDate), ChatType.System);

            GainGold(ItemRentalPartner.ItemRentalFeeAmount);
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ReceivedGoldForItemRental), ItemRentalPartner.ItemRentalFeeAmount), ChatType.System);
            ItemRentalPartner.ItemRentalFeeAmount = 0;

            Enqueue(new S.ConfirmItemRental());
            ItemRentalPartner.Enqueue(new S.ConfirmItemRental());

            ItemRentalRemoveLocks();

            ItemRentalPartner.ItemRentalPartner = null;
            ItemRentalPartner = null;
        }

        #endregion

        public Server.MirEnvir.Timer GetTimer(string key)
        {
            var timerKey = Name + "-" + key;

            if (Envir.Timers.ContainsKey(timerKey))
            {
                return Envir.Timers[timerKey];
            }

            return null;
        }
        public void SetTimer(string key, int seconds, byte type = 0)
        {
            if (seconds < 0) seconds = 0;

            var timerKey = Name + "-" + key;

            Timer t = new Timer(timerKey, seconds, type);

            Envir.Timers[timerKey] = t;

            Enqueue(new S.SetTimer { Key = t.Key, Seconds = t.Seconds, Type = t.Type });
        }
        public void ExpireTimer(string key)
        {
            var timerKey = Name + "-" + key;

            if (Envir.Timers.ContainsKey(timerKey))
            {
                Envir.Timers.Remove(timerKey);
            }

            Enqueue(new S.ExpireTimer { Key = timerKey });
        }
        public void SetCompass(Point location)
        {
            Enqueue(new S.SetCompass { Location = location });
        }
        public bool HasHero
        {
            get { return CurrentHero != null; }
        }
        public bool HeroSpawned
        {
            get { return Hero != null; }
        }
        public void SummonHero() => SummonHero(raiseScriptLogin: true);

        private void SummonHero(bool raiseScriptLogin)
        {
            if (CurrentMap.Info.NoHero)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSummonHeroOnMap), ChatType.System);
                return;
            }

            HeroObject hero = CurrentHero.Class switch
            {
                MirClass.Warrior => new WarriorHero(CurrentHero, this),
                MirClass.Wizard => new WizardHero(CurrentHero, this),
                MirClass.Taoist => new TaoistHero(CurrentHero, this),
                MirClass.Assassin => new AssassinHero(CurrentHero, this),
                MirClass.Archer => new ArcherHero(CurrentHero, this),
                _ => new HeroObject(CurrentHero, this)
            };

            hero.ActionTime = Envir.Time + 1000;
            hero.RefreshNameColour();

            if (!hero.Dead)
                SpawnHero(hero);

            Hero = hero;
            Info.HeroSpawned = true;
            Enqueue(new S.UpdateHeroSpawnState { State = hero.Dead ? HeroSpawnState.Dead : HeroSpawnState.Summoned });
            if (raiseScriptLogin && !hero.Dead) ScriptTriggers.OnHeroScript(hero, "HeroLogin");
        }

        internal void ChangeScriptHeroJob(MirClass job)
        {
            if (CurrentHero == null || CurrentHero.Class == job) return;
            bool summoned = Hero != null;
            if (summoned) DespawnHero();
            CurrentHero.Class = job;
            if (summoned && CurrentMap?.Info.NoHero == false) SummonHero(raiseScriptLogin: false);
            ManageHeroes();
        }
        private void SpawnHero(HeroObject hero)
        {
            if (CurrentMap.ValidPoint(Front))
                hero.Spawn(CurrentMap, Front);
            else
                hero.Spawn(CurrentMap, CurrentLocation);

            for (int i = 0; i < hero.Buffs.Count; i++)
            {
                var buff = hero.Buffs[i];
                buff.LastTime = Envir.Time;
                buff.ObjectID = hero.ObjectID;

                hero.AddBuff(buff.Type, null, (int)buff.ExpireTime, buff.Stats, true, true, buff.Values);
            }
        }
        public void DespawnHero()
        {
            if (Hero == null) return;

            Hero.Despawn(true);
            Hero = null;

            Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.Unsummoned });

            Console.WriteLine("[Hero] Hero forcibly despawned and removed.");
        }
        public void ReviveHero()
        {
            if (CurrentMap.Info.NoHero)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroCannotReviveOnMap), ChatType.System);
                return;
            }
            if (CurrentHero == null) return;
            if (CurrentHero.HP != 0) return;

            if (Hero != null)
            {
                if (Hero.Node != null)
                {
                    Hero.Revive(Hero.Stats[Stat.HP], true);
                }
                else
                {
                    CurrentHero.HP = Hero.Stats[Stat.HP];
                    Hero.Dead = false;
                    SpawnHero(Hero);
                }
                Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.Summoned });
            }
            else CurrentHero.HP = -1;
        }

        public void SealHero()
        {
            if (CurrentHero == null) return;
            if (FreeSpace(Info.Inventory) == 0) return;
            if (Settings.HeroSealItemName == string.Empty) return;

            if (Settings.HeroMaximumSealCount > 0 && CurrentHero.SealCount >= Settings.HeroMaximumSealCount)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroCannotBeSealed), ChatType.Hint);
                return;
            }

            ItemInfo itemInfo = Envir.GetItemInfo(Settings.HeroSealItemName);
            if (itemInfo == null) return;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.None });
            }

            UserItem item = Envir.CreateFreshItem(itemInfo);
            item.AddedStats[Stat.Hero] = CurrentHero.Index;
            if (CanGainItem(item))
                GainItem(item);

            CurrentHero.SealCount++;
            Info.Heroes[CurrentHeroIndex] = null;
            CurrentHero = null;
        }

        public void DeleteHero()
        {
            if (CurrentHero == null) return;

            if (Hero != null)
            {
                DespawnHero();
                Info.HeroSpawned = false;
                Enqueue(new S.UpdateHeroSpawnState { State = HeroSpawnState.None });
            }

            Info.Heroes[CurrentHeroIndex] = null;
            CurrentHero = null;
            ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroReleasedFromService), ChatType.Hint);
        }

        private bool AddHero(HeroInfo hero)
        {
            int heroCount = Info.Heroes.Count(x => x != null);

            if (heroCount >= Info.MaximumHeroCount)
            {
                ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouCannotSummonMoreHeroes), ChatType.Hint);
                return false;
            }

            for (int i = 0; i < Info.Heroes.Length; i++)
            {
                if (Info.Heroes[i] != null) continue;

                Info.Heroes[i] = hero;
                if (!HasHero)
                {
                    CurrentHero = hero;
                    SummonHero();
                }
                else
                {
                    ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.HeroAddedToStorage), ChatType.Hint);
                    Enqueue(new S.NewHeroInfo { Info = hero.ClientInformation, StorageIndex = i - 1 });
                }

                return true;
            }

            return false;
        }

        public void ManageHeroes()
        {
            S.ManageHeroes p = new S.ManageHeroes() { MaximumCount = Info.MaximumHeroCount, CurrentHero = CurrentHero?.ClientInformation };

            if (!Connection.HeroStorageSent)
            {
                p.Heroes = new ClientHeroInformation[Info.Heroes.Length - 1];
                for (int i = 1; i < Info.Heroes.Length; i++)
                    p.Heroes[i - 1] = Info.Heroes[i]?.ClientInformation;
                Connection.HeroStorageSent = true;
            }

            Enqueue(p);
        }

        public void SendNPCGoods(List<UserItem> goods, float rate, PanelType panelType, bool hideAddedStats = false)
        {
            Enqueue(new S.NPCGoods { List = goods, Rate = rate, Type = panelType, HideAddedStats = hideAddedStats });
        }
    }
}
