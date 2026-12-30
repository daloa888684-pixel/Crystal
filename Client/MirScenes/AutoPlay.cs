using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using S = ServerPackets;
using C = ClientPackets;

namespace Client.MirScenes
{
    /// <summary>
    /// 内挂设置。按角色名分段保存在 Data\UserData\AutoPlay.ini。
    /// </summary>
    public class AutoPlayConfig
    {
        //保护
        public bool Protect = false;         //不挂机时也保护（挂机时保护总是生效）
        public bool HPPot = true;            //自动喝红
        public int HPPercent = 70;
        public bool MPPot = true;            //自动喝蓝
        public int MPPercent = 50;
        public int PotInterval = 1200;       //普通药间隔（毫秒）
        public bool SunPot = true;           //特效药（太阳水类，立即回血）
        public int SunHPPercent = 35;
        public int SunMPPercent = 15;
        public bool LowHPProtect = true;     //低血保护
        public int LowHPPercent = 20;
        public int LowHPAction = 1;          //0 不处理，1 随机传送，2 回城，3 小退（须本人选中）
        public bool NoPotionWarn = true;     //药用完提示
        public bool NoPotionGoHome = false;  //挂机时药用完回城
        public string HPPotName = string.Empty;   //指定红药名（留空自动选）
        public string MPPotName = string.Empty;   //指定蓝药名（留空自动选）

        //挂机
        public int Radius = 8;               //范围挂机半径（格），0 = 原地不动
        public int SearchRange = 10;         //找怪距离（格）
        public bool NoSteal = true;          //不抢别人的怪
        public bool Roam = true;             //附近没怪时在范围内走动找怪
        public int PickupWait = 2000;        //打死怪后等待拾取（毫秒），0 = 不等
        public bool WalkToItems = false;     //走过去捡东西（服务端关了全屏拾取时打开）
        public string IgnoreMonsters = string.Empty; //不打的怪，逗号分隔

        //技能
        public bool UseSkills = true;        //技能总开关
        public bool WarThrusting = true;     //刺杀剑术
        public bool WarHalfMoon = true;      //半月弯刀（身边 2 只以上才开）
        public bool WarFlaming = true;       //烈火剑法 / 双龙斩
        public bool WizMainSpell = true;     //法师主攻（雷电 > 灭天火 > 大火球 > 火球）
        public bool WizAoe = true;           //群怪放冰咆哮 / 爆裂火焰
        public int AoeCount = 3;             //几只怪以上放群攻
        public bool WizShield = true;        //魔法盾
        public bool TaoSoulFire = true;      //灵魂火符
        public bool TaoPoison = true;        //施毒术
        public bool TaoSummon = true;        //召唤（神兽 > 骷髅）
        public bool TaoHeal = true;          //治愈术
        public int TaoHealPercent = 60;
        public bool TaoBuffs = true;         //幽灵盾 / 神圣战甲术

        //弓箭手
        public bool ArcMainShot = true;      //主攻（直射箭 > 连珠箭）
        public bool ArcElemental = true;     //凝神 + 元素箭 / 元素护盾
        public bool ArcSpecialShot = true;   //毒箭 / 残废箭（每只怪上一次）
        public bool ArcNapalm = true;        //群怪放烈焰箭 / 延迟爆炸
        public bool ArcVampire = true;       //血低用吸血箭
        public int ArcVampirePercent = 50;
        public bool ArcSummon = true;        //召唤（蛇群 > 蟾蜍 > 吸血蜘蛛）
        public bool ArcBackStep = true;      //怪贴身时后跃步拉开

        //刺客
        public bool AssDoubleSlash = true;   //双刀术
        public bool AssHeavenly = true;      //迁移剑（主攻）
        public bool AssPoisonSword = true;   //猛毒剑气（每只怪上毒）
        public bool AssAoe = true;           //身边群怪放猫舌兰（月华乱舞）
        public bool AssFireBurst = false;    //烈风击（身边怪多时推开）
        public bool AssBuffs = true;         //体迅风 / 风身术
        public bool AssMoonLight = false;    //月影术（隐身靠近再出手）

        private InIReader _reader;
        private string _section;

        public void Load(string charName)
        {
            _section = string.IsNullOrEmpty(charName) ? "Default" : charName;
            _reader = new InIReader(Path.Combine(Settings.UserDataPath, "AutoPlay.ini"));
            InIReader r = _reader;
            string s = _section;

            Protect = r.ReadBoolean(s, "Protect", Protect);
            HPPot = r.ReadBoolean(s, "HPPot", HPPot);
            HPPercent = Clamp(r.ReadInt32(s, "HPPercent", HPPercent), 1, 99);
            MPPot = r.ReadBoolean(s, "MPPot", MPPot);
            MPPercent = Clamp(r.ReadInt32(s, "MPPercent", MPPercent), 1, 99);
            PotInterval = Clamp(r.ReadInt32(s, "PotInterval", PotInterval), 300, 10000);
            SunPot = r.ReadBoolean(s, "SunPot", SunPot);
            SunHPPercent = Clamp(r.ReadInt32(s, "SunHPPercent", SunHPPercent), 0, 99);
            SunMPPercent = Clamp(r.ReadInt32(s, "SunMPPercent", SunMPPercent), 0, 99);
            LowHPProtect = r.ReadBoolean(s, "LowHPProtect", LowHPProtect);
            LowHPPercent = Clamp(r.ReadInt32(s, "LowHPPercent", LowHPPercent), 1, 99);
            // 旧版本把值 3 截到回城，不能将旧配置异常值或上个角色的选择当成本人开启小退。
            int action = r.ReadInt32(s, "LowHPAction", 1);
            LowHPAction = action == 3 && r.ReadBoolean(s, "LowHPLogout", false, false)
                ? 3 : Clamp(action, 0, 2);
            NoPotionWarn = r.ReadBoolean(s, "NoPotionWarn", NoPotionWarn);
            NoPotionGoHome = r.ReadBoolean(s, "NoPotionGoHome", NoPotionGoHome);
            HPPotName = r.ReadString(s, "HPPotName", HPPotName) ?? string.Empty;
            MPPotName = r.ReadString(s, "MPPotName", MPPotName) ?? string.Empty;

            Radius = Clamp(r.ReadInt32(s, "Radius", Radius), 0, 30);
            SearchRange = Clamp(r.ReadInt32(s, "SearchRange", SearchRange), 2, 20);
            NoSteal = r.ReadBoolean(s, "NoSteal", NoSteal);
            Roam = r.ReadBoolean(s, "Roam", Roam);
            PickupWait = Clamp(r.ReadInt32(s, "PickupWait", PickupWait), 0, 10000);
            WalkToItems = r.ReadBoolean(s, "WalkToItems", WalkToItems);
            IgnoreMonsters = r.ReadString(s, "IgnoreMonsters", IgnoreMonsters) ?? string.Empty;

            UseSkills = r.ReadBoolean(s, "UseSkills", UseSkills);
            WarThrusting = r.ReadBoolean(s, "WarThrusting", WarThrusting);
            WarHalfMoon = r.ReadBoolean(s, "WarHalfMoon", WarHalfMoon);
            WarFlaming = r.ReadBoolean(s, "WarFlaming", WarFlaming);
            WizMainSpell = r.ReadBoolean(s, "WizMainSpell", WizMainSpell);
            WizAoe = r.ReadBoolean(s, "WizAoe", WizAoe);
            AoeCount = Clamp(r.ReadInt32(s, "AoeCount", AoeCount), 2, 10);
            WizShield = r.ReadBoolean(s, "WizShield", WizShield);
            TaoSoulFire = r.ReadBoolean(s, "TaoSoulFire", TaoSoulFire);
            TaoPoison = r.ReadBoolean(s, "TaoPoison", TaoPoison);
            TaoSummon = r.ReadBoolean(s, "TaoSummon", TaoSummon);
            TaoHeal = r.ReadBoolean(s, "TaoHeal", TaoHeal);
            TaoHealPercent = Clamp(r.ReadInt32(s, "TaoHealPercent", TaoHealPercent), 1, 99);
            TaoBuffs = r.ReadBoolean(s, "TaoBuffs", TaoBuffs);

            ArcMainShot = r.ReadBoolean(s, "ArcMainShot", ArcMainShot);
            ArcElemental = r.ReadBoolean(s, "ArcElemental", ArcElemental);
            ArcSpecialShot = r.ReadBoolean(s, "ArcSpecialShot", ArcSpecialShot);
            ArcNapalm = r.ReadBoolean(s, "ArcNapalm", ArcNapalm);
            ArcVampire = r.ReadBoolean(s, "ArcVampire", ArcVampire);
            ArcVampirePercent = Clamp(r.ReadInt32(s, "ArcVampirePercent", ArcVampirePercent), 1, 99);
            ArcSummon = r.ReadBoolean(s, "ArcSummon", ArcSummon);
            ArcBackStep = r.ReadBoolean(s, "ArcBackStep", ArcBackStep);

            AssDoubleSlash = r.ReadBoolean(s, "AssDoubleSlash", AssDoubleSlash);
            AssHeavenly = r.ReadBoolean(s, "AssHeavenly", AssHeavenly);
            AssPoisonSword = r.ReadBoolean(s, "AssPoisonSword", AssPoisonSword);
            AssAoe = r.ReadBoolean(s, "AssAoe", AssAoe);
            AssFireBurst = r.ReadBoolean(s, "AssFireBurst", AssFireBurst);
            AssBuffs = r.ReadBoolean(s, "AssBuffs", AssBuffs);
            AssMoonLight = r.ReadBoolean(s, "AssMoonLight", AssMoonLight);
        }

        public void Save()
        {
            if (_reader == null) return;
            InIReader r = _reader;
            string s = _section;

            r.Write(s, "Protect", Protect);
            r.Write(s, "HPPot", HPPot);
            r.Write(s, "HPPercent", HPPercent);
            r.Write(s, "MPPot", MPPot);
            r.Write(s, "MPPercent", MPPercent);
            r.Write(s, "PotInterval", PotInterval);
            r.Write(s, "SunPot", SunPot);
            r.Write(s, "SunHPPercent", SunHPPercent);
            r.Write(s, "SunMPPercent", SunMPPercent);
            r.Write(s, "LowHPProtect", LowHPProtect);
            r.Write(s, "LowHPPercent", LowHPPercent);
            r.Write(s, "LowHPAction", LowHPAction);
            r.Write(s, "LowHPLogout", LowHPAction == 3);
            r.Write(s, "NoPotionWarn", NoPotionWarn);
            r.Write(s, "NoPotionGoHome", NoPotionGoHome);
            r.Write(s, "HPPotName", HPPotName);
            r.Write(s, "MPPotName", MPPotName);

            r.Write(s, "Radius", Radius);
            r.Write(s, "SearchRange", SearchRange);
            r.Write(s, "NoSteal", NoSteal);
            r.Write(s, "Roam", Roam);
            r.Write(s, "PickupWait", PickupWait);
            r.Write(s, "WalkToItems", WalkToItems);
            r.Write(s, "IgnoreMonsters", IgnoreMonsters);

            r.Write(s, "UseSkills", UseSkills);
            r.Write(s, "WarThrusting", WarThrusting);
            r.Write(s, "WarHalfMoon", WarHalfMoon);
            r.Write(s, "WarFlaming", WarFlaming);
            r.Write(s, "WizMainSpell", WizMainSpell);
            r.Write(s, "WizAoe", WizAoe);
            r.Write(s, "AoeCount", AoeCount);
            r.Write(s, "WizShield", WizShield);
            r.Write(s, "TaoSoulFire", TaoSoulFire);
            r.Write(s, "TaoPoison", TaoPoison);
            r.Write(s, "TaoSummon", TaoSummon);
            r.Write(s, "TaoHeal", TaoHeal);
            r.Write(s, "TaoHealPercent", TaoHealPercent);
            r.Write(s, "TaoBuffs", TaoBuffs);

            r.Write(s, "ArcMainShot", ArcMainShot);
            r.Write(s, "ArcElemental", ArcElemental);
            r.Write(s, "ArcSpecialShot", ArcSpecialShot);
            r.Write(s, "ArcNapalm", ArcNapalm);
            r.Write(s, "ArcVampire", ArcVampire);
            r.Write(s, "ArcVampirePercent", ArcVampirePercent);
            r.Write(s, "ArcSummon", ArcSummon);
            r.Write(s, "ArcBackStep", ArcBackStep);

            r.Write(s, "AssDoubleSlash", AssDoubleSlash);
            r.Write(s, "AssHeavenly", AssHeavenly);
            r.Write(s, "AssPoisonSword", AssPoisonSword);
            r.Write(s, "AssAoe", AssAoe);
            r.Write(s, "AssFireBurst", AssFireBurst);
            r.Write(s, "AssBuffs", AssBuffs);
            r.Write(s, "AssMoonLight", AssMoonLight);
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    /// <summary>
    /// 内挂：自动喝药、低血保护、自动打怪和技能循环。
    /// 只用客户端正常的操作（走路、攻击、放技能、用物品），每帧在 MapControl.Process 里调用。
    /// </summary>
    public static class AutoPlay
    {
        public static readonly AutoPlayConfig Config = new AutoPlayConfig();

        //服务端规则（S.AutoPlayRules）
        public static bool ServerAllowAttack = true, ServerAllowPotion = true;
        public static S.AutoPlayPanelOptions Panel { get; private set; }
        private static string[] serverPotionPresets = [];
        public static int ServerMaxRadius = 15;
        public static string ServerMessage = string.Empty;

        public static bool Hunting { get; private set; }
        public static event Action StateChanged;

        private static string _loadedFor;
        private static Point _center;
        private static MapControl _huntMap;
        private static uint _targetID;
        private static long _targetSince, _targetLastProgress;
        private static byte _targetLastHP;
        private static long _pauseUntil, _waitPickupUntil, _nextMoveTime, _nextRoamTime, _nextPickupSend;
        private static long _nextHPPot, _nextMPPot, _nextSun, _nextEscape, _potLockUntil, _nextNoPotWarn;
        private static long _nextToggle, _nextFlaming, _nextBuffTry, _nextSummonTry, _nextHealTry;
        private static Point? _roamGoal;
        private static Point _lastLocation;
        private static long _stuckSince;

        private static readonly Dictionary<uint, long> _hitByMe = new Dictionary<uint, long>();
        private static readonly Dictionary<uint, long> _hitByOthers = new Dictionary<uint, long>();
        private static readonly Dictionary<uint, long> _blacklist = new Dictionary<uint, long>();
        private static readonly Dictionary<uint, long> _poisonTry = new Dictionary<uint, long>();
        private static readonly Dictionary<uint, long> _itemTry = new Dictionary<uint, long>();
        private static readonly Dictionary<long, long> _specialTry = new Dictionary<long, long>(); //弓箭手特殊箭 / 刺客上毒：怪 ID + 技能
        private static long _nextBackStep, _nextMoonLight;
        private static long _escapeUntil; //自己用了随机卷，等传送完成的消息

        //报给服务端的挂机状态（变了才发）
        private static bool _sentHunting, _sentProtect, _stateSent;
        private static Point _sentCenter;
        private static byte _sentRadius;
        private static HashSet<string> _ignoreSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string _ignoreSource;

        private const long TakenTime = 15000;

        private static UserObject User => GameScene.User;
        private static MapControl Map => GameScene.Scene?.MapControl;

        #region 外部调用

        public static void EnsureLoaded()
        {
            if (User == null) return;
            if (_loadedFor == User.Name) return;
            _loadedFor = User.Name;
            Config.Load(User.Name);
        }

        public static void SaveConfig()
        {
            if (!Panel.LockSettings) Config.Save();
        }

        public static void ReceiveRules(S.AutoPlayRules p)
        {
            Panel = p.Panel;
            ServerAllowAttack = p.AllowAttack;
            ServerAllowPotion = p.AllowPotion;
            serverPotionPresets = AutoPotionSelection.Presets(p.PotionPresets);
            ServerMaxRadius = p.MaxRadius;
            ServerMessage = p.Message ?? string.Empty;

            if (Hunting && !ServerAllowAttack)
                Stop(string.IsNullOrEmpty(ServerMessage) ? "本地图禁止挂机" : ServerMessage);

            _stateSent = false; //登录 / 换地图后重新报一次挂机状态
            StateChanged?.Invoke();
        }

        /// <summary>服务端校验不通过，强制停挂（S.AutoPlayStop）。</summary>
        public static void ServerStop(string reason)
        {
            if (string.IsNullOrEmpty(reason)) reason = "服务端要求停止挂机";
            if (Hunting) Stop(reason);
            else Chat(reason);
            _stateSent = false;
        }

        /// <summary>挂机状态（开没开、中心、半径、保护）变了就报给服务端，服务端据此校验。</summary>
        private static void SendState()
        {
            if (User == null) return;

            //手动操作暂停期间按「没在挂机」报，手动打怪走位不受挂机范围限制
            bool active = Hunting && _pauseUntil == 0;
            if (active && _center == Point.Empty) return; //随机传送后还没站稳

            bool protect = Config.Protect || Hunting;
            byte radius = (byte)EffectiveRadius;
            Point center = active ? _center : Point.Empty;

            if (_stateSent && _sentHunting == active && _sentProtect == protect && _sentCenter == center && _sentRadius == radius) return;

            _stateSent = true;
            _sentHunting = active;
            _sentProtect = protect;
            _sentCenter = center;
            _sentRadius = radius;
            Network.Enqueue(new C.AutoPlayState { Hunting = active, Protect = protect, Center = center, Radius = radius });
        }

        public static void Toggle()
        {
            if (Hunting) Stop("已停止挂机");
            else Start();
        }

        public static void Start()
        {
            if (GameScene.RefuseClosed(GameFeature.AutoPlay)) return;
            EnsureLoaded();
            if (User == null || Map == null) return;

            if (!ServerAllowAttack)
            {
                Chat(string.IsNullOrEmpty(ServerMessage) ? "本地图禁止挂机" : ServerMessage);
                return;
            }
            if (User.Dead)
            {
                Chat("人物死亡，不能挂机");
                return;
            }

            Hunting = true;
            _center = User.CurrentLocation;
            _escapeUntil = 0;
            _huntMap = Map;
            _targetID = 0;
            _roamGoal = null;
            _waitPickupUntil = 0;
            _pauseUntil = 0;
            MapControl.AutoRun = false;
            Map.AutoPath = false;

            int radius = EffectiveRadius;
            Chat(radius == 0 ? "开始原地挂机" : $"开始范围挂机，半径 {radius} 格");
            SendState();
            StateChanged?.Invoke();
        }

        public static void Stop(string reason)
        {
            if (!Hunting) return;
            Hunting = false;
            _targetID = 0;
            if (User != null) User.NextMagic = null;
            if (!string.IsNullOrEmpty(reason)) Chat(reason);
            SendState();
            StateChanged?.Invoke();
        }

        /// <summary>小退、断线：不说话也不发包，只把上一个角色的状态清掉。</summary>
        public static void Leave()
        {
            Hunting = _stateSent = false;
            _center = Point.Empty;
            _huntMap = null;
            _targetID = 0;
            _roamGoal = null;
            _escapeUntil = _pauseUntil = _waitPickupUntil = 0;
            _hitByMe.Clear();
            _hitByOthers.Clear();
            _blacklist.Clear();
            _poisonTry.Clear();
            _itemTry.Clear();
            _specialTry.Clear();
        }

        /// <summary>MapChanged：换图、被传走都会来。只有自己用随机卷、还在同一张图时接着挂。</summary>
        public static void OnMapChanged(bool sameMap, Point location)
        {
            if (!Hunting) return;
            if (sameMap && _center == Point.Empty && CMain.Time < _escapeUntil)
            {
                _center = location;
                _escapeUntil = 0;
                _targetID = 0;
                _roamGoal = null;
                return;
            }
            Stop(sameMap ? "位置突然变了，停止挂机" : "已换地图，停止挂机");
        }

        /// <summary>ObjectStruck：记录怪被谁打，用来判断是不是别人的怪。</summary>
        public static void OnStruck(uint objectID, uint attackerID)
        {
            if (User == null || attackerID == 0) return;

            if (IsMine(attackerID))
            {
                _hitByMe[objectID] = CMain.Time;
                return;
            }

            if (MapControl.Objects.TryGetValue(attackerID, out MapObject attacker))
            {
                if (attacker is PlayerObject || (attacker is MonsterObject m && m.MasterObjectId != 0))
                    _hitByOthers[objectID] = CMain.Time;
            }
        }

        public static int EffectiveRadius => Math.Max(0, Math.Min(Config.Radius, ServerMaxRadius));

        #endregion

        #region 主循环

        public static void Process()
        {
            if (User == null || Map == null || GameScene.Observing) return;
            EnsureLoaded();

            if (User.Dead)
            {
                if (Hunting) Stop("人物死亡，已停止挂机");
                return;
            }

            if ((Config.Protect || Hunting) && ServerAllowPotion)
                ProcessProtect();

            SendState();

            if (!Hunting) return;

            if (Map != _huntMap)
            {
                Stop("已换地图，停止挂机");
                return;
            }

            if (User.RidingMount)
            {
                Stop("骑马状态不能挂机");
                return;
            }

            //手动操作时让出控制，3 秒后以新位置继续
            if (MapControl.MapButtons != MouseButtons.None && MirControl.MouseControl == Map)
            {
                _pauseUntil = CMain.Time + 3000;
                _targetID = 0;
                SendState(); //先告诉服务端暂停了，再让手动的攻击包发出去
                return;
            }
            if (CMain.Time < _pauseUntil) return;
            if (_pauseUntil != 0)
            {
                _pauseUntil = 0;
                _center = User.CurrentLocation;
                AdoptClickedTarget();
                SendState();
            }

            CleanUp();
            ProcessHunt();
        }

        private static void ProcessHunt()
        {
            if (_center == Point.Empty) return; //随机传送后等站稳再定新中心
            if (User.Poison.HasFlag(PoisonType.Paralysis) || User.Poison.HasFlag(PoisonType.Frozen) || User.Poison.HasFlag(PoisonType.LRParalysis)) return;
            if (User.NextMagic != null) return;

            //卡住检测（被围住、走不动）
            if (User.CurrentLocation != _lastLocation)
            {
                _lastLocation = User.CurrentLocation;
                _stuckSince = CMain.Time;
            }

            MapObject target = GetTarget();

            //打死怪后等拾取
            if (target == null && CMain.Time < _waitPickupUntil)
            {
                if (ItemNear(8))
                {
                    if (CMain.Time >= _nextPickupSend)
                    {
                        _nextPickupSend = CMain.Time + 2000;
                        if (CMain.Time > GameScene.PickUpTime)
                        {
                            GameScene.PickUpTime = CMain.Time + 200;
                            Network.Enqueue(new C.PickUp());
                        }
                    }
                    if (Config.WalkToItems) WalkToItem();
                    return;
                }
                _waitPickupUntil = 0;
            }

            if (Config.UseSkills && ProcessSelfSkills()) return;

            if (target == null)
            {
                target = FindTarget();
                if (target != null) SetTarget(target);
            }

            if (target == null)
            {
                if (Config.WalkToItems && WalkToItem()) return;
                ReturnOrRoam();
                return;
            }

            AttackTarget(target);
        }

        #endregion

        #region 保护

        internal static int AllowedEscape(int action, S.PickupPanelOptions panel, long remainingLogDelay)
        {
            return action switch
            {
                1 or 2 when panel?.DisableScroll != true => action,
                3 when panel?.DisableLogout != true && remainingLogDelay <= 0 => action,
                _ => 0
            };
        }

        private static void ProcessProtect()
        {
            if (CMain.Time < _potLockUntil || CMain.Time < GameScene.UseItemTime) return;

            int maxHP = Math.Max(1, User.Stats[Stat.HP]);
            int maxMP = Math.Max(1, User.Stats[Stat.MP]);
            long hp = (long)User.HP * 100 / maxHP;
            long mp = (long)User.MP * 100 / maxMP;
            int action = AllowedEscape(Config.LowHPAction, GameScene.Scene.DisplayOptions.Pickup, GameScene.LogTime - CMain.Time);
            if (Config.LowHPProtect && action > 0 && hp <= Config.LowHPPercent && CMain.Time >= _nextEscape)
            {
                _nextEscape = CMain.Time + 3000;
                if (action == 3)
                {
                    if (Hunting) Stop("低血保护，已申请小退");
                    Network.Enqueue(new C.LogOut());
                    return;
                }
                bool town = action == 2;
                UserItem scroll = town ? (FindScroll(1) ?? FindScroll(0)) : FindScroll(2);
                if (scroll != null)
                {
                    UseItem(scroll);
                    Chat(town ? "血量过低，使用回城" : "血量过低，使用随机传送");
                    if (town) Stop("已回城，停止挂机");
                    else
                    {
                        _center = Point.Empty; //传送完成的消息到了，再以新位置为中心
                        _escapeUntil = CMain.Time + 5000;
                    }
                    return;
                }
                Warn(town ? "血量过低，但背包里没有回城卷" : "血量过低，但背包里没有随机传送卷");
            }

            //一直没等到（卷轴没用成），就在原地接着挂
            if (_center == Point.Empty && Hunting && CMain.Time >= _escapeUntil && User.CurrentAction == MirAction.Standing)
                _center = User.CurrentLocation;

            //特效药（立即回）
            if (Config.SunPot && CMain.Time >= _nextSun)
            {
                if (Config.SunHPPercent > 0 && hp <= Config.SunHPPercent)
                {
                    UserItem sun = FindPotion(Stat.HP, 1, string.Empty);
                    if (sun != null) { UseItem(sun); _nextSun = CMain.Time + 800; return; }
                }
                if (Config.SunMPPercent > 0 && mp <= Config.SunMPPercent)
                {
                    UserItem sun = FindPotion(Stat.MP, 1, string.Empty);
                    if (sun != null) { UseItem(sun); _nextSun = CMain.Time + 800; return; }
                }
            }

            if (Config.HPPot && hp <= Config.HPPercent && CMain.Time >= _nextHPPot)
            {
                UserItem pot = FindPotion(Stat.HP, 0, Config.HPPotName);
                if (pot != null)
                {
                    UseItem(pot);
                    _nextHPPot = CMain.Time + Config.PotInterval;
                    return;
                }
                _nextHPPot = CMain.Time + 2000;
                OutOfPotion("红药");
            }

            if (Config.MPPot && mp <= Config.MPPercent && CMain.Time >= _nextMPPot)
            {
                UserItem pot = FindPotion(Stat.MP, 0, Config.MPPotName);
                if (pot != null)
                {
                    UseItem(pot);
                    _nextMPPot = CMain.Time + Config.PotInterval;
                    return;
                }
                _nextMPPot = CMain.Time + 2000;
                OutOfPotion("蓝药");
            }
        }

        private static void OutOfPotion(string what)
        {
            if (Config.NoPotionWarn) Warn($"{what}用完了");

            if (Hunting && Config.NoPotionGoHome && GameScene.Scene.DisplayOptions.Pickup?.DisableScroll != true)
            {
                UserItem scroll = FindScroll(1) ?? FindScroll(0);
                if (scroll != null)
                {
                    UseItem(scroll);
                    Stop($"{what}用完，已回城，停止挂机");
                }
                else Stop($"{what}用完，背包里没有回城卷，停止挂机");
            }
        }

        private static void Warn(string text)
        {
            if (CMain.Time < _nextNoPotWarn) return;
            _nextNoPotWarn = CMain.Time + 30000;
            Chat(text);
            GameScene.Scene.OutputMessage(text);
        }

        /// <summary>shape 0 = 普通药（慢慢回），1 = 特效药（太阳水类，立即回）</summary>
        private static UserItem FindPotion(Stat stat, int shape, string name) =>
            AutoPotionSelection.Find(User.Inventory, stat, shape, User.Level, name, serverPotionPresets);

        /// <summary>卷轴：0 地牢逃脱，1 回城，2 随机</summary>
        private static UserItem FindScroll(int shape)
        {
            for (int i = 0; i < User.Inventory.Length; i++)
            {
                UserItem item = User.Inventory[i];
                if (item?.Info == null || item.Info.Type != ItemType.Scroll || item.Info.Shape != shape) continue;
                return item;
            }
            return null;
        }

        private static void UseItem(UserItem item)
        {
            Network.Enqueue(new C.AutoPlayUseItem { UniqueID = item.UniqueID }); //服务端按禁药地图校验
            GameScene.UseItemTime = CMain.Time + 100;
            _potLockUntil = CMain.Time + 300;
        }

        #endregion

        #region 找怪

        private static MapObject GetTarget()
        {
            if (_targetID == 0) return null;

            if (!MapControl.Objects.TryGetValue(_targetID, out MapObject ob) || ob.Dead)
            {
                //目标死了：开始等拾取
                if (Config.PickupWait > 0) _waitPickupUntil = CMain.Time + Config.PickupWait;
                _nextPickupSend = 0;
                _targetID = 0;
                return null;
            }

            if (!IsValidTarget(ob, false))
            {
                _targetID = 0;
                return null;
            }

            //打不动 / 走不过去：30 秒没掉血就换一只
            if (ob.PercentHealth < _targetLastHP)
            {
                _targetLastHP = ob.PercentHealth;
                _targetLastProgress = CMain.Time;
            }
            if (CMain.Time - _targetLastProgress > 30000 || (CMain.Time - _stuckSince > 8000 && Distance(User.CurrentLocation, ob.CurrentLocation) > 1 && CMain.Time - _targetSince > 8000))
            {
                _blacklist[ob.ObjectID] = CMain.Time + 60000;
                _targetID = 0;
                return null;
            }

            return ob;
        }

        private static void SetTarget(MapObject ob)
        {
            _targetID = ob.ObjectID;
            _targetSince = CMain.Time;
            _targetLastProgress = CMain.Time;
            _targetLastHP = ob.PercentHealth;
            _stuckSince = CMain.Time;
            _roamGoal = null;
        }

        private static void AdoptClickedTarget()
        {
            MapObject ob = MapObject.TargetObject;
            if (ob != null && IsValidTarget(ob, false)) SetTarget(ob);
        }

        private static MapObject FindTarget()
        {
            MapObject best = null;
            int bestScore = int.MaxValue;
            int radius = EffectiveRadius;

            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                MapObject ob = MapControl.ObjectsList[i];
                if (!IsValidTarget(ob, true)) continue;

                int dist = Distance(User.CurrentLocation, ob.CurrentLocation);
                if (dist > Config.SearchRange) continue;

                if (radius == 0)
                {
                    //原地挂机：只打够得着的
                    if (dist > ReachDistance()) continue;
                }
                else if (Distance(_center, ob.CurrentLocation) > radius) continue;

                //优先打正在打我的怪（被我打过的），再按距离
                int score = dist * 10;
                if (_hitByMe.ContainsKey(ob.ObjectID)) score -= 50;

                if (score < bestScore)
                {
                    bestScore = score;
                    best = ob;
                }
            }

            return best;
        }

        private static bool IsValidTarget(MapObject ob, bool searching)
        {
            if (ob == null || ob.Dead || ob.Race != ObjectType.Monster) return false;
            if (ob is not MonsterObject m) return false;
            if (m.MasterObjectId != 0) return false;             //宠物
            if (m.Name.EndsWith(")")) return false;              //宠物名带 (主人)
            switch (m.AI)
            {
                case 6: case 57: case 58:                         //卫兵、弓箭手
                case 64:                                          //灵物
                case 68: case 70:
                case 80: case 81: case 82:                        //攻城弓箭手、城门、城墙
                    return false;
            }

            if (_blacklist.TryGetValue(ob.ObjectID, out long until) && CMain.Time < until) return false;

            if (IsIgnored(m.Name)) return false;

            if (Config.NoSteal && IsTaken(ob.ObjectID)) return false;

            return true;
        }

        private static bool IsIgnored(string name)
        {
            if (string.IsNullOrWhiteSpace(Config.IgnoreMonsters)) return false;
            if (_ignoreSource != Config.IgnoreMonsters)
            {
                _ignoreSource = Config.IgnoreMonsters;
                _ignoreSet = new HashSet<string>(Config.IgnoreMonsters.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
            }
            return _ignoreSet.Contains(name);
        }

        /// <summary>15 秒内被别人打过、而我没打过的怪，算别人的。</summary>
        private static bool IsTaken(uint id)
        {
            if (!_hitByOthers.TryGetValue(id, out long other) || CMain.Time - other > TakenTime) return false;
            if (_hitByMe.TryGetValue(id, out long mine) && CMain.Time - mine <= TakenTime) return false;
            return true;
        }

        private static bool IsMine(uint id)
        {
            if (User == null) return false;
            if (id == User.ObjectID) return true;
            if (MapObject.HeroObject != null && id == MapObject.HeroObject.ObjectID) return true;
            if (MapControl.Objects.TryGetValue(id, out MapObject ob) && ob is MonsterObject m)
                return m.MasterObjectId == User.ObjectID || (MapObject.HeroObject != null && m.MasterObjectId == MapObject.HeroObject.ObjectID);
            return false;
        }

        private static void CleanUp()
        {
            if (_hitByOthers.Count + _hitByMe.Count + _blacklist.Count + _poisonTry.Count + _itemTry.Count + _specialTry.Count < 200) return;
            foreach (long key in _specialTry.Where(x => CMain.Time - x.Value > 30000).Select(x => x.Key).ToList())
                _specialTry.Remove(key);
            Prune(_hitByOthers, TakenTime);
            Prune(_hitByMe, TakenTime);
            Prune(_poisonTry, 30000);
            Prune(_itemTry, 30000);
            foreach (uint key in _blacklist.Where(x => x.Value < CMain.Time).Select(x => x.Key).ToList())
                _blacklist.Remove(key);
        }

        private static void Prune(Dictionary<uint, long> dict, long age)
        {
            foreach (uint key in dict.Where(x => CMain.Time - x.Value > age).Select(x => x.Key).ToList())
                dict.Remove(key);
        }

        #endregion

        #region 打怪

        private static int ReachDistance()
        {
            ClientMagic spell = PickAttackSpell(null);
            if (spell != null) return SpellRange(spell);
            if (User.Class == MirClass.Archer && User.HasClassWeapon) return Globals.MaxAttackRange;
            return 1;
        }

        /// <summary>技能实际能打多远。近身的刺客技能按格数写死，弓箭手的箭按弓的射程。</summary>
        private static int SpellRange(ClientMagic spell)
        {
            switch (spell.Spell)
            {
                case Spell.HeavenlySword:
                    return 2;
                case Spell.PoisonSword:
                case Spell.CrescentSlash:
                case Spell.FireBurst:
                    return 1;
                case Spell.StraightShot:
                case Spell.DoubleShot:
                case Spell.ElementalShot:
                case Spell.DelayedExplosion:
                case Spell.BindingShot:
                case Spell.VampireShot:
                case Spell.PoisonShot:
                case Spell.CrippleShot:
                case Spell.NapalmShot:
                case Spell.SummonVampire:
                case Spell.SummonToad:
                case Spell.SummonSnakes:
                    return spell.Range == 0 ? Globals.MaxAttackRange : Math.Min((int)spell.Range, Globals.MaxAttackRange);
            }
            return spell.Range == 0 ? 9 : spell.Range;
        }

        private static void AttackTarget(MapObject target)
        {
            int dist = Distance(User.CurrentLocation, target.CurrentLocation);
            if (dist <= 1 || dist <= ReachDistance()) _hitByMe[target.ObjectID] = CMain.Time; //自己在打的怪，不算抢

            //弓箭手：怪贴身时后跃步拉开、没宠物时召唤
            if (Config.UseSkills && User.Class == MirClass.Archer && ArcherExtras(target, dist)) return;

            //刺客：双刀术开关
            if (Config.UseSkills && User.Class == MirClass.Assassin) AssassinToggles();

            //法师 / 道士 / 弓箭手 / 刺客：放技能
            ClientMagic spell = Config.UseSkills ? PickAttackSpell(target) : null;
            if (spell != null)
            {
                int range = SpellRange(spell);
                if (dist <= range)
                {
                    MapObject.TargetObjectID = 0;
                    Cast(spell, target, target.CurrentLocation);
                    return;
                }
                //近身技能够不着时先普通靠近（刺客迁移剑 2 格），远程技能走到射程内
                MoveToward(target.CurrentLocation, range);
                return;
            }

            if (Config.UseSkills && Config.TaoSoulFire && User.Class == MirClass.Taoist && Known(Spell.SoulFireBall) != null &&
                !ClientRules.HasCharm(User.Equipment, Spell.SoulFireBall)) Warn("身上没有护身符了，先近身打");

            if (dist > 1 && CoolingSpell() is ClientMagic waiting) //已经贴着的照常挥一下
            {
                MapObject.TargetObjectID = 0;
                if (dist > SpellRange(waiting)) MoveToward(target.CurrentLocation, SpellRange(waiting));
                return;
            }

            //弓箭手普攻：选中目标后由 CheckInput 自动远程攻击
            if (User.Class == MirClass.Archer && User.HasClassWeapon)
            {
                if (dist <= Globals.MaxAttackRange)
                {
                    MapObject.TargetObjectID = target.ObjectID;
                    return;
                }
                MapObject.TargetObjectID = 0;
                MoveToward(target.CurrentLocation, Globals.MaxAttackRange);
                return;
            }

            //近身：选中目标后由 CheckInput 自动砍（攻杀、烈火也要有选中目标）
            if (dist <= 1)
            {
                MapObject.TargetObjectID = target.ObjectID;
                if (Config.UseSkills && User.Class == MirClass.Warrior) WarriorToggles(target);
                return;
            }

            MapObject.TargetObjectID = 0; //避免 CheckInput 直线走，由下面寻路
            if (Config.UseSkills && User.Class == MirClass.Warrior) WarriorToggles(target);
            MoveToward(target.CurrentLocation, 1);
        }

        private static void WarriorToggles(MapObject target)
        {
            if (CMain.Time < _nextToggle) return;

            if (Config.WarThrusting && !User.Thrusting && User.GetMagic(Spell.Thrusting) != null)
            {
                SetToggle(Spell.Thrusting, true);
                return;
            }

            int around = CountMonsters(User.CurrentLocation, 1);

            if (User.GetMagic(Spell.HalfMoon) != null)
            {
                bool want = Config.WarHalfMoon && around >= 2;
                if (want != User.HalfMoon)
                {
                    SetToggle(Spell.HalfMoon, want);
                    return;
                }
            }

            if (User.GetMagic(Spell.CrossHalfMoon) != null)
            {
                bool want = Config.WarHalfMoon && around >= 3;
                if (want != User.CrossHalfMoon)
                {
                    SetToggle(Spell.CrossHalfMoon, want);
                    return;
                }
            }

            //烈火 / 双龙斩：冷却好了就点
            if (Config.WarFlaming && CMain.Time >= _nextFlaming && Distance(User.CurrentLocation, target.CurrentLocation) <= 1)
            {
                ClientMagic flaming = User.GetMagic(Spell.FlamingSword);
                if (flaming != null && !User.FlamingSword && Ready(flaming))
                {
                    Network.Enqueue(new C.SpellToggle { Spell = Spell.FlamingSword, CanUse = true });
                    _nextFlaming = CMain.Time + Math.Max(2000, flaming.Delay);
                    _nextToggle = CMain.Time + 500;
                    return;
                }

                ClientMagic twin = User.GetMagic(Spell.TwinDrakeBlade);
                if (twin != null && !User.TwinDrakeBlade && Ready(twin))
                {
                    User.TwinDrakeBlade = true;
                    Network.Enqueue(new C.SpellToggle { Spell = Spell.TwinDrakeBlade, CanUse = true });
                    _nextFlaming = CMain.Time + Math.Max(2000, twin.Delay);
                    _nextToggle = CMain.Time + 500;
                }
            }
        }

        private static void AssassinToggles()
        {
            if (CMain.Time < _nextToggle) return;
            if (User.GetMagic(Spell.DoubleSlash) == null) return;
            if (Config.AssDoubleSlash != User.DoubleSlash)
                SetToggle(Spell.DoubleSlash, Config.AssDoubleSlash);
        }

        /// <summary>弓箭手：后跃步、召唤。返回 true 表示这一帧已经出手。</summary>
        private static bool ArcherExtras(MapObject target, int dist)
        {
            if (!User.HasClassWeapon || CMain.Time < GameScene.SpellTime) return false;

            //怪贴身：往反方向跳开再射
            if (Config.ArcBackStep && dist <= 1 && CMain.Time >= _nextBackStep)
            {
                ClientMagic back = Usable(Spell.BackStep);
                if (back != null)
                {
                    _nextBackStep = CMain.Time + 3000;
                    //后跃步往人物面朝的反方向跳，所以面朝怪放
                    Cast(back, null, User.CurrentLocation, Functions.DirectionFromPoint(User.CurrentLocation, target.CurrentLocation));
                    return true;
                }
            }

            //召唤：放在怪身上，宠物有时间限制，没宠物了就再放
            if (Config.ArcSummon && CMain.Time >= _nextSummonTry && CountMyPets() == 0)
            {
                ClientMagic summon = Usable(Spell.SummonSnakes) ?? Usable(Spell.SummonToad) ?? Usable(Spell.SummonVampire);
                if (summon != null && dist <= SpellRange(summon))
                {
                    _nextSummonTry = CMain.Time + 8000;
                    MapObject.TargetObjectID = 0;
                    Cast(summon, target, target.CurrentLocation);
                    return true;
                }
            }

            return false;
        }

        private static bool TryOnce(MapObject target, Spell spell, long retry)
        {
            long key = ((long)target.ObjectID << 8) | (byte)spell;
            if (_specialTry.TryGetValue(key, out long last) && CMain.Time - last < retry) return false;
            return true;
        }

        private static void MarkTry(MapObject target, Spell spell)
        {
            _specialTry[((long)target.ObjectID << 8) | (byte)spell] = CMain.Time;
        }

        private static void SetToggle(Spell spell, bool on)
        {
            switch (spell)
            {
                case Spell.Thrusting: User.Thrusting = on; break;
                case Spell.HalfMoon: User.HalfMoon = on; break;
                case Spell.CrossHalfMoon: User.CrossHalfMoon = on; break;
                case Spell.DoubleSlash: User.DoubleSlash = on; break;
            }
            Network.Enqueue(new C.SpellToggle { Spell = spell, CanUse = on });
            _nextToggle = CMain.Time + 1000;
        }

        /// <summary>法师、道士的主攻技能。target 为空时只看学了什么（算够得着的距离）。</summary>
        private static ClientMagic PickAttackSpell(MapObject target)
        {
            if (!Config.UseSkills) return null;

            switch (User.Class)
            {
                case MirClass.Wizard:
                    if (target != null && Config.WizAoe && CountMonsters(target.CurrentLocation, 1) >= Config.AoeCount)
                    {
                        ClientMagic aoe = Usable(Spell.IceStorm) ?? Usable(Spell.FireBang);
                        if (aoe != null) return aoe;
                    }
                    if (!Config.WizMainSpell) return null;
                    return Usable(Spell.ThunderBolt) ?? Usable(Spell.FlameDisruptor) ?? Usable(Spell.GreatFireBall) ?? Usable(Spell.FireBall) ??
                           (target == null ? CoolingSpell() : null);

                case MirClass.Taoist:
                    if (target != null && Config.TaoPoison)
                    {
                        ClientMagic poison = Usable(Spell.Poisoning);
                        if (poison != null && !target.Poison.HasFlag(PoisonType.Green) &&
                            (!_poisonTry.TryGetValue(target.ObjectID, out long last) || CMain.Time - last > 8000))
                            return poison;
                    }
                    if (!Config.TaoSoulFire) return null;
                    return Usable(Spell.SoulFireBall) ?? (target == null ? Affordable(Spell.SoulFireBall) : null);

                case MirClass.Archer:
                    return PickArcherSpell(target);

                case MirClass.Assassin:
                    return PickAssassinSpell(target);
            }

            return null;
        }

        /// <summary>弓箭手：元素箭 > 群怪烈焰箭 > 血低吸血箭 > 毒箭 / 残废箭 > 直射箭 / 连珠箭。都没有时用弓普攻。</summary>
        private static ClientMagic PickArcherSpell(MapObject target)
        {
            if (!User.HasClassWeapon) return null;

            if (target == null)
            {
                //只算够得着的距离
                if (Config.ArcMainShot) return Known(Spell.StraightShot) ?? Known(Spell.DoubleShot);
                return null;
            }

            if (Config.ArcElemental && User.HasElements)
            {
                ClientMagic elemental = Usable(Spell.ElementalShot);
                if (elemental != null) return elemental;
            }

            if (Config.ArcNapalm && CountMonsters(target.CurrentLocation, 1) >= Config.AoeCount)
            {
                ClientMagic aoe = Usable(Spell.NapalmShot);
                if (aoe == null && !target.Poison.HasFlag(PoisonType.DelayedExplosion)) aoe = Usable(Spell.DelayedExplosion);
                if (aoe != null) return aoe;
            }

            if (Config.ArcVampire && User.HP * 100 / Math.Max(1, (int)User.Stats[Stat.HP]) <= Config.ArcVampirePercent)
            {
                ClientMagic vampire = Usable(Spell.VampireShot);
                if (vampire != null) return vampire;
            }

            if (Config.ArcSpecialShot)
            {
                ClientMagic poison = Usable(Spell.PoisonShot);
                if (poison != null && !target.Poison.HasFlag(PoisonType.Green) && TryOnce(target, Spell.PoisonShot, 8000))
                {
                    return poison;
                }
                ClientMagic cripple = Usable(Spell.CrippleShot);
                if (cripple != null && !target.Poison.HasFlag(PoisonType.Slow) && TryOnce(target, Spell.CrippleShot, 8000))
                {
                    return cripple;
                }
            }

            if (Config.ArcMainShot)
                return Usable(Spell.StraightShot) ?? Usable(Spell.DoubleShot);

            return null;
        }

        /// <summary>刺客：身边群怪放猫舌兰 / 烈风击 > 猛毒剑气上毒 > 迁移剑。都没有时普通砍（双刀术开着会自动双刀）。</summary>
        private static ClientMagic PickAssassinSpell(MapObject target)
        {
            if (target == null)
                return Config.AssHeavenly ? Known(Spell.HeavenlySword) : null;

            int around = CountMonsters(User.CurrentLocation, 1);

            if (Config.AssAoe && around >= Config.AoeCount)
            {
                ClientMagic crescent = Usable(Spell.CrescentSlash);
                if (crescent != null) return crescent;
            }

            if (Config.AssFireBurst && around >= Config.AoeCount)
            {
                ClientMagic burst = Usable(Spell.FireBurst);
                if (burst != null) return burst;
            }

            if (Config.AssPoisonSword)
            {
                ClientMagic poison = Usable(Spell.PoisonSword);
                if (poison != null && !target.Poison.HasFlag(PoisonType.Green) && TryOnce(target, Spell.PoisonSword, 8000) &&
                    Distance(User.CurrentLocation, target.CurrentLocation) <= 1)
                {
                    return poison;
                }
            }

            if (Config.AssHeavenly)
                return Usable(Spell.HeavenlySword);

            return null;
        }

        /// <summary>不需要目标的技能：魔法盾、召唤、治愈、幽灵盾、神圣战甲。返回 true 表示这一帧已经放了。</summary>
        /// <summary>自己身上有没有这个状态。User.Buffs 里只有别人看得见的那几种，盾和甲不在里面，要看状态栏。</summary>
        private static bool HasBuff(BuffType type) => ClientRules.HasBuff(GameScene.Scene.BuffsDialog.Buffs, type, CMain.Time);

        private static bool ProcessSelfSkills()
        {
            if (CMain.Time < GameScene.SpellTime) return false;

            switch (User.Class)
            {
                case MirClass.Wizard:
                    if (Config.WizShield && CMain.Time >= _nextBuffTry && !HasBuff(BuffType.MagicShield))
                    {
                        ClientMagic shield = Usable(Spell.MagicShield);
                        if (shield != null)
                        {
                            _nextBuffTry = CMain.Time + 3000;
                            Cast(shield, null, User.CurrentLocation);
                            return true;
                        }
                    }
                    break;

                case MirClass.Taoist:
                    int hp = User.HP * 100 / Math.Max(1, (int)User.Stats[Stat.HP]);
                    if (Config.TaoHeal && hp <= Config.TaoHealPercent && CMain.Time >= _nextHealTry)
                    {
                        ClientMagic heal = Usable(Spell.Healing);
                        if (heal != null)
                        {
                            _nextHealTry = CMain.Time + 2500;
                            Cast(heal, User, User.CurrentLocation);
                            return true;
                        }
                    }

                    if (Config.TaoSummon && CMain.Time >= _nextSummonTry && CountMyPets() == 0)
                    {
                        ClientMagic summon = Usable(Spell.SummonShinsu) ?? Usable(Spell.SummonSkeleton);
                        if (summon != null)
                        {
                            _nextSummonTry = CMain.Time + 10000;
                            Cast(summon, null, User.CurrentLocation);
                            return true;
                        }
                    }

                    if (Config.TaoBuffs && CMain.Time >= _nextBuffTry)
                    {
                        if (!HasBuff(BuffType.SoulShield) && Usable(Spell.SoulShield) is ClientMagic soul)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(soul, null, User.CurrentLocation);
                            return true;
                        }
                        if (!HasBuff(BuffType.BlessedArmour) && Usable(Spell.BlessedArmour) is ClientMagic armour)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(armour, null, User.CurrentLocation);
                            return true;
                        }
                    }
                    break;

                case MirClass.Archer:
                    if (Config.ArcElemental && User.HasClassWeapon && CMain.Time >= _nextBuffTry)
                    {
                        //有元素球时开元素护盾，没有时凝神攒元素
                        if (User.HasElements && !User.ElementalBarrier && Usable(Spell.ElementalBarrier) is ClientMagic barrier)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(barrier, null, User.CurrentLocation);
                            return true;
                        }
                        if (!User.HasElements && !User.Concentrating && !HasBuff(BuffType.Concentration) && Usable(Spell.Concentration) is ClientMagic focus)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(focus, null, User.CurrentLocation);
                            return true;
                        }
                    }
                    break;

                case MirClass.Assassin:
                    if (Config.AssBuffs && CMain.Time >= _nextBuffTry)
                    {
                        if (!HasBuff(BuffType.Haste) && Usable(Spell.Haste) is ClientMagic haste)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(haste, null, User.CurrentLocation);
                            return true;
                        }
                        if (!HasBuff(BuffType.LightBody) && Usable(Spell.LightBody) is ClientMagic light)
                        {
                            _nextBuffTry = CMain.Time + 4000;
                            Cast(light, null, User.CurrentLocation);
                            return true;
                        }
                    }

                    //月影术：还没贴上怪时隐身，下一刀暴击
                    if (Config.AssMoonLight && CMain.Time >= _nextMoonLight && !HasBuff(BuffType.MoonLight) &&
                        (GetTargetObject() is not MapObject near || Distance(User.CurrentLocation, near.CurrentLocation) > 2))
                    {
                        ClientMagic moon = Usable(Spell.MoonLight);
                        if (moon != null)
                        {
                            _nextMoonLight = CMain.Time + 5000;
                            Cast(moon, null, User.CurrentLocation);
                            return true;
                        }
                    }
                    break;
            }

            return false;
        }

        private static MapObject GetTargetObject()
        {
            if (_targetID == 0) return null;
            return MapControl.Objects.TryGetValue(_targetID, out MapObject ob) && !ob.Dead ? ob : null;
        }

        private static void Cast(ClientMagic magic, MapObject target, Point location, MirDirection? direction = null)
        {
            if (CMain.Time < GameScene.SpellTime || User.QueuedAction != null) return;

            if (magic.Spell == Spell.Poisoning && target != null) _poisonTry[target.ObjectID] = CMain.Time;
            if (target != null && (magic.Spell == Spell.PoisonShot || magic.Spell == Spell.CrippleShot || magic.Spell == Spell.PoisonSword))
                MarkTry(target, magic.Spell);

            User.NextMagic = magic;
            User.NextMagicObject = target;
            User.NextMagicLocation = location;
            User.NextMagicDirection = direction ?? (target == null || target == User
                ? User.Direction
                : Functions.DirectionFromPoint(User.CurrentLocation, target.CurrentLocation));
            if (target != null && target != User && target.Race == ObjectType.Monster)
                MapObject.MagicObjectID = target.ObjectID;
        }

        private static ClientMagic Known(Spell spell)
        {
            return User.GetMagic(spell);
        }

        /// <summary>学了、冷却好了、蓝够。</summary>
        private static ClientMagic Usable(Spell spell)
        {
            ClientMagic magic = Affordable(spell);
            return magic != null && Ready(magic) ? magic : null;
        }

        /// <summary>学了、蓝够、要用的护身符或毒药戴着。不管冷却。</summary>
        private static ClientMagic Affordable(Spell spell)
        {
            ClientMagic magic = User.GetMagic(spell);
            if (magic == null || magic.Level * magic.LevelCost + magic.BaseCost > User.MP) return null;
            return ClientRules.HasCharm(User.Equipment, spell) ? magic : null;
        }

        /// <summary>法师、道士的远程主攻只是还没冷却好时，站在原地等，不要走过去贴着怪。</summary>
        private static ClientMagic CoolingSpell()
        {
            if (!Config.UseSkills) return null;
            return User.Class switch
            {
                MirClass.Wizard when Config.WizMainSpell => Affordable(Spell.ThunderBolt) ?? Affordable(Spell.FlameDisruptor) ?? Affordable(Spell.GreatFireBall) ?? Affordable(Spell.FireBall),
                MirClass.Taoist when Config.TaoSoulFire => Affordable(Spell.SoulFireBall),
                _ => null
            };
        }

        private static bool Ready(ClientMagic magic)
        {
            return CMain.Time > magic.CastTime + magic.Delay;
        }

        private static int CountMonsters(Point around, int range)
        {
            int count = 0;
            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                MapObject ob = MapControl.ObjectsList[i];
                if (ob.Race != ObjectType.Monster || ob.Dead) continue;
                if (ob is MonsterObject m && m.MasterObjectId != 0) continue;
                if (Distance(around, ob.CurrentLocation) <= range) count++;
            }
            return count;
        }

        private static int CountMyPets()
        {
            int count = 0;
            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                if (MapControl.ObjectsList[i] is MonsterObject m && !m.Dead && m.MasterObjectId == User.ObjectID) count++;
            }
            return count;
        }

        #endregion

        #region 走路

        private static bool CanAct()
        {
            if (User.QueuedAction != null || User.ActionFeed.Count > 0) return false;
            if (CMain.Time < MapControl.InputDelay || CMain.Time < _nextMoveTime) return false;
            return true;
        }

        private static void ReturnOrRoam()
        {
            int radius = EffectiveRadius;
            if (radius == 0 || !CanAct()) return;

            //先回到范围内
            if (Distance(User.CurrentLocation, _center) > radius)
            {
                MoveToward(_center, 0);
                return;
            }

            if (!Config.Roam) return;

            if (_roamGoal == null || User.CurrentLocation == _roamGoal.Value || CMain.Time > _nextRoamTime)
            {
                _nextRoamTime = CMain.Time + 8000;
                Random rnd = new Random();
                for (int i = 0; i < 10; i++)
                {
                    Point p = new Point(_center.X + rnd.Next(-radius, radius + 1), _center.Y + rnd.Next(-radius, radius + 1));
                    if (!Map.AutoPlayCellOpen(p)) continue;
                    _roamGoal = p;
                    break;
                }
            }

            if (_roamGoal != null) MoveToward(_roamGoal.Value, 0);
        }

        private static bool ItemNear(int range)
        {
            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                MapObject ob = MapControl.ObjectsList[i];
                if (ob.Race == ObjectType.Item && Distance(User.CurrentLocation, ob.CurrentLocation) <= range) return true;
            }
            return false;
        }

        private static bool WalkToItem()
        {
            MapObject best = null;
            int bestDist = int.MaxValue;
            int radius = EffectiveRadius;

            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                MapObject ob = MapControl.ObjectsList[i];
                if (ob.Race != ObjectType.Item) continue;
                if (_itemTry.TryGetValue(ob.ObjectID, out long since) && CMain.Time - since > 6000) continue; //捡不起来（别人的）就算了
                int dist = Distance(User.CurrentLocation, ob.CurrentLocation);
                if (dist > Config.SearchRange) continue;
                if (radius > 0 && Distance(_center, ob.CurrentLocation) > radius + 2) continue;
                if (dist < bestDist) { bestDist = dist; best = ob; }
            }

            if (best == null) return false;
            if (!_itemTry.ContainsKey(best.ObjectID)) _itemTry[best.ObjectID] = CMain.Time;

            if (best.CurrentLocation == User.CurrentLocation)
            {
                if (CMain.Time > GameScene.PickUpTime)
                {
                    GameScene.PickUpTime = CMain.Time + 500;
                    Network.Enqueue(new C.PickUp());
                }
                return true;
            }

            MoveToward(best.CurrentLocation, 0);
            return true;
        }

        /// <summary>走到离 goal 不超过 within 格的位置。原地挂机（半径 0）不走。</summary>
        private static void MoveToward(Point goal, int within)
        {
            if (EffectiveRadius == 0 && Hunting && goal != _center) return;
            if (!CanAct()) return;

            List<Point> path = FindPath(User.CurrentLocation, goal, within, 20);
            if (path == null || path.Count == 0)
            {
                //寻路失败，直线试一步
                MirDirection d = Functions.DirectionFromPoint(User.CurrentLocation, goal);
                if (!Map.AutoPlayStep(d, false))
                    _nextMoveTime = CMain.Time + 300;
                return;
            }

            MirDirection dir = Functions.DirectionFromPoint(User.CurrentLocation, path[0]);
            bool run = path.Count >= 2 && Functions.DirectionFromPoint(path[0], path[1]) == dir;
            if (!Map.AutoPlayStep(dir, run))
                _nextMoveTime = CMain.Time + 300;
        }

        /// <summary>在以起点为中心、半径 window 的方框里做广度优先寻路，返回不含起点的路径。</summary>
        private static List<Point> FindPath(Point start, Point goal, int within, int window)
        {
            if (Distance(start, goal) <= within) return null;

            int size = window * 2 + 1;
            int[] parent = new int[size * size];
            for (int i = 0; i < parent.Length; i++) parent[i] = -1;

            int Index(Point p) => (p.Y - start.Y + window) * size + (p.X - start.X + window);

            //先记下挡路的人和怪（只看窗口内），避免每格都遍历一遍
            HashSet<Point> blocked = new HashSet<Point>();
            for (int i = 0; i < MapControl.ObjectsList.Count; i++)
            {
                MapObject ob = MapControl.ObjectsList[i];
                if (!ob.Blocking || ob == User) continue;
                if (Math.Abs(ob.CurrentLocation.X - start.X) > window || Math.Abs(ob.CurrentLocation.Y - start.Y) > window) continue;
                blocked.Add(ob.CurrentLocation);
            }

            Queue<Point> open = new Queue<Point>();
            open.Enqueue(start);
            parent[Index(start)] = Index(start);

            Point found = Point.Empty;
            bool ok = false;

            while (open.Count > 0)
            {
                Point cur = open.Dequeue();
                if (cur != start && (Distance(cur, goal) <= within || (Distance(cur, goal) == 1 && blocked.Contains(goal))))
                {
                    found = cur;
                    ok = true;
                    break;
                }

                for (int d = 0; d < 8; d++)
                {
                    Point next = Functions.PointMove(cur, (MirDirection)d, 1);
                    if (Math.Abs(next.X - start.X) > window || Math.Abs(next.Y - start.Y) > window) continue;
                    int idx = Index(next);
                    if (parent[idx] != -1) continue;
                    if (!Map.AutoPlayCellOpen(next) || blocked.Contains(next)) continue;
                    parent[idx] = Index(cur);
                    open.Enqueue(next);
                }
            }

            if (!ok) return null;

            List<Point> path = new List<Point>();
            Point p = found;
            int startIdx = Index(start);
            while (Index(p) != startIdx)
            {
                path.Add(p);
                int pi = parent[Index(p)];
                p = new Point(pi % size - window + start.X, pi / size - window + start.Y);
            }
            path.Reverse();
            return path;
        }

        private static bool InMap(Point p)
        {
            return p.X >= 0 && p.Y >= 0 && p.X < Map.Width && p.Y < Map.Height;
        }

        private static int Distance(Point a, Point b)
        {
            return Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        #endregion

        private static void Chat(string text)
        {
            GameScene.Scene?.ChatDialog?.ReceiveChat(text == GameFeatures.ClosedNotice ? text : "[内挂] " + text, ChatType.Hint);
        }
    }
}
