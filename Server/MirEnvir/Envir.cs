using ClientPackets;
using Server.Library.MirDatabase;
using Server.Library.Utils;
using Server.MirDatabase;
using Server.WorldMerge;
using Server.MirNetwork;
using Server.MirObjects;
using Server.MirObjects.Monsters;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text.RegularExpressions;
using S = ServerPackets;

namespace Server.MirEnvir
{
    public class MobThread
    {
        public int Id = 0;
        public long LastRunTime = 0;
        public long StartTime = 0;
        public long EndTime = 0;
        public LinkedList<MapObject> ObjectsList = new LinkedList<MapObject>();
        public LinkedListNode<MapObject> _current = null;
        public volatile bool Stop = true;
        internal volatile bool Exited;
        private readonly ConcurrentQueue<(LinkedListNode<MapObject> Node, Exception Error)> retired = new();

        internal void Collect(Envir world)
        {
            while (retired.TryDequeue(out var item))
            {
                var failed = item.Node;
                // 撤场只由主线程做，且必须仍是出错时的那一次入场。
                var monster = failed.Value;
                if (failed.List == ObjectsList && monster.NodeThreaded == failed && monster.Node?.List == world.Objects)
                    world.RetireFaultedActor(monster, item.Error);
            }
        }

        public void ProcessNext(long time)
        {
            // 主线程可能已经撤走宠物或清图。LinkedListNode 的 Value 在脱链后仍然存在。
            var node = _current;
            if (node?.List != ObjectsList) node = ObjectsList.First;
            if (node == null)
            {
                _current = null;
                return;
            }

            var next = node.Next;
            if (next == null)
            {
                next = ObjectsList.First;
                LastRunTime = (LastRunTime + time - StartTime) / 2;
                StartTime = time;
            }

            var monster = node.Value;
            if (monster.Node != null && monster.NodeThreaded == node && monster.Master == null && time > monster.OperateTime)
            {
                try
                {
                    monster.Process();
                    if (node.List == ObjectsList && monster.NodeThreaded == node && monster.Node != null)
                    {
                        monster.SetOperateTime();
                        monster.ConsecutiveErrors = 0;
                    }
                }
                catch (ThreadInterruptedException) when (!Envir.Main.Running) { throw; }
                catch (Exception error)
                {
                    RuntimeGuard.Report("怪物调度", error, monster);
                    if (node.List == ObjectsList && monster.NodeThreaded == node && monster.Node != null &&
                        RuntimeGuard.RetryExceeded(monster, time))
                        retired.Enqueue((node, error));
                }
            }

            // 单节点时 next 指向自己。当前动作也可能同时撤走下一个节点。
            _current = next?.List == ObjectsList ? next : ObjectsList.First;
        }
    }
    public class RandomProvider
    {
        private static int seed = Environment.TickCount;
        private static readonly ThreadLocal<Random> RandomWrapper = new ThreadLocal<Random>(() => new Random(Interlocked.Increment(ref seed)));

        public static Random GetThreadRandom() =>
            RandomWrapper.Value;

        public int Next() =>
            RandomWrapper.Value.Next();
        public int Next(int maxValue) =>
            maxValue <= 0 ? 0 : RandomWrapper.Value.Next(maxValue);
        public int Next(int minValue, int maxValue) =>
            maxValue <= minValue ? minValue : RandomWrapper.Value.Next(minValue, maxValue);
    }

    public partial class Envir
    {
        public static Envir Main { get; } = new Envir();
        internal readonly DynamicNpcRoutes DynamicNpcRoutes = new();

        public static Envir Edit { get; } = new Envir();

        protected static MessageQueue MessageQueue => MessageQueue.Instance;

        public static object AccountLock = new object();
        public static object LoadLock = new object();

        public const int MinVersion = 60;
        public const int Version = 117;
        public const int CustomVersion = 2; // 1：物品强化等级。2：角色自定义货币余额。
        public static readonly string DatabasePath = Path.Combine(".", "Server.MirDB");
        public static readonly string AccountPath = Path.Combine(".", "Server.MirADB");
        public static readonly string BackUpPath = Path.Combine(".", "Back Up");
        public static readonly string AccountsBackUpPath = Path.Combine(".", "Back Up", "Accounts");
        public static readonly string DatabaseBackUpPath = Path.Combine(".", "Back Up", "Database");
        public static readonly string ArchivePath = Path.Combine(".", "Archive");
        public bool ResetGS = false;
        public bool GuildRefreshNeeded;

        private static readonly Regex AccountIDReg, PasswordReg, EMailReg, CharacterReg;

        public static int LoadVersion;
        public static int LoadCustomVersion;

        private readonly DateTime _startTime = DateTime.UtcNow;
        public readonly Stopwatch Stopwatch = Stopwatch.StartNew();

        public long Time { get; private set; }
        public RespawnTimer RespawnTick = new RespawnTimer();

        private static List<string> DisabledCharNames = new List<string>();
        private static List<string> LineMessages = new List<string>();

        public static ConcurrentDictionary<string, DateTime> IPBlocks = new ConcurrentDictionary<string, DateTime>();

        public static ConcurrentDictionary<string, MirConnectionLog> ConnectionLogs = new ConcurrentDictionary<string, MirConnectionLog>();

        public DateTime Now =>
            _startTime.AddMilliseconds(Time);

        private volatile bool _running;
        public bool Running { get => _running; private set => _running = value; }


        private static uint _objectID;
        public uint ObjectID => Interlocked.Increment(ref _objectID);

        public static int _playerCount;
        public int PlayerCount => Players.Count;

        public int[] OnlineRankingCount = new int[6];
        public int HeroCount => Heroes.Count;

        public RandomProvider Random = new RandomProvider();

        private volatile Thread _thread;
        private TcpListener _listener;
        private bool StatusPortEnabled = true;
        public List<MirStatusConnection> StatusConnections = new List<MirStatusConnection>();
        private TcpListener _StatusPort;
        private int _sessionID;
        public List<MirConnection> Connections = new List<MirConnection>();

        //Server DB
        public int MapIndex, ItemIndex, MonsterIndex, NPCIndex, QuestIndex, GameshopIndex, ConquestIndex, RespawnIndex, ScriptIndex;
        public List<MapInfo> MapInfoList = new List<MapInfo>();
        public List<ItemInfo> ItemInfoList = new List<ItemInfo>();
        public List<MonsterInfo> MonsterInfoList = new List<MonsterInfo>();
        public List<MagicInfo> MagicInfoList = new List<MagicInfo>();
        public List<NPCInfo> NPCInfoList = new List<NPCInfo>();
        public DragonInfo DragonInfo = new DragonInfo();
        public List<QuestInfo> QuestInfoList = new List<QuestInfo>();
        public List<GameShopItem> GameShopList = new List<GameShopItem>();
        public List<RecipeInfo> RecipeInfoList = new List<RecipeInfo>();
        public List<BuffInfo> BuffInfoList = new List<BuffInfo>();
        public List<ConquestInfo> ConquestInfoList = new List<ConquestInfo>();
        public List<GTMap> GTMapList = new List<GTMap>();

        //User DB
        public int NextAccountID, NextCharacterID, NextGuildID, NextHeroID;
        public ulong NextUserItemID, NextAuctionID, NextMailID, NextRecipeID;
        public List<AccountInfo> AccountList = new List<AccountInfo>();
        public List<CharacterInfo> CharacterList = new List<CharacterInfo>();
        public List<GuildInfo> GuildList = new List<GuildInfo>();
        public LinkedList<AuctionInfo> Auctions = new LinkedList<AuctionInfo>();
        public List<ConquestGuildInfo> ConquestList = new List<ConquestGuildInfo>();
        public Dictionary<int, int> GameshopLog = new Dictionary<int, int>();
        public List<HeroInfo> HeroList = new List<HeroInfo>();

        public int GuildCount; //This shouldn't be needed?? -> remove in the future

        //Live Info
        public List<Map> MapList = new List<Map>();
        public List<SafeZoneInfo> StartPoints = new List<SafeZoneInfo>();
        public List<ItemInfo> StartItems = new List<ItemInfo>();

        public List<PlayerObject> Players = new List<PlayerObject>();
        public List<SpellObject> Spells = new List<SpellObject>();
        public List<NPCObject> NPCs = new List<NPCObject>();
        public List<GuildObject> Guilds = new List<GuildObject>();
        public List<ConquestObject> Conquests = new List<ConquestObject>();
        public List<HeroObject> Heroes = new List<HeroObject>();

        public LightSetting Lights;
        public LinkedList<MapObject> Objects = new LinkedList<MapObject>();
        public Dictionary<int, NPCScript> Scripts = new Dictionary<int, NPCScript>();
        public Dictionary<string, Timer> Timers = new Dictionary<string, Timer>();

        //multithread vars
        readonly object _locker = new object();
        public MobThread[] MobThreads = new MobThread[Settings.ThreadLimit];
        private readonly Thread[] MobThreading = new Thread[Settings.ThreadLimit];
        public int SpawnMultiplier = 1;//set this to 2 if you want double spawns (warning this can easily lag your server far beyond what you imagine)

        public List<string> CustomCommands = new List<string>();

        public Dragon DragonSystem;
        public NPCScript DefaultNPC, MonsterNPC, RobotNPC;
        private readonly RobotSchedules _robotSchedules = new();
        internal NPCScript QuestMissionNPC;

        public List<DropInfo> FishingDrops = new List<DropInfo>();
        public List<DropInfo> AwakeningDrops = new List<DropInfo>();

        public List<DropInfo> StrongboxDrops = new List<DropInfo>();
        public List<DropInfo> BlackstoneDrops = new List<DropInfo>();

        public List<GuildAtWar> GuildsAtWar = new List<GuildAtWar>();
        public List<MapRespawn> SavedSpawns = new List<MapRespawn>();

        public List<RankCharacterInfo> RankTop = new List<RankCharacterInfo>();
        public List<RankCharacterInfo>[] RankClass = [[], [], [], [], []];

        static HttpServer http;

        static Envir()
        {
            AccountIDReg = new Regex(@"^[A-Za-z0-9]{" + Globals.MinAccountIDLength + "," + Globals.MaxAccountIDLength + @"}\z");
            PasswordReg = new Regex(@"^[A-Za-z0-9]{" + Globals.MinPasswordLength + "," + Globals.MaxPasswordLength + @"}\z");
            EMailReg = new Regex(@"\w+([-+.]\w+)*@\w+([-.]\w+)*\.\w+([-.]\w+)*");
            CharacterReg = new Regex(@"^[\u4e00-\u9fa5_A-Za-z0-9]{" + Globals.MinCharacterNameLength + "," + Globals.MaxCharacterNameLength + @"}\z");
        }

        public static bool IsPasswordValid(string password)
        {
            if (string.IsNullOrEmpty(password)) return false;

            return PasswordReg.IsMatch(password);
        }

        public static int LastCount = 0, LastRealCount = 0;
        public static long LastRunTime = 0;
        public int MonsterCount;

        private long warTime, guildTime, conquestTime, palaceTime, rentalItemsTime, auctionTime, spawnTime, robotTime, timerTime;
        private bool MagicExists(Spell spell)
        {
            for (var i = 0; i < MagicInfoList.Count; i++)
            {
                if (MagicInfoList[i].Spell == spell) return true;
            }
            return false;
        }

        private void UpdateMagicInfo()
        {
            for (var i = 0; i < MagicInfoList.Count; i++)
            {
                switch (MagicInfoList[i].Spell)
                {
                    //warrior
                    case Spell.Thrusting:
                        MagicInfoList[i].MultiplierBase = 0.25f;
                        MagicInfoList[i].MultiplierBonus = 0.25f;
                        break;
                    case Spell.HalfMoon:
                        MagicInfoList[i].MultiplierBase = 0.3f;
                        MagicInfoList[i].MultiplierBonus = 0.1f;
                        break;
                    case Spell.ShoulderDash:
                        MagicInfoList[i].MPowerBase = 4;
                        break;
                    case Spell.TwinDrakeBlade:
                        MagicInfoList[i].MultiplierBase = 0.8f;
                        MagicInfoList[i].MultiplierBonus = 0.1f;
                        break;
                    case Spell.FlamingSword:
                        MagicInfoList[i].MultiplierBase = 1.4f;
                        MagicInfoList[i].MultiplierBonus = 0.4f;
                        break;
                    case Spell.CrossHalfMoon:
                        MagicInfoList[i].MultiplierBase = 0.4f;
                        MagicInfoList[i].MultiplierBonus = 0.1f;
                        break;
                    case Spell.BladeAvalanche:
                        MagicInfoList[i].MultiplierBase = 1f;
                        MagicInfoList[i].MultiplierBonus = 0.4f;
                        break;
                    case Spell.SlashingBurst:
                        MagicInfoList[i].MultiplierBase = 3.25f;
                        MagicInfoList[i].MultiplierBonus = 0.25f;
                        break;
                    //wiz
                    case Spell.Repulsion:
                        MagicInfoList[i].MPowerBase = 4;
                        break;
                    //tao
                    case Spell.Poisoning:
                        MagicInfoList[i].MPowerBase = 0;
                        break;
                    case Spell.Curse:
                        MagicInfoList[i].MPowerBase = 20;
                        break;
                    case Spell.Plague:
                        MagicInfoList[i].MPowerBase = 0;
                        MagicInfoList[i].PowerBase = 0;
                        break;
                    //sin
                    case Spell.FatalSword:
                        MagicInfoList[i].MPowerBase = 20;
                        break;
                    case Spell.DoubleSlash:
                        MagicInfoList[i].MultiplierBase = 0.8f;
                        MagicInfoList[i].MultiplierBonus = 0.1f;
                        break;
                    case Spell.FireBurst:
                        MagicInfoList[i].MPowerBase = 4;
                        break;
                    case Spell.MoonLight:
                        MagicInfoList[i].MPowerBase = 20;
                        break;
                    case Spell.DarkBody:
                        MagicInfoList[i].MPowerBase = 20;
                        break;
                    case Spell.Hemorrhage:
                        MagicInfoList[i].MultiplierBase = 0.2f;
                        MagicInfoList[i].MultiplierBonus = 0.05f;
                        break;
                    case Spell.CrescentSlash:
                        MagicInfoList[i].MultiplierBase = 1f;
                        MagicInfoList[i].MultiplierBonus = 0.4f;
                        break;
                }
            }
        }

        private void FillMagicInfoList()
        {
            //Warrior
            if (!MagicExists(Spell.Fencing))
                MagicInfoList.Add(new MagicInfo { Name = "Fencing", Spell = Spell.Fencing, Icon = 2, Level1 = 7, Level2 = 9, Level3 = 12, Need1 = 270, Need2 = 600, Need3 = 1300, Range = 0 });
            if (!MagicExists(Spell.Slaying))
                MagicInfoList.Add(new MagicInfo { Name = "Slaying", Spell = Spell.Slaying, Icon = 6, Level1 = 15, Level2 = 17, Level3 = 20, Need1 = 500, Need2 = 1100, Need3 = 1800, Range = 0 });
            if (!MagicExists(Spell.Thrusting))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Thrusting",
                    Spell = Spell.Thrusting,
                    Icon = 11,
                    Level1 = 22,
                    Level2 = 24,
                    Level3 = 27,
                    Need1 = 2000,
                    Need2 = 3500,
                    Need3 = 6000,
                    Range = 0,
                    MultiplierBase = 0.25f,
                    MultiplierBonus = 0.25f
                });
            if (!MagicExists(Spell.HalfMoon))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "HalfMoon",
                    Spell = Spell.HalfMoon,
                    Icon = 24,
                    Level1 = 26,
                    Level2 = 28,
                    Level3 = 31,
                    Need1 = 5000,
                    Need2 = 8000,
                    Need3 = 14000,
                    BaseCost = 3,
                    Range = 0,
                    MultiplierBase = 0.3f,
                    MultiplierBonus = 0.1f
                });
            if (!MagicExists(Spell.ShoulderDash))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ShoulderDash",
                    Spell = Spell.ShoulderDash,
                    Icon = 26,
                    Level1 = 30,
                    Level2 = 32,
                    Level3 = 34,
                    Need1 = 3000,
                    Need2 = 4000,
                    Need3 = 6000,
                    BaseCost = 4,
                    LevelCost = 4,
                    DelayBase = 2500,
                    Range = 0,
                    MPowerBase = 4
                });
            if (!MagicExists(Spell.TwinDrakeBlade))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "TwinDrakeBlade",
                    Spell = Spell.TwinDrakeBlade,
                    Icon = 37,
                    Level1 = 32,
                    Level2 = 34,
                    Level3 = 37,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 10000,
                    BaseCost = 10,
                    Range = 0,
                    MultiplierBase = 0.8f,
                    MultiplierBonus = 0.1f
                });
            if (!MagicExists(Spell.Entrapment))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Entrapment",
                    Spell = Spell.Entrapment,
                    Icon = 46,
                    Level1 = 32,
                    Level2 = 35,
                    Level3 = 37,
                    Need1 = 2000,
                    Need2 = 3500,
                    Need3 = 5500,
                    BaseCost = 15,
                    LevelCost = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.FlamingSword))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FlamingSword",
                    Spell = Spell.FlamingSword,
                    Icon = 25,
                    Level1 = 35,
                    Level2 = 37,
                    Level3 = 40,
                    Need1 = 2000,
                    Need2 = 4000,
                    Need3 = 6000,
                    BaseCost = 7,
                    Range = 0,
                    MultiplierBase = 1.4f,
                    MultiplierBonus = 0.4f
                });
            if (!MagicExists(Spell.LionRoar))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "LionRoar",
                    Spell = Spell.LionRoar,
                    Icon = 42,
                    Level1 = 36,
                    Level2 = 39,
                    Level3 = 41,
                    Need1 = 5000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 14,
                    LevelCost = 4,
                    Range = 0
                });
            if (!MagicExists(Spell.CrossHalfMoon))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "CrossHalfMoon",
                    Spell = Spell.CrossHalfMoon,
                    Icon = 33,
                    Level1 = 38,
                    Level2 = 40,
                    Level3 = 42,
                    Need1 = 7000,
                    Need2 = 11000,
                    Need3 = 16000,
                    BaseCost = 6,
                    Range = 0,
                    MultiplierBase = 0.4f,
                    MultiplierBonus = 0.1f
                });
            if (!MagicExists(Spell.BladeAvalanche))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "BladeAvalanche",
                    Spell = Spell.BladeAvalanche,
                    Icon = 43,
                    Level1 = 38,
                    Level2 = 41,
                    Level3 = 43,
                    Need1 = 5000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 14,
                    LevelCost = 4,
                    Range = 0,
                    MultiplierBonus = 0.3f
                });
            if (!MagicExists(Spell.ProtectionField))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ProtectionField",
                    Spell = Spell.ProtectionField,
                    Icon = 50,
                    Level1 = 39,
                    Level2 = 42,
                    Level3 = 45,
                    Need1 = 6000,
                    Need2 = 12000,
                    Need3 = 18000,
                    BaseCost = 23,
                    LevelCost = 6,
                    Range = 0
                });
            if (!MagicExists(Spell.Rage))
                MagicInfoList.Add(new MagicInfo
                { Name = "Rage", Spell = Spell.Rage, Icon = 49, Level1 = 44, Level2 = 47, Level3 = 50, Need1 = 8000, Need2 = 14000, Need3 = 20000, BaseCost = 20, LevelCost = 5, Range = 0 });
            if (!MagicExists(Spell.CounterAttack))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "CounterAttack",
                    Spell = Spell.CounterAttack,
                    Icon = 72,
                    Level1 = 47,
                    Level2 = 51,
                    Level3 = 55,
                    Need1 = 7000,
                    Need2 = 11000,
                    Need3 = 15000,
                    BaseCost = 12,
                    LevelCost = 4,
                    DelayBase = 24000,
                    Range = 0,
                    MultiplierBonus = 0.4f
                });
            if (!MagicExists(Spell.SlashingBurst))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SlashingBurst",
                    Spell = Spell.SlashingBurst,
                    Icon = 55,
                    Level1 = 50,
                    Level2 = 53,
                    Level3 = 56,
                    Need1 = 10000,
                    Need2 = 16000,
                    Need3 = 24000,
                    BaseCost = 25,
                    LevelCost = 4,
                    MPowerBase = 1,
                    PowerBase = 3,
                    DelayBase = 14000,
                    DelayReduction = 4000,
                    Range = 0,
                    MultiplierBase = 3.25f,
                    MultiplierBonus = 0.25f
                });
            if (!MagicExists(Spell.Fury))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Fury",
                    Spell = Spell.Fury,
                    Icon = 76,
                    Level1 = 45,
                    Level2 = 48,
                    Level3 = 51,
                    Need1 = 8000,
                    Need2 = 14000,
                    Need3 = 20000,
                    BaseCost = 10,
                    LevelCost = 4,
                    DelayBase = 600000,
                    DelayReduction = 120000,
                    Range = 0
                });
            if (!MagicExists(Spell.ImmortalSkin))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ImmortalSkin",
                    Spell = Spell.ImmortalSkin,
                    Icon = 80,
                    Level1 = 60,
                    Level2 = 61,
                    Level3 = 62,
                    Need1 = 1560,
                    Need2 = 2200,
                    Need3 = 3000,
                    BaseCost = 10,
                    LevelCost = 4,
                    DelayBase = 600000,
                    DelayReduction = 120000,
                    Range = 0
                });

            //Wizard
            if (!MagicExists(Spell.FireBall))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FireBall",
                    Spell = Spell.FireBall,
                    Icon = 0,
                    Level1 = 7,
                    Level2 = 9,
                    Level3 = 11,
                    Need1 = 200,
                    Need2 = 350,
                    Need3 = 700,
                    BaseCost = 3,
                    LevelCost = 2,
                    MPowerBase = 8,
                    PowerBase = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.Repulsion))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Repulsion",
                    Spell = Spell.Repulsion,
                    Icon = 7,
                    Level1 = 12,
                    Level2 = 15,
                    Level3 = 19,
                    Need1 = 500,
                    Need2 = 1300,
                    Need3 = 2200,
                    BaseCost = 2,
                    LevelCost = 2,
                    Range = 0,
                    MPowerBase = 4
                });
            if (!MagicExists(Spell.ElectricShock))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ElectricShock",
                    Spell = Spell.ElectricShock,
                    Icon = 19,
                    Level1 = 13,
                    Level2 = 18,
                    Level3 = 24,
                    Need1 = 530,
                    Need2 = 1100,
                    Need3 = 2200,
                    BaseCost = 3,
                    LevelCost = 1,
                    Range = 9
                });
            if (!MagicExists(Spell.GreatFireBall))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "GreatFireBall",
                    Spell = Spell.GreatFireBall,
                    Icon = 4,
                    Level1 = 15,
                    Level2 = 18,
                    Level3 = 21,
                    Need1 = 2000,
                    Need2 = 2700,
                    Need3 = 3500,
                    BaseCost = 5,
                    LevelCost = 1,
                    MPowerBase = 6,
                    PowerBase = 10,
                    Range = 9
                });
            if (!MagicExists(Spell.HellFire))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "HellFire",
                    Spell = Spell.HellFire,
                    Icon = 8,
                    Level1 = 16,
                    Level2 = 20,
                    Level3 = 24,
                    Need1 = 700,
                    Need2 = 2700,
                    Need3 = 3500,
                    BaseCost = 10,
                    LevelCost = 3,
                    MPowerBase = 14,
                    PowerBase = 6,
                    Range = 0
                });
            if (!MagicExists(Spell.ThunderBolt))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ThunderBolt",
                    Spell = Spell.ThunderBolt,
                    Icon = 10,
                    Level1 = 17,
                    Level2 = 20,
                    Level3 = 23,
                    Need1 = 500,
                    Need2 = 2000,
                    Need3 = 3500,
                    BaseCost = 9,
                    LevelCost = 2,
                    MPowerBase = 8,
                    MPowerBonus = 20,
                    PowerBase = 9,
                    Range = 9
                });
            if (!MagicExists(Spell.Teleport))
                MagicInfoList.Add(new MagicInfo
                { Name = "Teleport", Spell = Spell.Teleport, Icon = 20, Level1 = 19, Level2 = 22, Level3 = 25, Need1 = 350, Need2 = 1000, Need3 = 2000, BaseCost = 10, LevelCost = 3, Range = 0 });
            if (!MagicExists(Spell.FireBang))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FireBang",
                    Spell = Spell.FireBang,
                    Icon = 22,
                    Level1 = 22,
                    Level2 = 25,
                    Level3 = 28,
                    Need1 = 3000,
                    Need2 = 5000,
                    Need3 = 10000,
                    BaseCost = 14,
                    LevelCost = 4,
                    MPowerBase = 8,
                    PowerBase = 8,
                    Range = 9
                });
            if (!MagicExists(Spell.FireWall))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FireWall",
                    Spell = Spell.FireWall,
                    Icon = 21,
                    Level1 = 24,
                    Level2 = 28,
                    Level3 = 33,
                    Need1 = 4000,
                    Need2 = 10000,
                    Need3 = 20000,
                    BaseCost = 30,
                    LevelCost = 5,
                    MPowerBase = 3,
                    PowerBase = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.Lightning))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Lightning",
                    Spell = Spell.Lightning,
                    Icon = 9,
                    Level1 = 26,
                    Level2 = 29,
                    Level3 = 32,
                    Need1 = 3000,
                    Need2 = 6000,
                    Need3 = 12000,
                    BaseCost = 38,
                    LevelCost = 7,
                    MPowerBase = 12,
                    PowerBase = 12,
                    Range = 0
                });
            if (!MagicExists(Spell.FrostCrunch))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FrostCrunch",
                    Spell = Spell.FrostCrunch,
                    Icon = 38,
                    Level1 = 28,
                    Level2 = 30,
                    Level3 = 33,
                    Need1 = 3000,
                    Need2 = 5000,
                    Need3 = 8000,
                    BaseCost = 15,
                    LevelCost = 3,
                    MPowerBase = 12,
                    PowerBase = 12,
                    Range = 9
                });
            if (!MagicExists(Spell.ThunderStorm))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ThunderStorm",
                    Spell = Spell.ThunderStorm,
                    Icon = 23,
                    Level1 = 30,
                    Level2 = 32,
                    Level3 = 34,
                    Need1 = 4000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 29,
                    LevelCost = 9,
                    MPowerBase = 10,
                    MPowerBonus = 20,
                    PowerBase = 10,
                    PowerBonus = 20,
                    Range = 0
                });
            if (!MagicExists(Spell.MagicShield))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MagicShield",
                    Spell = Spell.MagicShield,
                    Icon = 30,
                    Level1 = 31,
                    Level2 = 34,
                    Level3 = 38,
                    Need1 = 3000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 35,
                    LevelCost = 5,
                    Range = 0
                });
            if (!MagicExists(Spell.TurnUndead))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "TurnUndead",
                    Spell = Spell.TurnUndead,
                    Icon = 31,
                    Level1 = 32,
                    Level2 = 35,
                    Level3 = 39,
                    Need1 = 3000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 52,
                    LevelCost = 13,
                    Range = 9
                });
            if (!MagicExists(Spell.Vampirism))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Vampirism",
                    Spell = Spell.Vampirism,
                    Icon = 47,
                    Level1 = 33,
                    Level2 = 36,
                    Level3 = 40,
                    Need1 = 3000,
                    Need2 = 5000,
                    Need3 = 8000,
                    BaseCost = 26,
                    LevelCost = 13,
                    MPowerBase = 12,
                    PowerBase = 12,
                    Range = 9
                });
            if (!MagicExists(Spell.IceStorm))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "IceStorm",
                    Spell = Spell.IceStorm,
                    Icon = 32,
                    Level1 = 35,
                    Level2 = 37,
                    Level3 = 40,
                    Need1 = 4000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 33,
                    LevelCost = 3,
                    MPowerBase = 12,
                    PowerBase = 14,
                    Range = 9
                });
            if (!MagicExists(Spell.FlameDisruptor))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FlameDisruptor",
                    Spell = Spell.FlameDisruptor,
                    Icon = 34,
                    Level1 = 38,
                    Level2 = 40,
                    Level3 = 42,
                    Need1 = 5000,
                    Need2 = 9000,
                    Need3 = 14000,
                    BaseCost = 28,
                    LevelCost = 3,
                    MPowerBase = 15,
                    MPowerBonus = 20,
                    PowerBase = 9,
                    Range = 9
                });
            if (!MagicExists(Spell.Mirroring))
                MagicInfoList.Add(new MagicInfo
                { Name = "Mirroring", Spell = Spell.Mirroring, Icon = 41, Level1 = 41, Level2 = 43, Level3 = 45, Need1 = 6000, Need2 = 11000, Need3 = 16000, BaseCost = 21, Range = 0 });
            if (!MagicExists(Spell.FlameField))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FlameField",
                    Spell = Spell.FlameField,
                    Icon = 44,
                    Level1 = 42,
                    Level2 = 43,
                    Level3 = 45,
                    Need1 = 6000,
                    Need2 = 11000,
                    Need3 = 16000,
                    BaseCost = 45,
                    LevelCost = 8,
                    MPowerBase = 100,
                    PowerBase = 25,
                    Range = 9
                });
            if (!MagicExists(Spell.Blizzard))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Blizzard",
                    Spell = Spell.Blizzard,
                    Icon = 51,
                    Level1 = 44,
                    Level2 = 47,
                    Level3 = 50,
                    Need1 = 8000,
                    Need2 = 16000,
                    Need3 = 24000,
                    BaseCost = 65,
                    LevelCost = 10,
                    MPowerBase = 30,
                    MPowerBonus = 10,
                    PowerBase = 20,
                    PowerBonus = 5,
                    Range = 9
                });
            if (!MagicExists(Spell.MagicBooster))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MagicBooster",
                    Spell = Spell.MagicBooster,
                    Icon = 73,
                    Level1 = 47,
                    Level2 = 49,
                    Level3 = 52,
                    Need1 = 12000,
                    Need2 = 18000,
                    Need3 = 24000,
                    BaseCost = 150,
                    LevelCost = 15,
                    Range = 0
                });
            if (!MagicExists(Spell.MeteorStrike))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MeteorStrike",
                    Spell = Spell.MeteorStrike,
                    Icon = 52,
                    Level1 = 49,
                    Level2 = 52,
                    Level3 = 55,
                    Need1 = 15000,
                    Need2 = 20000,
                    Need3 = 25000,
                    BaseCost = 115,
                    LevelCost = 17,
                    MPowerBase = 40,
                    MPowerBonus = 10,
                    PowerBase = 20,
                    PowerBonus = 15,
                    Range = 9
                });
            if (!MagicExists(Spell.IceThrust))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "IceThrust",
                    Spell = Spell.IceThrust,
                    Icon = 56,
                    Level1 = 53,
                    Level2 = 56,
                    Level3 = 59,
                    Need1 = 17000,
                    Need2 = 22000,
                    Need3 = 27000,
                    BaseCost = 100,
                    LevelCost = 20,
                    MPowerBase = 100,
                    PowerBase = 50,
                    Range = 0
                });
            if (!MagicExists(Spell.Blink))
                MagicInfoList.Add(new MagicInfo
                { Name = "Blink", Spell = Spell.Blink, Icon = 20, Level1 = 19, Level2 = 22, Level3 = 25, Need1 = 350, Need2 = 1000, Need3 = 2000, BaseCost = 10, LevelCost = 3, Range = 9 });
            //if (!MagicExists(Spell.FastMove)) MagicInfoList.Add(new MagicInfo { Name = "FastMove", Spell = Spell.ImmortalSkin, Icon = ?, Level1 = ?, Level2 = ?, Level3 = ?, Need1 = ?, Need2 = ?, Need3 = ?, BaseCost = ?, LevelCost = ?, DelayBase = ?, DelayReduction = ? });
            if (!MagicExists(Spell.StormEscape))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "StormEscape",
                    Spell = Spell.StormEscape,
                    Icon = 23,
                    Level1 = 60,
                    Level2 = 61,
                    Level3 = 62,
                    Need1 = 2200,
                    Need2 = 3300,
                    Need3 = 4400,
                    BaseCost = 65,
                    LevelCost = 8,
                    MPowerBase = 12,
                    PowerBase = 4,
                    Range = 9
                });


            //Taoist
            if (!MagicExists(Spell.Healing))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Healing",
                    Spell = Spell.Healing,
                    Icon = 1,
                    Level1 = 7,
                    Level2 = 11,
                    Level3 = 14,
                    Need1 = 150,
                    Need2 = 350,
                    Need3 = 700,
                    BaseCost = 3,
                    LevelCost = 2,
                    MPowerBase = 14,
                    Range = 9
                });
            if (!MagicExists(Spell.SpiritSword))
                MagicInfoList.Add(new MagicInfo
                { Name = "SpiritSword", Spell = Spell.SpiritSword, Icon = 3, Level1 = 9, Level2 = 12, Level3 = 15, Need1 = 350, Need2 = 1300, Need3 = 2700, Range = 0 });
            if (!MagicExists(Spell.Poisoning))
                MagicInfoList.Add(new MagicInfo
                { Name = "Poisoning", Spell = Spell.Poisoning, Icon = 5, Level1 = 14, Level2 = 17, Level3 = 20, Need1 = 700, Need2 = 1300, Need3 = 2700, BaseCost = 2, LevelCost = 1, Range = 9 });
            if (!MagicExists(Spell.SoulFireBall))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SoulFireBall",
                    Spell = Spell.SoulFireBall,
                    Icon = 12,
                    Level1 = 18,
                    Level2 = 21,
                    Level3 = 24,
                    Need1 = 1300,
                    Need2 = 2700,
                    Need3 = 4000,
                    BaseCost = 3,
                    LevelCost = 1,
                    MPowerBase = 8,
                    PowerBase = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.SummonSkeleton))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonSkeleton",
                    Spell = Spell.SummonSkeleton,
                    Icon = 16,
                    Level1 = 19,
                    Level2 = 22,
                    Level3 = 26,
                    Need1 = 1000,
                    Need2 = 2000,
                    Need3 = 3500,
                    BaseCost = 12,
                    LevelCost = 4,
                    Range = 0
                });
            if (!MagicExists(Spell.Hiding))
                MagicInfoList.Add(new MagicInfo
                { Name = "Hiding", Spell = Spell.Hiding, Icon = 17, Level1 = 20, Level2 = 23, Level3 = 26, Need1 = 1300, Need2 = 2700, Need3 = 5300, BaseCost = 1, LevelCost = 1, Range = 0 });
            if (!MagicExists(Spell.MassHiding))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MassHiding",
                    Spell = Spell.MassHiding,
                    Icon = 18,
                    Level1 = 21,
                    Level2 = 25,
                    Level3 = 29,
                    Need1 = 1300,
                    Need2 = 2700,
                    Need3 = 5300,
                    BaseCost = 2,
                    LevelCost = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.SoulShield))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SoulShield",
                    Spell = Spell.SoulShield,
                    Icon = 13,
                    Level1 = 22,
                    Level2 = 24,
                    Level3 = 26,
                    Need1 = 2000,
                    Need2 = 3500,
                    Need3 = 7000,
                    BaseCost = 2,
                    LevelCost = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.Revelation))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Revelation",
                    Spell = Spell.Revelation,
                    Icon = 27,
                    Level1 = 23,
                    Level2 = 25,
                    Level3 = 28,
                    Need1 = 1500,
                    Need2 = 2500,
                    Need3 = 4000,
                    BaseCost = 4,
                    LevelCost = 4,
                    Range = 9
                });
            if (!MagicExists(Spell.BlessedArmour))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "BlessedArmour",
                    Spell = Spell.BlessedArmour,
                    Icon = 14,
                    Level1 = 25,
                    Level2 = 27,
                    Level3 = 29,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 10000,
                    BaseCost = 2,
                    LevelCost = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.EnergyRepulsor))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "EnergyRepulsor",
                    Spell = Spell.EnergyRepulsor,
                    Icon = 36,
                    Level1 = 27,
                    Level2 = 29,
                    Level3 = 31,
                    Need1 = 1800,
                    Need2 = 2400,
                    Need3 = 3200,
                    BaseCost = 2,
                    LevelCost = 2,
                    Range = 0,
                    MPowerBase = 4
                });
            if (!MagicExists(Spell.TrapHexagon))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "TrapHexagon",
                    Spell = Spell.TrapHexagon,
                    Icon = 15,
                    Level1 = 28,
                    Level2 = 30,
                    Level3 = 32,
                    Need1 = 2500,
                    Need2 = 5000,
                    Need3 = 10000,
                    BaseCost = 7,
                    LevelCost = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.Purification))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Purification",
                    Spell = Spell.Purification,
                    Icon = 39,
                    Level1 = 30,
                    Level2 = 32,
                    Level3 = 35,
                    Need1 = 3000,
                    Need2 = 5000,
                    Need3 = 8000,
                    BaseCost = 14,
                    LevelCost = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.MassHealing))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MassHealing",
                    Spell = Spell.MassHealing,
                    Icon = 28,
                    Level1 = 31,
                    Level2 = 33,
                    Level3 = 36,
                    Need1 = 2000,
                    Need2 = 4000,
                    Need3 = 8000,
                    BaseCost = 28,
                    LevelCost = 3,
                    MPowerBase = 10,
                    PowerBase = 4,
                    Range = 9
                });
            if (!MagicExists(Spell.Hallucination))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Hallucination",
                    Spell = Spell.Hallucination,
                    Icon = 48,
                    Level1 = 31,
                    Level2 = 34,
                    Level3 = 36,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 9000,
                    BaseCost = 22,
                    LevelCost = 10,
                    Range = 9
                });
            if (!MagicExists(Spell.UltimateEnhancer))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "UltimateEnchancer",
                    Spell = Spell.UltimateEnhancer,
                    Icon = 35,
                    Level1 = 33,
                    Level2 = 35,
                    Level3 = 38,
                    Need1 = 5000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 28,
                    LevelCost = 4,
                    Range = 9
                });
            if (!MagicExists(Spell.SummonShinsu))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonShinsu",
                    Spell = Spell.SummonShinsu,
                    Icon = 29,
                    Level1 = 35,
                    Level2 = 37,
                    Level3 = 40,
                    Need1 = 2000,
                    Need2 = 4000,
                    Need3 = 6000,
                    BaseCost = 28,
                    LevelCost = 4,
                    Range = 0
                });
            if (!MagicExists(Spell.Reincarnation))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Reincarnation",
                    Spell = Spell.Reincarnation,
                    Icon = 53,
                    Level1 = 37,
                    Level2 = 39,
                    Level3 = 41,
                    Need1 = 2000,
                    Need2 = 6000,
                    Need3 = 10000,
                    BaseCost = 125,
                    LevelCost = 17,
                    Range = 9
                });
            if (!MagicExists(Spell.SummonHolyDeva))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonHolyDeva",
                    Spell = Spell.SummonHolyDeva,
                    Icon = 40,
                    Level1 = 38,
                    Level2 = 41,
                    Level3 = 43,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 9000,
                    BaseCost = 28,
                    LevelCost = 4,
                    Range = 0
                });
            if (!MagicExists(Spell.Curse))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Curse",
                    Spell = Spell.Curse,
                    Icon = 45,
                    Level1 = 40,
                    Level2 = 42,
                    Level3 = 44,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 9000,
                    BaseCost = 17,
                    LevelCost = 3,
                    Range = 9,
                    MPowerBase = 20
                });
            if (!MagicExists(Spell.Plague))
                MagicInfoList.Add(new MagicInfo
                { Name = "Plague", Spell = Spell.Plague, Icon = 74, Level1 = 42, Level2 = 44, Level3 = 47, Need1 = 5000, Need2 = 9000, Need3 = 13000, BaseCost = 20, LevelCost = 5, Range = 9 });
            if (!MagicExists(Spell.PoisonCloud))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "PoisonCloud",
                    Spell = Spell.PoisonCloud,
                    Icon = 54,
                    Level1 = 43,
                    Level2 = 45,
                    Level3 = 48,
                    Need1 = 4000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 30,
                    LevelCost = 5,
                    MPowerBase = 40,
                    PowerBase = 20,
                    DelayBase = 18000,
                    DelayReduction = 2000,
                    Range = 9
                });
            if (!MagicExists(Spell.EnergyShield))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "EnergyShield",
                    Spell = Spell.EnergyShield,
                    Icon = 57,
                    Level1 = 48,
                    Level2 = 51,
                    Level3 = 54,
                    Need1 = 5000,
                    Need2 = 9000,
                    Need3 = 13000,
                    BaseCost = 50,
                    LevelCost = 20,
                    Range = 9
                });
            if (!MagicExists(Spell.PetEnhancer))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "PetEnhancer",
                    Spell = Spell.PetEnhancer,
                    Icon = 78,
                    Level1 = 45,
                    Level2 = 48,
                    Level3 = 51,
                    Need1 = 4000,
                    Need2 = 8000,
                    Need3 = 12000,
                    BaseCost = 30,
                    LevelCost = 40,
                    Range = 0
                });
            if (!MagicExists(Spell.HealingCircle))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "HealingCircle",
                    Spell = Spell.HealingCircle,
                    Icon = 82,
                    Level1 = 39,
                    Level2 = 41,
                    Level3 = 43,
                    Need1 = 7000,
                    Need2 = 12000,
                    Need3 = 15000,
                    BaseCost = 10,
                    LevelCost = 100
                });
            //Assassin
            if (!MagicExists(Spell.FatalSword))
                MagicInfoList.Add(new MagicInfo { Name = "FatalSword", Spell = Spell.FatalSword, Icon = 58, Level1 = 7, Level2 = 9, Level3 = 12, Need1 = 500, Need2 = 1000, Need3 = 2300, Range = 0 });
            if (!MagicExists(Spell.DoubleSlash))
                MagicInfoList.Add(new MagicInfo
                { Name = "DoubleSlash", Spell = Spell.DoubleSlash, Icon = 59, Level1 = 15, Level2 = 17, Level3 = 19, Need1 = 700, Need2 = 1500, Need3 = 2200, BaseCost = 2, LevelCost = 1 });
            if (!MagicExists(Spell.Haste))
                MagicInfoList.Add(new MagicInfo
                { Name = "Haste", Spell = Spell.Haste, Icon = 60, Level1 = 20, Level2 = 22, Level3 = 25, Need1 = 2000, Need2 = 3000, Need3 = 6000, BaseCost = 3, LevelCost = 2, Range = 0 });
            if (!MagicExists(Spell.FlashDash))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FlashDash",
                    Spell = Spell.FlashDash,
                    Icon = 61,
                    Level1 = 25,
                    Level2 = 27,
                    Level3 = 30,
                    Need1 = 4000,
                    Need2 = 7000,
                    Need3 = 9000,
                    BaseCost = 12,
                    LevelCost = 2,
                    DelayBase = 200,
                    Range = 0
                });
            if (!MagicExists(Spell.LightBody))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "LightBody",
                    Spell = Spell.LightBody,
                    Icon = 68,
                    Level1 = 27,
                    Level2 = 29,
                    Level3 = 32,
                    Need1 = 5000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 11,
                    LevelCost = 2,
                    Range = 0
                });
            if (!MagicExists(Spell.HeavenlySword))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "HeavenlySword",
                    Spell = Spell.HeavenlySword,
                    Icon = 62,
                    Level1 = 30,
                    Level2 = 32,
                    Level3 = 35,
                    Need1 = 4000,
                    Need2 = 8000,
                    Need3 = 10000,
                    BaseCost = 13,
                    LevelCost = 2,
                    MPowerBase = 8,
                    Range = 0
                });
            if (!MagicExists(Spell.FireBurst))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FireBurst",
                    Spell = Spell.FireBurst,
                    Icon = 63,
                    Level1 = 33,
                    Level2 = 35,
                    Level3 = 38,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 8000,
                    BaseCost = 10,
                    LevelCost = 1,
                    Range = 0
                });
            if (!MagicExists(Spell.Trap))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Trap",
                    Spell = Spell.Trap,
                    Icon = 64,
                    Level1 = 33,
                    Level2 = 35,
                    Level3 = 38,
                    Need1 = 2000,
                    Need2 = 4000,
                    Need3 = 6000,
                    BaseCost = 14,
                    LevelCost = 2,
                    DelayBase = 60000,
                    DelayReduction = 15000,
                    Range = 9
                });
            if (!MagicExists(Spell.PoisonSword))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "PoisonSword",
                    Spell = Spell.PoisonSword,
                    Icon = 69,
                    Level1 = 34,
                    Level2 = 36,
                    Level3 = 39,
                    Need1 = 5000,
                    Need2 = 8000,
                    Need3 = 11000,
                    BaseCost = 14,
                    LevelCost = 3,
                    Range = 0
                });
            if (!MagicExists(Spell.MoonLight))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MoonLight",
                    Spell = Spell.MoonLight,
                    Icon = 65,
                    Level1 = 36,
                    Level2 = 39,
                    Level3 = 42,
                    Need1 = 3000,
                    Need2 = 5000,
                    Need3 = 8000,
                    BaseCost = 36,
                    LevelCost = 3,
                    Range = 0
                });
            if (!MagicExists(Spell.MPEater))
                MagicInfoList.Add(new MagicInfo { Name = "MPEater", Spell = Spell.MPEater, Icon = 66, Level1 = 38, Level2 = 41, Level3 = 44, Need1 = 5000, Need2 = 8000, Need3 = 11000, Range = 0 });
            if (!MagicExists(Spell.SwiftFeet))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SwiftFeet",
                    Spell = Spell.SwiftFeet,
                    Icon = 67,
                    Level1 = 40,
                    Level2 = 43,
                    Level3 = 46,
                    Need1 = 4000,
                    Need2 = 6000,
                    Need3 = 9000,
                    BaseCost = 17,
                    LevelCost = 5,
                    DelayBase = 210000,
                    DelayReduction = 40000,
                    Range = 0
                });
            if (!MagicExists(Spell.DarkBody))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "DarkBody",
                    Spell = Spell.DarkBody,
                    Icon = 70,
                    Level1 = 46,
                    Level2 = 49,
                    Level3 = 52,
                    Need1 = 6000,
                    Need2 = 10000,
                    Need3 = 14000,
                    BaseCost = 40,
                    LevelCost = 7,
                    Range = 0
                });
            if (!MagicExists(Spell.Hemorrhage))
                MagicInfoList.Add(new MagicInfo
                { Name = "Hemorrhage", Spell = Spell.Hemorrhage, Icon = 75, Level1 = 47, Level2 = 51, Level3 = 55, Need1 = 9000, Need2 = 15000, Need3 = 21000, Range = 0 });
            if (!MagicExists(Spell.CrescentSlash))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "CresentSlash",
                    Spell = Spell.CrescentSlash,
                    Icon = 71,
                    Level1 = 50,
                    Level2 = 53,
                    Level3 = 56,
                    Need1 = 12000,
                    Need2 = 16000,
                    Need3 = 24000,
                    BaseCost = 19,
                    LevelCost = 5,
                    Range = 0
                });
            if (!MagicExists(Spell.MoonMist))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MoonMist",
                    Spell = Spell.MoonMist,
                    Icon = 83,
                    Level1 = 48,
                    Level2 = 51,
                    Level3 = 56,
                    Need1 = 10,
                    Need2 = 20,
                    Need3 = 30,
                    BaseCost = 30,
                    LevelCost = 5,
                    DelayBase = 20000,
                    DelayReduction = 2000
                });
            if (!MagicExists(Spell.CatTongue))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "CatTongue",
                    Spell = Spell.CatTongue,
                    Icon = 79,
                    Level1 = 48,
                    Level2 = 51,
                    Level3 = 56,
                    Need1 = 10,
                    Need2 = 20,
                    Need3 = 30,
                    BaseCost = 30,
                    LevelCost = 5,
                    DelayBase = 20000,
                    DelayReduction = 2000
                });

            //Archer
            if (!MagicExists(Spell.Focus))
                MagicInfoList.Add(new MagicInfo { Name = "Focus", Spell = Spell.Focus, Icon = 88, Level1 = 7, Level2 = 13, Level3 = 17, Need1 = 270, Need2 = 600, Need3 = 1300, Range = 0 });
            if (!MagicExists(Spell.StraightShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "StraightShot",
                    Spell = Spell.StraightShot,
                    Icon = 89,
                    Level1 = 9,
                    Level2 = 12,
                    Level3 = 16,
                    Need1 = 350,
                    Need2 = 750,
                    Need3 = 1400,
                    BaseCost = 3,
                    LevelCost = 2,
                    MPowerBase = 8,
                    PowerBase = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.DoubleShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "DoubleShot",
                    Spell = Spell.DoubleShot,
                    Icon = 90,
                    Level1 = 14,
                    Level2 = 18,
                    Level3 = 21,
                    Need1 = 700,
                    Need2 = 1500,
                    Need3 = 2100,
                    BaseCost = 3,
                    LevelCost = 2,
                    MPowerBase = 6,
                    PowerBase = 2,
                    Range = 9
                });
            if (!MagicExists(Spell.ExplosiveTrap))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ExplosiveTrap",
                    Spell = Spell.ExplosiveTrap,
                    Icon = 91,
                    Level1 = 22,
                    Level2 = 25,
                    Level3 = 30,
                    Need1 = 2000,
                    Need2 = 3500,
                    Need3 = 5000,
                    BaseCost = 10,
                    LevelCost = 3,
                    MPowerBase = 15,
                    PowerBase = 15,
                    Range = 0
                });
            if (!MagicExists(Spell.DelayedExplosion))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "DelayedExplosion",
                    Spell = Spell.DelayedExplosion,
                    Icon = 92,
                    Level1 = 31,
                    Level2 = 34,
                    Level3 = 39,
                    Need1 = 3000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 8,
                    LevelCost = 2,
                    MPowerBase = 30,
                    PowerBase = 15,
                    Range = 9
                });
            if (!MagicExists(Spell.Meditation))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Meditation",
                    Spell = Spell.Meditation,
                    Icon = 93,
                    Level1 = 19,
                    Level2 = 24,
                    Level3 = 29,
                    Need1 = 1800,
                    Need2 = 2600,
                    Need3 = 5600,
                    BaseCost = 8,
                    LevelCost = 2,
                    Range = 0
                });
            if (!MagicExists(Spell.ElementalShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ElementalShot",
                    Spell = Spell.ElementalShot,
                    Icon = 94,
                    Level1 = 20,
                    Level2 = 25,
                    Level3 = 31,
                    Need1 = 1800,
                    Need2 = 2700,
                    Need3 = 6000,
                    BaseCost = 8,
                    LevelCost = 2,
                    MPowerBase = 6,
                    PowerBase = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.Concentration))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "Concentration",
                    Spell = Spell.Concentration,
                    Icon = 96,
                    Level1 = 23,
                    Level2 = 27,
                    Level3 = 32,
                    Need1 = 2100,
                    Need2 = 3800,
                    Need3 = 6500,
                    BaseCost = 8,
                    LevelCost = 2,
                    Range = 0
                });
            if (!MagicExists(Spell.ElementalBarrier))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "ElementalBarrier",
                    Spell = Spell.ElementalBarrier,
                    Icon = 98,
                    Level1 = 33,
                    Level2 = 38,
                    Level3 = 44,
                    Need1 = 3000,
                    Need2 = 7000,
                    Need3 = 10000,
                    BaseCost = 10,
                    LevelCost = 2,
                    MPowerBase = 15,
                    PowerBase = 5,
                    Range = 0
                });
            if (!MagicExists(Spell.BackStep))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "BackStep",
                    Spell = Spell.BackStep,
                    Icon = 95,
                    Level1 = 30,
                    Level2 = 34,
                    Level3 = 38,
                    Need1 = 2400,
                    Need2 = 3000,
                    Need3 = 6000,
                    BaseCost = 12,
                    LevelCost = 2,
                    DelayBase = 2500,
                    Range = 0
                });
            if (!MagicExists(Spell.BindingShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "BindingShot",
                    Spell = Spell.BindingShot,
                    Icon = 97,
                    Level1 = 35,
                    Level2 = 39,
                    Level3 = 42,
                    Need1 = 400,
                    Need2 = 7000,
                    Need3 = 9500,
                    BaseCost = 7,
                    LevelCost = 3,
                    Range = 9
                });
            if (!MagicExists(Spell.Stonetrap))
                MagicInfoList.Add(new MagicInfo
                { Name = "Stonetrap", Spell = Spell.Stonetrap, Icon = 97, Level1 = 40, Level2 = 43, Level3 = 46, Need1 = 4900, Need2 = 9800, Need3 = 141, BaseCost = 7, LevelCost = 3, Range = 9 });
            if (!MagicExists(Spell.SummonVampire))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonVampire",
                    Spell = Spell.SummonVampire,
                    Icon = 99,
                    Level1 = 28,
                    Level2 = 33,
                    Level3 = 41,
                    Need1 = 2000,
                    Need2 = 2700,
                    Need3 = 7500,
                    BaseCost = 10,
                    LevelCost = 5,
                    Range = 9
                });
            if (!MagicExists(Spell.VampireShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "VampireShot",
                    Spell = Spell.VampireShot,
                    Icon = 100,
                    Level1 = 26,
                    Level2 = 32,
                    Level3 = 36,
                    Need1 = 3000,
                    Need2 = 6000,
                    Need3 = 12000,
                    BaseCost = 12,
                    LevelCost = 3,
                    MPowerBase = 10,
                    PowerBase = 7,
                    Range = 9
                });
            if (!MagicExists(Spell.SummonToad))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonToad",
                    Spell = Spell.SummonToad,
                    Icon = 101,
                    Level1 = 37,
                    Level2 = 43,
                    Level3 = 47,
                    Need1 = 5800,
                    Need2 = 10000,
                    Need3 = 13000,
                    BaseCost = 10,
                    LevelCost = 5,
                    Range = 9
                });
            if (!MagicExists(Spell.PoisonShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "PoisonShot",
                    Spell = Spell.PoisonShot,
                    Icon = 102,
                    Level1 = 40,
                    Level2 = 45,
                    Level3 = 49,
                    Need1 = 6000,
                    Need2 = 14000,
                    Need3 = 16000,
                    BaseCost = 10,
                    LevelCost = 4,
                    MPowerBase = 10,
                    PowerBase = 10,
                    Range = 9
                });
            if (!MagicExists(Spell.CrippleShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "CrippleShot",
                    Spell = Spell.CrippleShot,
                    Icon = 103,
                    Level1 = 43,
                    Level2 = 47,
                    Level3 = 50,
                    Need1 = 12000,
                    Need2 = 15000,
                    Need3 = 18000,
                    BaseCost = 15,
                    LevelCost = 3,
                    MPowerBase = 10,
                    MPowerBonus = 20,
                    PowerBase = 10,
                    Range = 9
                });
            if (!MagicExists(Spell.SummonSnakes))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "SummonSnakes",
                    Spell = Spell.SummonSnakes,
                    Icon = 104,
                    Level1 = 46,
                    Level2 = 51,
                    Level3 = 54,
                    Need1 = 14000,
                    Need2 = 17000,
                    Need3 = 20000,
                    BaseCost = 10,
                    LevelCost = 5,
                    Range = 9
                });
            if (!MagicExists(Spell.NapalmShot))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "NapalmShot",
                    Spell = Spell.NapalmShot,
                    Icon = 105,
                    Level1 = 48,
                    Level2 = 52,
                    Level3 = 55,
                    Need1 = 15000,
                    Need2 = 18000,
                    Need3 = 21000,
                    BaseCost = 40,
                    LevelCost = 10,
                    MPowerBase = 25,
                    MPowerBonus = 25,
                    PowerBase = 25,
                    Range = 9
                });
            if (!MagicExists(Spell.OneWithNature))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "OneWithNature",
                    Spell = Spell.OneWithNature,
                    Icon = 106,
                    Level1 = 50,
                    Level2 = 53,
                    Level3 = 56,
                    Need1 = 17000,
                    Need2 = 19000,
                    Need3 = 24000,
                    BaseCost = 80,
                    LevelCost = 15,
                    MPowerBase = 75,
                    MPowerBonus = 35,
                    PowerBase = 30,
                    PowerBonus = 20,
                    Range = 9
                });
            if (!MagicExists(Spell.MentalState))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MentalState",
                    Spell = Spell.MentalState,
                    Icon = 81,
                    Level1 = 11,
                    Level2 = 15,
                    Level3 = 22,
                    Need1 = 500,
                    Need2 = 900,
                    Need3 = 1800,
                    BaseCost = 1,
                    LevelCost = 1,
                    Range = 0
                });

            if (!MagicExists(Spell.SunChaserSword))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = nameof(Spell.SunChaserSword), Spell = Spell.SunChaserSword, Icon = ClientMagic.NoIcon,
                    Level1 = 35, Level2 = 37, Level3 = 40, Need1 = 50, Need2 = 100, Need3 = 200,
                    BaseCost = 7, DelayBase = 1800, MultiplierBase = 1.2F, Range = 5
                });

            if (!MagicExists(Spell.SkySplitter))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = nameof(Spell.SkySplitter), Spell = Spell.SkySplitter, Icon = ClientMagic.NoIcon,
                    Level1 = 34, Level2 = 36, Level3 = 40, Need1 = 50, Need2 = 100, Need3 = 200,
                    BaseCost = 8, DelayBase = 2500, MultiplierBase = 1.45F, Range = 3
                });

            //Custom
            if (!MagicExists(Spell.Portal))
                MagicInfoList.Add(new MagicInfo
                { Name = "Portal", Spell = Spell.Portal, Icon = 1, Level1 = 7, Level2 = 11, Level3 = 14, Need1 = 150, Need2 = 350, Need3 = 700, BaseCost = 3, LevelCost = 2, Range = 9 });
            if (!MagicExists(Spell.BattleCry))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "BattleCry",
                    Spell = Spell.BattleCry,
                    Icon = 42,
                    Level1 = 48,
                    Level2 = 51,
                    Level3 = 55,
                    Need1 = 8000,
                    Need2 = 11000,
                    Need3 = 15000,
                    BaseCost = 22,
                    LevelCost = 10,
                    Range = 0
                });
            if (!MagicExists(Spell.FireBounce))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "FireBounce",
                    Spell = Spell.FireBounce,
                    Icon = 4,
                    Level1 = 15,
                    Level2 = 18,
                    Level3 = 21,
                    Need1 = 2000,
                    Need2 = 2700,
                    Need3 = 3500,
                    BaseCost = 5,
                    LevelCost = 1,
                    MPowerBase = 6,
                    PowerBase = 10,
                    Range = 9
                });
            if (!MagicExists(Spell.MeteorShower))
                MagicInfoList.Add(new MagicInfo
                {
                    Name = "MeteorShower",
                    Spell = Spell.MeteorShower,
                    Icon = 4,
                    Level1 = 15,
                    Level2 = 18,
                    Level3 = 21,
                    Need1 = 2000,
                    Need2 = 2700,
                    Need3 = 3500,
                    BaseCost = 5,
                    LevelCost = 1,
                    MPowerBase = 6,
                    PowerBase = 10,
                    Range = 9
                });
        }

        private string CanStartEnvir()
        {
            if (StartPoints.Count == 0) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMapAndStartPoint);
            if (!string.IsNullOrWhiteSpace(Settings.RefineProtectionItem))
                WeaponUpgradeRules.Material(this, true);

            if (Settings.EnforceDBChecks)
            {
                if (GetMonsterInfo(Settings.SkeletonName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.SkeletonName;
                if (GetMonsterInfo(Settings.ShinsuName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ShinsuName;
                if (GetMonsterInfo(Settings.BugBatName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BugBatName;
                if (GetMonsterInfo(Settings.Zuma1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma1;
                if (GetMonsterInfo(Settings.Zuma2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma2;
                if (GetMonsterInfo(Settings.Zuma3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma3;
                if (GetMonsterInfo(Settings.Zuma4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma4;
                if (GetMonsterInfo(Settings.Zuma5, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma5;
                if (GetMonsterInfo(Settings.Zuma6, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma6;
                if (GetMonsterInfo(Settings.Zuma7, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Zuma7;
                if (GetMonsterInfo(Settings.Turtle1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Turtle1;
                if (GetMonsterInfo(Settings.Turtle2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Turtle2;
                if (GetMonsterInfo(Settings.Turtle3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Turtle3;
                if (GetMonsterInfo(Settings.Turtle4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Turtle4;
                if (GetMonsterInfo(Settings.Turtle5, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.Turtle5;
                if (GetMonsterInfo(Settings.BoneMonster1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BoneMonster1;
                if (GetMonsterInfo(Settings.BoneMonster2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BoneMonster2;
                if (GetMonsterInfo(Settings.BoneMonster3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BoneMonster3;
                if (GetMonsterInfo(Settings.BoneMonster4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BoneMonster4;
                if (GetMonsterInfo(Settings.BehemothMonster1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BehemothMonster1;
                if (GetMonsterInfo(Settings.BehemothMonster2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BehemothMonster2;
                if (GetMonsterInfo(Settings.BehemothMonster3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BehemothMonster3;
                if (GetMonsterInfo(Settings.HellKnight1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellKnight1;
                if (GetMonsterInfo(Settings.HellKnight2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellKnight2;
                if (GetMonsterInfo(Settings.HellKnight3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellKnight3;
                if (GetMonsterInfo(Settings.HellKnight4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellKnight4;
                if (GetMonsterInfo(Settings.HellBomb1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellBomb1;
                if (GetMonsterInfo(Settings.HellBomb2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellBomb2;
                if (GetMonsterInfo(Settings.HellBomb3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HellBomb3;
                if (GetMonsterInfo(Settings.WhiteSnake, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.WhiteSnake;
                if (GetMonsterInfo(Settings.AngelName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.AngelName;
                if (GetMonsterInfo(Settings.BombSpiderName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.BombSpiderName;
                if (GetMonsterInfo(Settings.CloneName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.CloneName;
                if (GetMonsterInfo(Settings.AssassinCloneName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.AssassinCloneName;
                if (GetMonsterInfo(Settings.VampireName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.VampireName;
                if (GetMonsterInfo(Settings.ToadName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ToadName;
                if (GetMonsterInfo(Settings.SnakeTotemName, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.SnakeTotemName;
                if (GetMonsterInfo(Settings.FishingMonster, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.FishingMonster;
                if (GetMonsterInfo(Settings.GeneralMeowMeowMob1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.GeneralMeowMeowMob1;
                if (GetMonsterInfo(Settings.GeneralMeowMeowMob2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.GeneralMeowMeowMob2;
                if (GetMonsterInfo(Settings.GeneralMeowMeowMob3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.GeneralMeowMeowMob3;
                if (GetMonsterInfo(Settings.GeneralMeowMeowMob4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.GeneralMeowMeowMob4;
                if (GetMonsterInfo(Settings.KingHydraxMob, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.KingHydraxMob;
                if (GetMonsterInfo(Settings.HornedCommanderMob, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HornedCommanderMob;
                if (GetMonsterInfo(Settings.HornedCommanderBombMob, true) == null)
                    return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.HornedCommanderBombMob;
                if (GetMonsterInfo(Settings.SnowWolfKingMob, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.SnowWolfKingMob;
                if (GetMonsterInfo(Settings.ScrollMob1, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ScrollMob1;
                if (GetMonsterInfo(Settings.ScrollMob2, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ScrollMob2;
                if (GetMonsterInfo(Settings.ScrollMob3, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ScrollMob3;
                if (GetMonsterInfo(Settings.ScrollMob4, true) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutMob) + Settings.ScrollMob4;

                if (WeaponUpgradeRules.Material(this, false) == null) return GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotStartServerWithoutItem) + Settings.RefineOreName;
            }

            WorldMapIcon wmi = ValidateWorldMap();
            if (wmi != null)
                return GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.InvalidWorldmapIndex), wmi.MapIndex, wmi.Title);


            //add intelligent creature checks?

            return "true";
        }

        private void WorkLoop()
        {
            try
            {
                Time = Stopwatch.ElapsedMilliseconds;

                var conTime = Time;
                int saveMinutes = Math.Max(1, Settings.SaveDelay);
                int noticeMinutes = Settings.LineMessageTimer;
                var saveTime = Time + (long)saveMinutes * Settings.Minute;
                var online = M2ConsoleOptions.Current;
                var userTime = Time + online.Interval * Settings.Second;
                var lineMessageTime = Time + (long)noticeMinutes * Settings.Minute;
                var processTime = Time + 1000;
                var startTime = Time;

                var processCount = 0;
                var processRealCount = 0;

                LinkedListNode<MapObject> current = null;

                if (Settings.Multithreaded)
                {
                    for (var j = 0; j < MobThreads.Length; j++)
                    {
                        MobThreads[j] = new MobThread();
                        MobThreads[j].Id = j;
                    }
                }

                DurableStore.BeginStartupReads();
                StartEnvir();
                Settings.CheckGmLoginSetting();
                GmCommandConfig.Load(CustomCommands, out string commandConfigMessage);
                MessageQueue.Enqueue(commandConfigMessage);
                GameShopDescriptions.Load();
                SmallGameConfigs.Start(this);
                ExtraMapSafeZones.Apply(this);
                var canstartserver = CanStartEnvir();
                if (canstartserver != "true")
                {
                    MessageQueue.Enqueue(canstartserver);
                    StopEnvir();
                    return;
                }

                if (Settings.Multithreaded)
                {
                    for (var j = 0; j < MobThreads.Length; j++)
                    {
                        var Info = MobThreads[j];
                        if (j <= 0) continue;
                        MobThreading[j] = new Thread(() => ThreadLoop(Info)) { IsBackground = true };
                        MobThreading[j].Start();
                    }
                }

                StartNetwork();
                DurableStore.EndStartupReads();
                RuntimeGuard.Run("统计旧二手货", this, static world => world.ReportKeptGoods());
                Recovered(Area.停服);
                RuntimeGuard.Run("检查存档空间", CheckSaveRetries);
                if (Settings.StartHTTPService)
                {
                    http = new HttpServer();
                    http.Start();
                }
                Recharge.RechargeSystem.Start();
                ScriptTriggers.RunStartup(); //开服触发 [@Startup]，只跑一次（claude/gom-file-triggers）
                try
                {
                    while (Running)
                    {
                        Time = Stopwatch.ElapsedMilliseconds;

                        if (Time >= processTime)
                        {
                            RuntimeGuard.Run("检查存档状态", this, static world => world.CheckSaveRetries());
                            RuntimeGuard.Run("连接记录汇总", this, static world => world.FlushAddressWindows(false));
                            LastCount = processCount;
                            LastRealCount = processRealCount;
                            processCount = 0;
                            processRealCount = 0;
                            processTime = Time + 1000;
                        }

                        if (conTime != Time)
                        {
                            conTime = Time;

                            RuntimeGuard.Run("配置重载", this, static world => world.ProcessConfigurationReloads());
                            RuntimeGuard.Run("调整光照", this, static world => world.AdjustLights());

                            lock (Connections)
                            {
                                for (var i = Connections.Count - 1; i >= 0; i--)
                                {
                                    ProcessConnection(Connections[i]);
                                }
                            }

                            lock (StatusConnections)
                            {
                                for (var i = StatusConnections.Count - 1; i >= 0; i--)
                                {
                                    ProcessStatus(StatusConnections[i]);
                                }
                            }
                        }


                        if (current == null)
                            current = Objects.First;

                        if (current == Objects.First)
                        {
                            LastRunTime = Time - startTime;
                            startTime = Time;
                        }

                        if (Settings.Multithreaded) RunMonsterRound();

                        var TheEnd = false;
                        var Start = Stopwatch.ElapsedMilliseconds;
                        while (!TheEnd && Stopwatch.ElapsedMilliseconds - Start < 20)
                        {
                            if (current == null)
                            {
                                TheEnd = true;
                                break;
                            }

                            // 刚结束的怪物线程可能撤下了本轮开始前记住的对象。
                            if (current.List != Objects)
                            {
                                current = Objects.First;
                                continue;
                            }
                            var next = current.Next;
                            if (!Settings.Multithreaded || current.Value.Race != ObjectType.Monster || current.Value.Master != null)
                            {
                                if (Time > current.Value.OperateTime)
                                {
                                    ProcessActor(current.Value);
                                }
                                processCount++;
                            }
                            current = next;
                        }

                        for (var i = 0; i < MapList.Count; i++)
                            ProcessMap(MapList[i]);

                        RuntimeGuard.Run("龙系统", this, static world => world.DragonSystem?.Process());

                        RuntimeGuard.Run("系统调度", this, static world => world.Process());

                        int configuredSaveMinutes = Math.Max(1, Settings.SaveDelay);
                        if (saveMinutes != configuredSaveMinutes)
                        {
                            saveMinutes = configuredSaveMinutes;
                            saveTime = Time + (long)saveMinutes * Settings.Minute;
                        }

                        if (Time >= saveTime)
                        {
                            saveTime = Time + (long)saveMinutes * Settings.Minute;
                            RuntimeGuard.Run("提交账号存盘", this, static world => world.BeginSaveAccounts());
                            RuntimeGuard.Run("世界库存盘", this, static world => world.SaveWorldOnTick());
                        }

                        var nowOnline = M2ConsoleOptions.Current;
                        if (online.Mode != nowOnline.Mode || online.Interval != nowOnline.Interval)
                            userTime = Time + nowOnline.Interval * Settings.Second;
                        online = nowOnline;
                        if (Time >= userTime)
                        {
                            userTime = Time + online.Interval * Settings.Second;
                            try
                            {
                                string notice = online.BroadcastText(Players.Count);
                                if (notice != null)
                                    Broadcast(new S.Chat { Message = notice, Type = ChatType.Hint });
                            }
                            catch (Exception error) { RuntimeGuard.Report("人数公告", error); }
                        }

                        int configuredNoticeMinutes = Settings.LineMessageTimer;
                        if (noticeMinutes != configuredNoticeMinutes)
                        {
                            noticeMinutes = configuredNoticeMinutes;
                            lineMessageTime = Time + (long)noticeMinutes * Settings.Minute;
                        }

                        if (noticeMinutes > 0 && LineMessages.Count > 0 && Time >= lineMessageTime)
                        {
                            lineMessageTime = Time + (long)noticeMinutes * Settings.Minute;
                            RuntimeGuard.Run("滚动公告", this, static world => world.Broadcast(new S.Chat
                            {
                                Message = LineMessages[world.Random.Next(LineMessages.Count)],
                                Type = ChatType.LineMessage
                            }));
                        }
                        RuntimeGuard.Run("运行配置", this, static world => SmallGameConfigs.Tick(world));

                        //   if (Players.Count == 0) Thread.Sleep(1);
                        //   GC.Collect();
                    }
                }
                catch (Exception error)
                {
                    RuntimeGuard.Report("主循环意外退出", error);
                    lock (Connections)
                    {
                        foreach (var connection in Connections.ToArray())
                            RuntimeGuard.Run("主循环通知断开", connection, static c => c.SendDisconnect(3));
                    }
                }

                RuntimeGuard.Run("结束怪物调度", FinishMonsterWorkers);
                ShutdownStep("玩家下线", StopNetwork);
                ShutdownStep("二手货", () => SaveGoods());
                ShutdownStep("每日限爆计数", () => DropVisibility.SaveUsage());
                ShutdownStep("清场", StopEnvir);
                ShutdownStep("账号", SaveFinalAccounts);
                ShutdownStep("换天日期", SaveDailyDate);
            }
            catch (Exception error)
            {
                RuntimeGuard.Report("运行环境启动或收尾", error);
            }
            finally
            {
                DurableStore.EndStartupReads();
                // 即使监听只成功了一半，也必须让控制台回到已停止状态。
                Running = false;
                try
                {
                    RuntimeGuard.Run("停止后台处理", FinishMonsterWorkers);
                    RuntimeGuard.Run("停止游戏监听", () => _listener?.Stop());
                    RuntimeGuard.Run("连接记录收尾", this, static world => world.FlushAddressWindows(true));
                    RuntimeGuard.Run("停止状态监听", () => _StatusPort?.Stop());
                    RuntimeGuard.Run("停止管理服务", () => http?.Stop());
                    RuntimeGuard.Run("M2操作收尾", CancelMainLoopJobs);
                    RuntimeGuard.Run("停止充值服务", () => Recharge.RechargeSystem.Stop());
                }
                finally { _thread = null; }
            }
        }

        private void RunMonsterRound()
        {
            lock (_locker)
            {
                for (int i = 1; i < MobThreads.Length; i++)
                {
                    var worker = MobThreads[i];
                    if (!worker.Stop || worker.Exited) continue;
                    worker.EndTime = Time + 10;
                    worker.Stop = false;
                    // 与异常退出交错时，不能把已退出的队列重新标为忙碌。
                    if (worker.Exited) worker.Stop = true;
                }
                Monitor.PulseAll(_locker);
            }

            ThreadLoop(MobThreads[0]);
            if (Running) CollectWorkerResults();
        }

        private void CollectWorkerResults()
        {
            foreach (var worker in MobThreads)
            {
                // 退出的后台线程不再唤醒。由主线程接续该队列，不漏掉正常怪物。
                if (worker.Exited && Running) worker.ProcessNext(Time);
                worker.Collect(this);
            }
        }

        private void ThreadLoop(MobThread info)
        {
            try
            {
                if (info.Id == 0)
                {
                    info.Stop = false;
                    while (Running)
                    {
                        info.ProcessNext(Time);
                        bool idle = true;
                        for (int i = 1; i < MobThreads.Length; i++)
                        {
                            if (MobThreads[i].Stop || MobThreads[i].Exited) continue;
                            idle = false;
                            break;
                        }
                        if (idle) return;
                    }
                    return;
                }

                while (Running)
                {
                    lock (_locker)
                    {
                        while (Running && info.Stop) Monitor.Wait(_locker);
                        if (!Running) return;
                    }
                    do { info.ProcessNext(Time); }
                    while (Running && Stopwatch.ElapsedMilliseconds <= info.EndTime);
                    info.Stop = true;
                }
            }
            catch (ThreadInterruptedException) when (!Running) { return; }
            catch (Exception error)
            {
                RuntimeGuard.Report("怪物任务线程", error, info);
            }
            finally
            {
                if (info.Id != 0) info.Exited = true;
                info.Stop = true;
            }
        }

        private void FinishMonsterWorkers()
        {
            SignalStop();
            for (int i = 1; i < MobThreading.Length; i++)
            {
                var worker = MobThreading[i];
                if (worker == null || worker == Thread.CurrentThread || !worker.IsAlive) continue;
                RuntimeGuard.Run("等待怪物调度结束", worker, static thread => thread.Join());
            }
            foreach (var worker in MobThreads) worker?.Collect(this);
        }

        private void AdjustLights()
        {
            var oldLights = Lights;

            Lights = WeatherCycle.Current.At(Now);

            if (oldLights == Lights) return;

            Broadcast(new S.TimeOfDay { Lights = Lights });
        }

        public void Process()
        {
            RuntimeGuard.Run("动态NPC路由", this, static world => world.DynamicNpcRoutes.Process());
            RuntimeGuard.Run("脚本外部数据", this, static world => ScriptExternalData.Process(world));
            RuntimeGuard.Run("数据库重载", this, static world => world.ProcessDatabaseReload());
            RuntimeGuard.Run("城堡概况", this, static world => world.ProcessCastleOverview());
            RuntimeGuard.Run("M2余额", this, static world => world.ProcessM2Balances());
            RuntimeGuard.Run("M2操作", this, static world => world.ProcessMainLoopJobs());
            RuntimeGuard.Run("技能与宠物", static () => GomMovePet.Process()); //技能冷却显示还原、宝宝攻击倍数到时（claude/gom-move-magic-pet）
            RuntimeGuard.Run("充值系统", this, static world => Recharge.RechargeSystem.Process(world));
            RuntimeGuard.Run("脚本触发", static () => ScriptTriggers.Process()); //脚本触发（feature-script-vars）
            RuntimeGuard.Run("副本计时", static () => DungeonSystem.Process()); //副本计时结算（feature-dungeon）
            RuntimeGuard.Run("镜像地图", static () => GomMirrorMaps.Process());
            RuntimeGuard.Run("管理命令", static () => GomAdminRates.ProcessPending()); //管人：排队的踢人和强制小退（claude/gom-admin-rates）

            ProcessDailyDate();

            if (Time >= warTime)
            {
                warTime = Time + Settings.Minute;
                for (var i = GuildsAtWar.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        var war = GuildsAtWar[i];
                        war.TimeRemaining -= Settings.Minute;
                        if (war.TimeRemaining >= 0) continue;
                        war.EndWar();
                        GuildsAtWar.Remove(war);
                    }
                    catch (Exception error) { RuntimeGuard.Report("行会战", error); }
                }
            }

            if (Time >= guildTime)
            {
                guildTime = Time + Settings.Minute;
                for (var i = 0; i < Guilds.Count; i++)
                {
                    RuntimeGuard.Run("行会处理", Guilds[i], static guild => guild.Process());
                }
            }

            if (Time >= conquestTime)
            {
                conquestTime = Time + Settings.Second * 10;
                RuntimeGuard.Run("跨服攻城", static () => CrossSiegeWar.Tick());
                RuntimeGuard.Run("跨服奖励", static () => CrossSiegeRewards.Tick());
                for (var i = 0; i < Conquests.Count; i++)
                {
                    RuntimeGuard.Run("城堡处理", Conquests[i], static castle => castle.Process());
                }
            }

            if (Time >= palaceTime)
            {
                palaceTime = Time + Settings.Second;
                for (var i = 0; i < Conquests.Count; i++)
                    RuntimeGuard.Run("皇宫归属", Conquests[i], static castle => castle.ProcessPalace());
            }

            if (Time >= rentalItemsTime)
            {
                rentalItemsTime = Time + Settings.Minute * 5;
                RuntimeGuard.Run("租赁计时", this, static world => world.ProcessRentedItems());
            }

            if (Time >= auctionTime)
            {
                auctionTime = Time + Settings.Minute * 10;
                RuntimeGuard.Run("拍卖结算", this, static world => world.ProcessAuction());
            }

            if (Time >= spawnTime)
            {
                spawnTime = Time + Settings.Second * 10;
                RuntimeGuard.Run("刷怪调度", static () => Main.RespawnTick.Process());
            }

            RuntimeGuard.Run("首领公告", static () => BossNotice.Process());

            if (Time >= robotTime)
            {
                robotTime = Time + Settings.Second;
                RuntimeGuard.Run("机器人脚本", this, static world => Robot.Process(world.RobotNPC));
            }

            if (Time >= timerTime)
            {
                timerTime = Time + Settings.Second;
                RuntimeGuard.Run("定时脚本", this, static world => world._robotSchedules.Process(world.Now));
                RuntimeGuard.Run("安全区奖励", this, static world => SafeZoneRewards.Process(world));

                string[] keys = Timers.Keys.ToArray();

                foreach (var key in keys)
                {
                    try
                    {
                        if (Timers.TryGetValue(key, out var timer) && timer.RelativeTime <= Time)
                            Timers.Remove(key);
                    }
                    catch (Exception error) { RuntimeGuard.Report("计时器", error); }
                }
            }
        }

        private void ProcessAuction()
        {
            LinkedListNode<AuctionInfo> current = Auctions.First;

            while (current != null)
            {
                AuctionInfo info = current.Value;

                if (info.ItemType != MarketItemType.PersonalStall && !info.Expired && !info.Sold &&
                    Now >= info.ConsignmentDate.AddDays(Globals.ConsignmentLength))
                {
                    if (info.CurrentBuyerInfo != null && PlayerObject.PastExpiry(info.Item))
                    {
                        // 东西在拍卖期间到期了：出价退回去，不算成交。
                        info.Expired = true;
                        MailCharacter(info.CurrentBuyerInfo, gold: info.CurrentBid,
                            customMessage: $"您竞拍的 {info.Item.FriendlyName} 在拍卖期间到期了，退回出价 {info.CurrentBid} 金币。");
                        (info.CurrentBuyerInfo, info.CurrentBuyerIndex, info.CurrentBid) = (null, 0, info.Price);
                    }
                    else if (info.ItemType == MarketItemType.Auction && info.CurrentBid > info.Price)
                    {
                        string message = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouWonForGold), info.Item.FriendlyName, info.CurrentBid);

                        info.Sold = true;
                        MailCharacter(info.CurrentBuyerInfo, item: info.Item, customMessage: message);

                        MessageAccount(info.CurrentBuyerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouBoughtForGold), info.Item.FriendlyName, info.CurrentBid),
                            ChatType.Hint);
                        MessageAccount(info.SellerInfo.AccountInfo, GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.YouSoldForGold), info.Item.FriendlyName, AuctionInfo.SellerProceeds(info.CurrentBid)),
                            ChatType.Hint);
                    }
                    else
                    {
                        info.Expired = true;
                    }
                }

                current = current.Next;
            }
        }

        public void Broadcast(Packet p)
        {
            if (p is S.Chat or S.GomNotice)
            {
                GomMessageCommands.Broadcast(Players, p);
                return;
            }
            for (var i = 0; i < Players.Count; i++) Players[i].Enqueue(p);
        }

        public void RequiresBaseStatUpdate()
        {
            for (var i = 0; i < Players.Count; i++) Players[i].HasUpdatedBaseStats = false;
        }

        public void RequiresHeroBaseStatUpdate()
        {
            for (var i = 0; i < Heroes.Count; i++)
            {
                Heroes[i].HasUpdatedBaseStats = false;
                Heroes[i].RefreshStats();
            }
        }

        private static readonly object DatabaseWriteLock = new();

        public void SaveDB()
        {
            lock (DatabaseWriteLock) SaveWorld();
        }

        public static void SaveMapClimate(int index, LightSetting light, WeatherSetting weather)
        {
            lock (DatabaseWriteLock)
            {
                if (Main.Running && !Main.NetworkListening)
                    throw new InvalidOperationException("正在启动服务端。请在监听就绪后保存地图天气。");

                var editMap = Edit.MapInfoList.Find(map => map.Index == index);
                if (editMap == null) throw new InvalidOperationException("地图已不存在。");
                var liveMap = Main.NetworkListening ? Main.MapInfoList.Find(map => map.Index == index) : null;
                if (Main.NetworkListening && liveMap == null)
                    throw new InvalidOperationException("该地图仅存在于编辑区。请停服后保存。");

                var editClimate = (editMap.Light, editMap.WeatherParticles);
                var liveClimate = liveMap == null ? editClimate : (liveMap.Light, liveMap.WeatherParticles);
                editMap.Light = light;
                editMap.WeatherParticles = weather;
                if (liveMap != null)
                {
                    liveMap.Light = light;
                    liveMap.WeatherParticles = weather;
                }
                try
                {
                    if (!(liveMap == null ? Edit : Main).SaveWorld())
                        throw new InvalidOperationException("世界库未完整读取，请恢复同批备份并重新打开服务端。");
                }
                catch
                {
                    (editMap.Light, editMap.WeatherParticles) = editClimate;
                    if (liveMap != null) (liveMap.Light, liveMap.WeatherParticles) = liveClimate;
                    throw;
                }
            }
        }

        private bool SaveDatabase()
        {
            bool creating = !File.Exists(DatabasePath);
            if (!CanWriteDatabase(creating)) return false;
            WriteWithBackup(false, () => DurableStore.Write(DatabasePath, WriteDatabaseContents, overwrite: !creating));
            databaseState = ReadState.Complete;
            Recovered(Area.世界);
            return true;
        }

        private void WriteDatabaseContents(BinaryWriter writer)
        {
            WriteWorldTemplate(writer, RespawnTick.CurrentTickcounter);

            writer.Write(GTMapList.Count);
            for (var i = 0; i < GTMapList.Count; i++)
                GTMapList[i].Save(writer);
        }

        private void WriteWorldTemplate(BinaryWriter writer, ulong respawnTicks)
        {
            writer.Write(Version);
            writer.Write(CustomVersion);
            writer.Write(MapIndex);
            writer.Write(ItemIndex);
            writer.Write(MonsterIndex);
            writer.Write(NPCIndex);
            writer.Write(QuestIndex);
            writer.Write(GameshopIndex);
            writer.Write(ConquestIndex);
            writer.Write(RespawnIndex);

            writer.Write(MapInfoList.Count);
            for (var i = 0; i < MapInfoList.Count; i++)
                MapInfoList[i].Save(writer);

            writer.Write(ItemInfoList.Count);
            for (var i = 0; i < ItemInfoList.Count; i++)
                ItemInfoList[i].Save(writer);

            writer.Write(MonsterInfoList.Count);
            for (var i = 0; i < MonsterInfoList.Count; i++)
                MonsterInfoList[i].Save(writer);

            writer.Write(NPCInfoList.Count);
            for (var i = 0; i < NPCInfoList.Count; i++)
                NPCInfoList[i].Save(writer);

            writer.Write(QuestInfoList.Count);
            for (var i = 0; i < QuestInfoList.Count; i++)
                QuestInfoList[i].Save(writer);

            DragonInfo.Save(writer);
            writer.Write(MagicInfoList.Count);
            for (var i = 0; i < MagicInfoList.Count; i++)
                MagicInfoList[i].Save(writer);

            writer.Write(GameShopList.Count);
            for (var i = 0; i < GameShopList.Count; i++)
                GameShopList[i].Save(writer);

            writer.Write(ConquestInfoList.Count);
            for (var i = 0; i < ConquestInfoList.Count; i++)
                ConquestInfoList[i].Save(writer);

            RespawnTick.Save(writer, respawnTicks);
        }


        public CharacterInfo GetArchivedCharacter(string name)
        {
            DirectoryInfo dir = new DirectoryInfo(ArchivePath);
            FileInfo[] files = dir.GetFiles($"{name}*.MirCA");

            if (files.Length != 1)
            {
                return null;
            }

            var fileInfo = files[0];

            CharacterInfo info = null;

            using (var stream = fileInfo.OpenRead())
            {
                using var reader = new BinaryReader(stream);

                var version = reader.ReadInt32();
                var customVersion = reader.ReadInt32();

                info = new CharacterInfo(reader, version, customVersion);
            }

            return info;
        }

        public void SaveArchivedCharacter(CharacterInfo info)
        {
            Directory.CreateDirectory(ArchivePath);
            string path = Path.Combine(ArchivePath, $"{info.Name}{Now:_MMddyyyy_HHmmss}.MirCA");
            DurableStore.Write(path, writer =>
            {
                writer.Write(Version);
                writer.Write(CustomVersion);
                info.Save(writer);
            }, overwrite: false);
        }

        private void SaveAccounts(Stream stream)
        {
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            WriteAccountContents(writer);
        }

        private void WriteAccountContents(BinaryWriter writer)
        {
            writer.Write(Version);
            writer.Write(CustomVersion);
            writer.Write(NextAccountID);
            writer.Write(NextCharacterID);
            writer.Write(NextUserItemID);
            writer.Write(NextHeroID);
            using var held = HeldGoods.Park(this);

            writer.Write(GuildList.Count);
            writer.Write(NextGuildID);
            writer.Write(HeroList.Count);
            for (var i = 0; i < HeroList.Count; i++)
                HeroList[i].Save(writer);
            writer.Write(AccountList.Count);
            for (var i = 0; i < AccountList.Count; i++)
                AccountList[i].Save(writer);

            writer.Write(NextAuctionID);
            writer.Write(checked(Auctions.Count + heldAuctions.Count));
            foreach (var auction in Auctions.Concat(heldAuctions))
                auction.Save(writer);

            writer.Write(NextMailID);

            writer.Write(GameshopLog.Count);
            foreach (var item in GameshopLog)
            {
                writer.Write(item.Key);
                writer.Write(item.Value);
            }

            writer.Write(SavedSpawns.Count);
            foreach (var Spawn in SavedSpawns)
            {
                var Save = new RespawnSave { RespawnIndex = Spawn.Info.RespawnIndex, NextSpawnTick = Spawn.NextSpawnTick, Spawned = Spawn.Count >= Spawn.Info.Count * SpawnMultiplier };
                Save.Save(writer);
            }
            GiftCodeRewards.WriteClaims(writer);
            EtMailStorage.Write(writer, AccountList, heldMail);
        }

        public bool LoadDB() => LoadDatabase(DatabasePath, true);

        // 导入工具须先核对原库能否原样读写，再对临时库执行同一套卷轴检查。
        public bool LoadDBForImportComparison() => LoadDatabase(DatabasePath, true, preserveScrolls: true);

        internal bool LoadMergeDatabase(string path) => LoadDatabase(path, false);

        internal static bool ReadingMergeData { get; set; }

        private bool LoadDatabase(string path, bool allowCreate, bool preserveScrolls = false)
        {
            lock (LoadLock)
            {
                if (!allowCreate) return ReadDatabaseContents(path);

                lock (DatabaseWriteLock)
                {
                    if (!File.Exists(path) && !SaveDatabase()) return false;
                    databaseState = ReadState.Reading;
                }
                try
                {
                    if (!ReadDatabaseContents(path)) return false;
                    if (!preserveScrolls) RepairScrollChecks.Check(ItemInfoList);
                    if (this == Main) lock (DatabaseWriteLock) editedWorldTail = null;
                    databaseState = ReadState.Complete;
                    Recovered(Area.世界);
                    return true;
                }
                finally
                {
                    if (databaseState == ReadState.Reading) databaseState = ReadState.Failed;
                }
            }

            bool ReadDatabaseContents(string file)
            {
                using (var stream = File.OpenRead(file))
                using (var reader = new BinaryReader(stream))
                {
                    LoadVersion = reader.ReadInt32();
                    LoadCustomVersion = reader.ReadInt32();

                    if (LoadVersion < MinVersion)
                    {
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotLoadDatabaseMinSupported), LoadVersion, MinVersion));
                        return false;
                    }
                    else if (LoadVersion > Version)
                    {
                        MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CannotLoadDatabaseMaxSupported), LoadVersion, Version));
                        return false;
                    }

                    MapIndex = reader.ReadInt32();
                    ItemIndex = reader.ReadInt32();
                    MonsterIndex = reader.ReadInt32();

                    NPCIndex = reader.ReadInt32();
                    QuestIndex = reader.ReadInt32();

                    if (LoadVersion >= 63)
                    {
                        GameshopIndex = reader.ReadInt32();
                    }

                    if (LoadVersion >= 66)
                    {
                        ConquestIndex = reader.ReadInt32();
                    }

                    if (LoadVersion >= 68)
                        RespawnIndex = reader.ReadInt32();


                    var count = reader.ReadInt32();
                    MapInfoList.Clear();
                    for (var i = 0; i < count; i++)
                        MapInfoList.Add(new MapInfo(reader));

                    count = reader.ReadInt32();
                    ItemInfoList.Clear();
                    for (var i = 0; i < count; i++)
                    {
                        ItemInfoList.Add(new ItemInfo(reader, LoadVersion, LoadCustomVersion));
                        if (ItemInfoList[i] != null && ItemInfoList[i].RandomStatsId < Settings.RandomItemStatsList.Count)
                        {
                            ItemInfoList[i].RandomStats = Settings.RandomItemStatsList[ItemInfoList[i].RandomStatsId];
                        }
                    }
                    count = reader.ReadInt32();
                    MonsterInfoList.Clear();
                    for (var i = 0; i < count; i++)
                        MonsterInfoList.Add(new MonsterInfo(reader));

                    count = reader.ReadInt32();
                    NPCInfoList.Clear();
                    for (var i = 0; i < count; i++)
                        NPCInfoList.Add(new NPCInfo(reader));

                    count = reader.ReadInt32();
                    QuestInfoList.Clear();
                    for (var i = 0; i < count; i++)
                        QuestInfoList.Add(new QuestInfo(reader));

                    DragonInfo = new DragonInfo(reader);
                    count = reader.ReadInt32();
                    for (var i = 0; i < count; i++)
                    {
                        var m = new MagicInfo(reader, LoadVersion, LoadCustomVersion);
                        if (!MagicExists(m.Spell))
                            MagicInfoList.Add(m);
                    }

                    FillMagicInfoList();
                    if (LoadVersion <= 70)
                        UpdateMagicInfo();

                    if (LoadVersion >= 63)
                    {
                        count = reader.ReadInt32();
                        GameShopList.Clear();
                        GameshopIndex = Math.Max(0, GameshopIndex);
                        for (var i = 0; i < count; i++)
                        {
                            var item = new GameShopItem(reader, LoadVersion, LoadCustomVersion);
                            // 先记下所有用过的编号，即使某个物品模板暂时缺失。
                            GameshopIndex = Math.Max(GameshopIndex, item.GIndex);
                            if (BindGameShop(item, editEnvir: false))
                            {
                                GameShopList.Add(item);
                            }
                        }

                        // 原购买记录仍对应首件。全部读完再分号，避免占用后面商品的原号。
                        var seen = new HashSet<int>();
                        foreach (var item in GameShopList)
                        {
                            if (seen.Add(item.GIndex)) continue;
                            if (!TryNextGameShopIndex(out int index))
                                throw new InvalidDataException($"{file} 商城商品编号已用完，无法分配新号。");
                            MessageQueue.Enqueue($"{file} 商城商品编号 {item.GIndex} 重复，首件保留原号，后续商品（物品编号 {item.ItemIndex}）改为 {index}。");
                            item.GIndex = index;
                        }
                    }

                    if (LoadVersion >= 66)
                    {
                        ConquestInfoList.Clear();
                        count = reader.ReadInt32();
                        for (var i = 0; i < count; i++)
                        {
                            ConquestInfoList.Add(new ConquestInfo(reader));
                        }
                    }

                    if (LoadVersion > 67)
                        RespawnTick = new RespawnTimer(reader);
                }
                CatchUpCounters();
                // 编辑库与运行库的物品实例不同，不能让旁路读库替换正在使用的建会材料。
                if (this == Main || this == Edit && !Main.Running) Settings.LinkGuildCreationItems(this);
                if (this == Main)
                    foreach (var mine in Settings.MineSetList) mine.ReloadDrops(this);
                return true;
            }
        }

        // 库里记的计数可能比现有的编号还小（换过库、手工加过），那样新建的会和老的撞编号，读档时认成老的那个。
        private void CatchUpCounters()
        {
            static int Top(int counter, IEnumerable<int> used) => Math.Max(counter, used.DefaultIfEmpty().Max());
            MapIndex = Top(MapIndex, MapInfoList.Select(x => x.Index));
            ItemIndex = Top(ItemIndex, ItemInfoList.Select(x => x.Index));
            MonsterIndex = Top(MonsterIndex, MonsterInfoList.Select(x => x.Index));
            NPCIndex = Top(NPCIndex, NPCInfoList.Select(x => x.Index));
            QuestIndex = Top(QuestIndex, QuestInfoList.Select(x => x.Index));
            ConquestIndex = Top(ConquestIndex, ConquestInfoList.Select(x => x.Index));
            RespawnIndex = Top(RespawnIndex, MapInfoList.SelectMany(map => map.Respawns).Select(x => x.RespawnIndex));
        }

        private void ReadAccountContents()
        {
            guildsLoaded = false;
            ForgetCompanions();
            //reset ranking
            for (var i = 0; i < RankClass.Count(); i++)
            {
                if (RankClass[i] != null)
                {
                    RankClass[i].Clear();
                }
                else
                {
                    RankClass[i] = new List<RankCharacterInfo>();
                }
            }

            RankTop.Clear();

            //转生/称号/时装/翅膀的角色数据（单独文件，见 RebirthTitle.cs）
            CharacterExtraStore.Load();
            ChatBanStore.Load();
            ScriptVars.Load(); //脚本持久变量（feature-script-vars，单独文件 Server.MirScriptVars.json）
            PlayerAttrSystem.LoadData(); //人物属性和自定义BUFF（claude/player-attr-buff，单独文件 Server.MirPlayerAttr.json）
            GomAdminRates.LoadData(); //个人和地图倍率（claude/gom-admin-rates，单独文件 Server.MirGomRates.json）
            NewStatSystem.ApplyDatabaseStats(); //新属性：把 NewStats.ini 的 [物品属性] [怪物属性] 套到数据库资料（claude/new-stats）

            lock (LoadLock)
            {
                GiftCodeRewards.ClearClaims();
                heldAuctions.Clear();
                heldMail.Clear();
                if (!DurableStore.ReadOnStartup(AccountPath, () => HasEntry(AccountPath)))
                    DurableStore.Write(AccountPath, WriteAccountContents, overwrite: false);

                using (var stream = DurableStore.OpenAccounts())
                using (var reader = new BinaryReader(stream))
                {
                    LoadVersion = reader.ReadInt32();
                    LoadCustomVersion = reader.ReadInt32();
                    DurableStore.CheckVersion(LoadVersion, LoadCustomVersion);
                    NextAccountID = reader.ReadInt32();
                    NextCharacterID = reader.ReadInt32();
                    NextUserItemID = reader.ReadUInt64();
                    ItemTooltipStore.Load(NextUserItemID);
                    if (LoadVersion > 98)
                        NextHeroID = reader.ReadInt32();

                    GuildCount = reader.ReadInt32();
                    if (GuildCount < 0) throw new InvalidDataException("行会数量无效");
                    NextGuildID = reader.ReadInt32();

                    int count;
                    GameshopLog.Clear();
                    HeroList.Clear();
                    if (LoadVersion > 102)
                    {
                        count = DurableStore.Count(reader);

                        for (var i = 0; i < count; i++)
                            HeroList.Add(new HeroInfo(reader, LoadVersion, LoadCustomVersion));
                    }

                    count = DurableStore.Count(reader);

                    AccountList.Clear();
                    CharacterList.Clear();

                    // 先读齐所有角色和资产。归档仅在真正开服、配套数据完整后执行。
                    for (var i = 0; i < count; i++)
                    {
                        var account = new AccountInfo(reader, keepArchived: true);
                        AccountList.Add(account);
                        CharacterList.AddRange(account.Characters);
                        if (LoadVersion > 98 && LoadVersion < 103)
                            account.Characters.ForEach(character => HeroList.AddRange(character.Heroes));
                    }

                    foreach (var auction in Auctions)
                    {
                        auction.SellerInfo?.AccountInfo?.Auctions.Remove(auction);
                    }

                    Auctions.Clear();

                    NextAuctionID = reader.ReadUInt64();

                    count = DurableStore.Count(reader);
                    for (var i = 0; i < count; i++)
                    {
                        var auction = new AuctionInfo(reader, LoadVersion, LoadCustomVersion);

                        bool linked = BindCharacter(auction);
                        if (!BindHeldItem(auction.Item))
                        {
                            RoleNotice($"交易 {auction.AuctionID} 的物品 {auction.Item.UniqueID}（模板 {auction.Item.ItemIndex}）或镶嵌物品找不到模板，已保留原记录并暂停结算。");
                            linked = false;
                        }
                        if (!linked)
                        {
                            heldAuctions.Add(auction);
                            continue;
                        }

                        Auctions.AddLast(auction);
                        auction.SellerInfo.AccountInfo.Auctions.AddLast(auction);
                    }

                    NextMailID = reader.ReadUInt64();

                    if (LoadVersion <= 80)
                    {
                        count = DurableStore.Count(reader);
                        for (var i = 0; i < count; i++)
                        {
                            var mail = new MailInfo(reader, LoadVersion, LoadCustomVersion);

                            mail.RecipientInfo = GetCharacterInfo(mail.RecipientIndex);

                            if (mail.RecipientInfo != null)
                            {
                                mail.RecipientInfo.Mail.Add(mail); //add to players inbox
                            }
                        }
                    }

                    if (LoadVersion >= 63)
                    {
                        var logCount = DurableStore.Count(reader);
                        for (var i = 0; i < logCount; i++)
                        {
                            GameshopLog.Add(reader.ReadInt32(), reader.ReadInt32());
                        }

                        if (ResetGS) ClearGameshopLog();
                    }

                    if (LoadVersion >= 68)
                    {
                        var saveCount = DurableStore.Count(reader);
                        for (var i = 0; i < saveCount; i++)
                        {
                            var saved = new RespawnSave(reader);
                            foreach (var respawn in SavedSpawns)
                            {
                                if (respawn.Info.RespawnIndex != saved.RespawnIndex) continue;

                                respawn.NextSpawnTick = saved.NextSpawnTick;

                                if (!saved.Spawned || respawn.Info.Count * SpawnMultiplier <= respawn.Count)
                                {
                                    continue;
                                }

                                var mobcount = respawn.Info.Count * SpawnMultiplier - respawn.Count;
                                for (var j = 0; j < mobcount; j++)
                                {
                                    respawn.Spawn();
                                }
                            }
                        }
                    }
                    GiftCodeRewards.ReadClaims(reader);
                    EtMailStorage.Read(reader, AccountList, heldMail);
                    DurableStore.End(reader);
                }
            }
        }

        public void LoadGuilds()
        {
            lock (LoadLock)
            {
                guildsLoaded = false;
                try
                {
                    if (GuildCount < 0) throw new InvalidDataException("行会数量无效。");
                    var roster = new List<GuildInfo>();
                    var used = new HashSet<int>();
                    for (int i = 0; i < GuildCount; ++i)
                    {
                        string path = Path.Combine(Settings.GuildPath, i + ".mgd");
                        if (!DurableStore.ReadOnStartup(path, () => HasEntry(path)))
                            throw new InvalidDataException($"缺少行会文件 {path}，保留原档。");
                        var guild = DurableStore.ReadFile(path, reader => new GuildInfo(reader));
                        if (!used.Add(guild.GuildIndex)) throw new InvalidDataException($"行会编号重复 {path}");
                        roster.Add(guild);
                    }
                    if (DurableStore.ReadOnStartup(Settings.GuildPath, () => HasEntry(Settings.GuildPath)))
                    {
                        foreach (string path in DurableStore.ReadOnStartup(Settings.GuildPath,
                            () => Directory.GetFiles(Settings.GuildPath, "*.mgd")))
                        {
                            // 上次提交后若有尚未来得及清理的旧尾号，只核验，不擅自删除或当作新行会。
                            if (DurableStore.Numbered(path, ".mgd") && (!int.TryParse(Path.GetFileNameWithoutExtension(path), out var i)
                                || i >= GuildCount || Path.GetFileNameWithoutExtension(path) != i.ToString()))
                                DurableStore.ReadFile(path, reader => new GuildInfo(reader));
                        }
                    }
                    if (roster.Any(g => g.RecoveredBlankName))
                    {
                        // 先保留所有原有名称，不能让补名抢占另一个行会的归属。
                        var taken = roster.Where(g => !g.RecoveredBlankName)
                            .Select(g => GuildNameKey(g.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var restored = new List<string>();
                        foreach (var guild in roster.Where(g => g.RecoveredBlankName))
                        {
                            string basis = guild.Name;
                            int suffix = 2;
                            while (!taken.Add(guild.Name)) guild.Name = $"{basis}-{suffix++}";
                            restored.Add($"行会编号 {guild.GuildIndex} 名称空白，已补为「{guild.Name}」，请核对。");
                        }
                        MessageQueue.NameWarning(string.Join(Environment.NewLine, restored));
                    }
                    GuildRefreshNeeded = false;
                    GuildList.Clear();
                    GuildList.AddRange(roster);
                    if (ReferenceEquals(this, Main))
                    {
                        Guilds.Clear();
                        var deleted = CharacterList.Where(role => role.Deleted).Select(role => role.Index).ToHashSet();
                        foreach (var guild in roster)
                        {
                            new GuildObject(guild);
                            if (deleted.Count == 0) continue;
                            foreach (var rank in guild.Ranks)
                            foreach (var member in rank.Members)
                                if (deleted.Contains(member.Id))
                                    MessageQueue.StartupWarning($"行会「{guild.Name}」的{(rank.Index == 0 ? "会长" : "会员")}「{member.Name}」" +
                                        $"（角色编号 {member.Id}）已删除，名单和财物保留原样，请管理员核对。");
                        }
                    }
                    lastGuildFileCount = GuildCount;
                    guildsLoaded = true;
                    Recovered(Area.行会);
                }
                catch (Exception error)
                {
                    accountState = ReadState.Failed;
                    Alarm(Area.行会, error is DurableStore.BlockedFileException blocked ? MarkerAlert(blocked)
                        : $"档案未完整读入，请恢复同批备份。{error.Message}");
                    throw;
                }
            }
        }

        public void LoadConquests()
        {
            lock (LoadLock)
            {
                Conquests.Clear();
                ConquestList.Clear();

                for (var i = 0; i < ConquestInfoList.Count; i++)
                {
                    ConquestObject newConquest;
                    ConquestGuildInfo conquestGuildInfo;
                    var tempMap = GetMap(ConquestInfoList[i].MapIndex);

                    if (tempMap == null) continue;

                    string castle = DurableStore.CastleFile(ConquestInfoList[i].Index);
                    if (DurableStore.ReadOnStartup(castle, () => HasEntry(castle)))
                    {
                        conquestGuildInfo = DurableStore.ReadFile(castle,
                            reader => new ConquestGuildInfo(reader) { Info = ConquestInfoList[i] });

                        newConquest = new ConquestObject(conquestGuildInfo)
                        {
                            ConquestMap = tempMap
                        };

                        for (var k = 0; k < Guilds.Count; k++)
                        {
                            if (conquestGuildInfo.Owner != Guilds[k].Guildindex) continue;
                            newConquest.Guild = Guilds[k];
                            Guilds[k].Conquest = newConquest;
                        }
                    }
                    else
                    {
                        conquestGuildInfo = new ConquestGuildInfo { Info = ConquestInfoList[i], NeedSave = true };
                        newConquest = new ConquestObject(conquestGuildInfo)
                        {
                            ConquestMap = tempMap
                        };
                    }

                    ConquestList.Add(conquestGuildInfo);
                    Conquests.Add(newConquest);
                    tempMap.Conquest.Add(newConquest);

                    newConquest.Bind();
                }
            }
        }

        private void LoadGTInfo()
        {
            foreach (var gt in GTMapList)
            {
                var Guild = GuildList.FirstOrDefault(x => x.GTIndex == gt.Index);
                if (Guild != null)
                {
                    gt.Owner = Guild.Name;
                    if (Guild.Ranks.Count > 0 && Guild.Ranks[0] != null && Guild.Ranks[0].Members.Count > 0 && Guild.Ranks[0].Members[0] != null)
                        gt.Leader = Guild.Ranks[0].Members[0].Name;
                    gt.Price = Guild.GTPrice; // 重启后还按原来的价挂着
                    gt.Key = Guild.GTKey;
                    gt.Days = (Now - Guild.GTRent).Days;
                }
            }
            if (ReferenceEquals(this, Main)) GuildWarStore.Load(this);
        }

        public void LoadDisabledChars()
        {
            DisabledCharNames.Clear();

            var path = Path.Combine(Settings.EnvirPath, "DisabledChars.txt");

            if (!File.Exists(path))
            {
                File.WriteAllText(path, "");
            }
            else
            {
                var lines = File.ReadAllLines(path);

                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith(";") || string.IsNullOrWhiteSpace(lines[i])) continue;
                    DisabledCharNames.Add(lines[i].ToUpper());
                }
            }
        }

        public void LoadLineMessages()
        {
            LineMessages.Clear();

            var path = Path.Combine(Settings.EnvirPath, "LineMessage.txt");

            if (!File.Exists(path))
            {
                File.WriteAllText(path, "");
            }
            else
            {
                var lines = File.ReadAllLines(path);

                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith(";") || string.IsNullOrWhiteSpace(lines[i])) continue;
                    LineMessages.Add(lines[i]);
                }
            }
        }

        private static bool PendingBid(AuctionInfo item) =>
            item.ItemType == MarketItemType.Auction && !item.Sold && !item.Expired && item.CurrentBuyerIndex > 0;

        internal byte MarketDeletionResult(CharacterInfo role)
        {
            // 寄售和拍卖的卖家用同账号就能领。摊位只认摊主，竞拍的退款和拍品只寄给出价人。
            if (role.AccountInfo.Auctions.Concat(heldAuctions).Any(item =>
                item.ItemType == MarketItemType.PersonalStall && item.SellerIndex == role.Index)) return 4;
            if (Auctions.Concat(heldAuctions).Any(item => PendingBid(item) && item.CurrentBuyerIndex == role.Index)) return 5;
            return 0;
        }

        private bool BindCharacter(AuctionInfo auction)
        {
            auction.SellerInfo = GetCharacterInfo(auction.SellerIndex);
            if (auction.CurrentBuyerIndex != 0)
                auction.CurrentBuyerInfo = GetCharacterInfo(auction.CurrentBuyerIndex);
            if (ReferenceEquals(this, Main))
            {
                if (auction.ItemType == MarketItemType.PersonalStall && auction.SellerInfo?.Deleted == true)
                    MessageQueue.StartupWarning($"摊主「{auction.SellerInfo.Name}」（角色编号 {auction.SellerIndex}）已删除，" +
                        $"挂单 {auction.AuctionID}、物品 {auction.Item.UniqueID} 保留原样，请管理员核对。");
                if (PendingBid(auction) && auction.CurrentBuyerInfo?.Deleted == true)
                    MessageQueue.StartupWarning($"出价人「{auction.CurrentBuyerInfo.Name}」（角色编号 {auction.CurrentBuyerIndex}）已删除，" +
                        $"拍卖 {auction.AuctionID}、物品 {auction.Item.UniqueID}、出价 {auction.CurrentBid} 金币，请管理员核对。");
            }
            if (auction.SellerInfo?.AccountInfo == null)
            {
                RoleNotice($"交易 {auction.AuctionID} 找不到卖家 {auction.SellerIndex}，已保留原记录并暂停结算。");
                return false;
            }
            if (auction.CurrentBuyerInfo == null && (auction.CurrentBuyerIndex != 0 ||
                auction.ItemType == MarketItemType.Auction && !auction.Sold && auction.CurrentBid > auction.Price))
            {
                RoleNotice($"交易 {auction.AuctionID} 找不到买家 {auction.CurrentBuyerIndex}，已保留原记录并暂停结算。");
                return false;
            }
            return true;
        }

        public void Start()
        {
            if (Running || _thread != null) return;
            accountState = ReadState.Reading;

            ScriptVisuals.Load();
            DropVisibility.Load();
            EtSpawnControl.SetPaused(false, false);
            MapParameters.Load();
            SafeZoneRewards.Load();
            GiftCodeRewards.Load();
            DuelArena.Load();
            Running = true;

            _thread = new Thread(WorkLoop) { IsBackground = true };
            try { _thread.Start(); }
            catch (Exception error)
            {
                Running = false;
                _thread = null;
                RuntimeGuard.Report("启动主循环", error);
                throw;
            }
        }

        public enum ConfigurationReload
        {
            PkRules, Rates, MainButtons, ExtraEquipment, NewStats, Strengthening, Dungeons, BossNotice, BossTimer, QFunction, QManage, QuestMission, RobotSchedules
        }

        private readonly ConcurrentQueue<ConfigurationReload> _configurationReloads = new();

        public void ReloadConfiguration(ConfigurationReload option) => _configurationReloads.Enqueue(option);

        private void ProcessConfigurationReloads()
        {
            while (_configurationReloads.TryDequeue(out var option))
            {
                try
                {
                    switch (option)
                    {
                        case ConfigurationReload.PkRules: PKRules.Load(); break;
                        case ConfigurationReload.Rates: GomAdminRates.Load(); break;
                        case ConfigurationReload.MainButtons: MainButtons.Load(); break;
                        case ConfigurationReload.ExtraEquipment: ExtraEquipConfig.Load(); break;
                        case ConfigurationReload.NewStats: NewStatSystem.Reload(); break;
                        case ConfigurationReload.Strengthening: StrengthenSystem.Load(); break;
                        case ConfigurationReload.Dungeons: DungeonSystem.Load(); break;
                        case ConfigurationReload.BossNotice: BossNotice.LoadConfig(); break;
                        case ConfigurationReload.BossTimer: BossTimer.LoadConfig(); break;
                        case ConfigurationReload.QManage:
                            DefaultNPC.ReloadLoginPage();
                            MessageQueue.Enqueue("QManage 登录脚本已重读。");
                            break;
                        case ConfigurationReload.QFunction:
                            DefaultNPC.ReloadFunctionPages();
                            MessageQueue.Enqueue("QFunction 功能脚本已重读。");
                            break;
                        case ConfigurationReload.RobotSchedules:
                            _robotSchedules.Reload(RobotNPC, Now);
                            MessageQueue.Enqueue("Robot 定时脚本已重读。");
                            break;
                        case ConfigurationReload.QuestMission:
                            QuestMissionNPC.ReloadQuestMission();
                            MessageQueue.Enqueue("QMission 任务脚本已重读。");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue($"重读设置失败（{option}）：{ex.Message}");
                }
            }
        }

        public bool NetworkListening => Running && _listener?.Server.IsBound == true;

        public (string Game, string Status) GetActiveEndpoints() => (DescribeEndpoint(_listener), DescribeEndpoint(_StatusPort));

        private static string DescribeEndpoint(TcpListener listener)
        {
            try { return listener?.Server?.LocalEndPoint?.ToString() ?? "未监听"; }
            catch (SocketException) { return "未监听"; }
            catch (ObjectDisposedException) { return "未监听"; }
        }

        private void SignalStop()
        {
            Running = false;
            lock (_locker) Monitor.PulseAll(_locker);
            for (var i = 1; i < MobThreading.Length; i++)
            {
                var worker = MobThreading[i];
                if (worker == null || !worker.IsAlive || worker == Thread.CurrentThread) continue;
                RuntimeGuard.Run("通知怪物线程停止", worker, static t => t.Interrupt());
            }
        }

        public void Stop()
        {
            SignalStop();
            var worker = _thread;
            if (worker != null && worker != Thread.CurrentThread && worker.IsAlive)
                worker.Join();
        }

        public void Reboot()
        {
            new Thread(() =>
            {
                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ServerRebooting));
                Stop();
                Start();
            }).Start();
        }

        public void UpdateIPBlock(string ipAddress, TimeSpan value)
        {
            lock (Connections) IPBlocks[ipAddress] = Now.Add(value);
        }

        private void StartEnvir()
        {
            GomMirrorMaps.Reset();
            Players.Clear();
            StartPoints.Clear();
            StartItems.Clear();
            MapList.Clear();
            NPCs.Clear();
            Scripts.Clear();
            DefaultNPC = MonsterNPC = RobotNPC = QuestMissionNPC = null;
            Robot.Clear();
            GTMapList.Clear();
            GameshopLog.Clear();
            CustomCommands.Clear();
            Heroes.Clear();
            MonsterCount = 0;

            if (!LoadDB()) throw new InvalidDataException($"无法读取 {DatabasePath}，请恢复备份。");
            MapRestrictions.Load(this);
            // 地图加载有自己的容错，开服前先独立检查，避免把存档问题当成单张地图错误。
            CheckRegionalData();
            CrossSiege.Load();
            ItemNameColors.Load(this);
            CustomEquipmentSets.Bind(); //套装里的物品名对上数据库（claude/custom-equipment-sets）

            BuffInfoList.Clear();
            foreach (var buff in BuffInfo.Load())
            {
                BuffInfoList.Add(buff);
            }

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.BuffsLoaded), BuffInfoList.Count));

            RecipeInfoList.Clear();
            foreach (var recipe in Directory.GetFiles(Settings.RecipePath, "*.txt")
                         .Select(path => Path.GetFileNameWithoutExtension(path))
                         .ToArray())
            {
                var info = new RecipeInfo(recipe);
                if (info.Problem == null) RecipeInfoList.Add(info);
                else MessageQueue.Enqueue($"配方 {recipe}.txt 没有加载：{info.Problem}");
            }

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RecipesLoaded), RecipeInfoList.Count));

            for (var i = 0; i < MapInfoList.Count; i++)
            {
                // Call CreateMap(), which adds the map to Envir.MapList
                MapInfoList[i].CreateMap();

                // Fetch the created map from Envir.MapList
                Map map = MapList.FirstOrDefault(m => m.Info == MapInfoList[i]);

                if (map != null)
                {
                    if (MapInfoList[i].GT)
                    {
                        GTMap gt = GTMapList.FirstOrDefault(x => x.Index == MapInfoList[i].GTIndex);
                        if (gt != null)
                        {
                            gt.Maps.Add(map);
                        }
                        else
                        {
                            var GT = new GTMap()
                            {
                                Index = MapInfoList[i].GTIndex,
                                Name = MapInfoList[i].GameTitle,
                                Price = Settings.BuyGTGold,
                                Days = 0,
                                Begin = 0,
                                Leader = "None",
                                Owner = "None",
                            };
                            GT.Maps.Add(map);

                            GTMapList.Add(GT);
                        }
                    }
                }
            }

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.MapsLoaded), MapInfoList.Count));

            for (var i = 0; i < ItemInfoList.Count; i++)
            {
                if (ItemInfoList[i].StartItem)
                {
                    StartItems.Add(ItemInfoList[i]);
                }
            }

            ReloadDrops();

            LoadDisabledChars();
            LoadLineMessages();

            if (DragonInfo.Enabled)
            {
                DragonSystem = new Dragon(DragonInfo);
                if (DragonSystem != null)
                {
                    if (DragonSystem.Load()) DragonSystem.Info.LoadDrops();
                }

                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DragonLoaded));
            }

            DefaultNPC = NPCScript.GetOrAdd((uint)Random.Next(1000000, 1999999), Settings.DefaultNPCFilename, NPCScriptType.AutoPlayer);
            MonsterNPC = NPCScript.GetOrAdd((uint)Random.Next(2000000, 2999999), Settings.MonsterNPCFilename, NPCScriptType.AutoMonster);
            RobotNPC = NPCScript.GetOrAdd((uint)Random.Next(3000000, 3999999), Settings.RobotNPCFilename, NPCScriptType.Robot);
            try { _robotSchedules.Reload(RobotNPC, Now); }
            catch (Exception error) { MessageQueue.Enqueue($"读取 Robot 定时脚本失败：{error.Message}"); }
            QuestMissionNPC = NPCScript.GetOrAdd(DefaultNPC.LoadedObjectID, "Market_Def/QMission-0", NPCScriptType.QuestMission);
            try { QuestMissionNPC.ReloadQuestMission(); }
            catch (Exception error) { MessageQueue.Enqueue($"读取 QMission 任务脚本失败：{error.Message}"); }

            DynamicNpcRoutes.Start();
            ScriptExternalData.Start();
            GameValidation.Load();

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.EnvirStarted));           

        }

        
        private void StartNetwork()
        {
            lock (Connections) Connections.Clear();

            ReadAccounts(true);
            RuntimeGuard.Run("统计物品记录", this, static world => world.ReportItemRecords());
            DurableStore.CleanInterruptedWrites();

            _listener = new TcpListener(IPAddress.Parse(Settings.IPAddress), Settings.Port);
            _listener.Start();
            _listener.BeginAcceptTcpClient(Connection, null);

            if (StatusPortEnabled)
            {
                //状态端口给登录器看人数用，开不起来不影响开服
                try
                {
                    _StatusPort = new TcpListener(IPAddress.Parse(Settings.IPAddress), 3000);
                    _StatusPort.Start();
                    _StatusPort.BeginAcceptTcpClient(StatusConnection, null);
                }
                catch (SocketException error)
                {
                    _StatusPort = null;
                    MessageQueue.Enqueue($"【状态端口】3000 端口没有开起来（{error.SocketErrorCode}），登录器看不到在线人数，游戏照常开服。");
                }
            }

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NetworkStarted));
        }

        private void ShutdownStep(string name, Action step)
        {
            try { step(); }
            catch (Exception error) { Alarm(Area.停服, name + "失败，继续执行其他收尾步骤", error); }
        }

        private void StopEnvir()
        {
            ShutdownStep("动态路线", DynamicNpcRoutes.Stop);
            ShutdownStep("外部脚本数据", ScriptExternalData.Stop);
            ShutdownStep("M2操作", CancelMainLoopJobs);
            ShutdownStep("重载请求", CancelDatabaseReload);
            ShutdownStep("城堡请求", CancelCastleOverview);
            ShutdownStep("账户请求", CancelM2Balances);
            ShutdownStep("跨服节点", CrossSiege.ReleaseNode);

            MapList.Clear();
            StartPoints.Clear();
            StartItems.Clear();
            ClearObjects();
            Players.Clear();
            Heroes.Clear();
            GTMapList.Clear();

            CleanUp();

            GC.Collect();

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.EnvirStopped));
        }
        private void StopNetwork()
        {
            ShutdownStep("停止接收登录", () => _listener?.Stop());
            lock (Connections)
            {
                foreach (var connection in Connections.ToArray())
                    RuntimeGuard.Run("通知玩家下线", connection, static c => c.SendDisconnect(0));
            }

            if (StatusPortEnabled)
            {
                ShutdownStep("停止接收状态", () => _StatusPort?.Stop());
                foreach (var connection in StatusConnections.ToArray())
                    RuntimeGuard.Run("通知状态连接断开", connection, static c => c.SendDisconnect());
            }

            var expire = Time + 5000;

            while (Connections.Count != 0 && Stopwatch.ElapsedMilliseconds < expire)
            {
                Time = Stopwatch.ElapsedMilliseconds;

                for (var i = Connections.Count - 1; i >= 0; i--)
                    ProcessConnection(Connections[i]);

                Thread.Sleep(1);
            }


            foreach (var connection in Connections.ToArray())
                RuntimeGuard.Run("关闭剩余连接", connection, static c => c.Disconnect(0));
            lock (Connections) Connections.Clear();

            expire = Time + 10000;
            while (StatusConnections.Count != 0 && Stopwatch.ElapsedMilliseconds < expire)
            {
                Time = Stopwatch.ElapsedMilliseconds;

                for (var i = StatusConnections.Count - 1; i >= 0; i--)
                    ProcessStatus(StatusConnections[i]);

                Thread.Sleep(1);
            }


            StatusConnections.Clear();
            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NetworkStopped));
        }

        private void CleanUp()
        {
            int overfull = 0, spare = 0, parcels = 0;
            for (var i = 0; i < CharacterList.Count; i++)
            {
                var info = CharacterList[i];

                if (info.Deleted)
                {
                    if (info.Mentor != 0)
                    {
                        var mentor = Partner(info, mentor: true);
                        if (mentor?.Mentor == info.Index)
                        {
                            mentor.Mentor = 0;
                            mentor.MentorExp = 0;
                            mentor.IsMentor = false;
                        }
                        info.Mentor = 0;
                        info.MentorExp = 0;
                        info.IsMentor = false;
                    }
                    if (info.Married != 0)
                    {
                        var lover = Partner(info, mentor: false);
                        info.Married = 0;
                        info.MarriedDate = Now;
                        if (lover?.Married == info.Index)
                        {
                            lover.Married = 0;
                            lover.MarriedDate = Now;
                            if (lover.Equipment[(int)EquipmentSlot.RingL] is { } ring)
                                ring.WeddingRing = -1;
                        }
                    }
                }

                if (info.Mail.Count > Settings.MailCapacity)
                {
                    // 只统计，不删信
                    overfull++;
                    int old = info.Mail.Count - (int)Settings.MailCapacity;
                    spare += info.Mail.Take(old).Count(mail => mail.Opened && !mail.Locked && !mail.Parcel);
                    parcels += info.Mail.Take(old).Count(mail => mail.Parcel);
                }
            }
            if (overfull > 0)
                MessageQueue.Enqueue($"邮件核对：{overfull} 个角色的邮件超过 {Settings.MailCapacity} 封。超出的旧信里，看过、没锁、没附件的有 {spare} 封，还有附件没领的有 {parcels} 封。这里只统计，没有删信。");
        }

        private void Connection(IAsyncResult result)
        {
            try
            {
                if (!Running || !_listener.Server.IsBound) return;
            }
            catch (Exception e)
            {
                MessageQueue.Enqueue(e.ToString());
            }

            try
            {
                var client = _listener.EndAcceptTcpClient(result);
                bool attached = false;
                try { attached = TryAttachConnection(client); }
                finally { if (!attached) client.Dispose(); }
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue(ex);
            }
            finally
            {
                if (Running && _listener.Server.IsBound)
                    _listener.BeginAcceptTcpClient(Connection, null);
            }
        }

        private void StatusConnection(IAsyncResult result)
        {
            if (!Running || !_StatusPort.Server.IsBound) return;

            try
            {
                var tempTcpClient = _StatusPort.EndAcceptTcpClient(result);
                lock (StatusConnections)
                    StatusConnections.Add(new MirStatusConnection(tempTcpClient));
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue(ex);
            }
            finally
            {
                while (StatusConnections.Count >= 5) //dont allow to many status port connections it's just an abuse thing
                    Thread.Sleep(1);

                if (Running && _StatusPort.Server.IsBound)
                    _StatusPort.BeginAcceptTcpClient(StatusConnection, null);
            }
        }

        // 调用方持有 AccountLock，检查和写入以同一次创建结果为准。
        private MirConnectionLog RecentCreations(string address)
        {
            var log = ConnectionLogs.GetOrAdd(address, key => new MirConnectionLog { IPAddress = key });
            long cutoff = Time - 60L * 60 * 1000;
            log.AccountsMade.RemoveAll(t => t <= cutoff);
            log.CharactersMade.RemoveAll(t => t <= cutoff);
            return log;
        }

        public void NewAccount(ClientPackets.NewAccount p, MirConnection c)
        {
            if (!Settings.AllowNewAccount)
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 0 });
                return;
            }


            if (!AccountIDReg.IsMatch(p.AccountID))
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 1 });
                return;
            }

            if (!PasswordReg.IsMatch(p.Password))
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 2 });
                return;
            }
            if (!string.IsNullOrWhiteSpace(p.EMailAddress) && !EMailReg.IsMatch(p.EMailAddress) ||
                p.EMailAddress.Length > 50)
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 3 });
                return;
            }

            if (!string.IsNullOrWhiteSpace(p.UserName) && p.UserName.Length > 20)
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 4 });
                return;
            }

            if (!string.IsNullOrWhiteSpace(p.SecretQuestion) && p.SecretQuestion.Length > 30)
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 5 });
                return;
            }

            if (!string.IsNullOrWhiteSpace(p.SecretAnswer) && p.SecretAnswer.Length > 30)
            {
                c.Enqueue(new ServerPackets.NewAccount { Result = 6 });
                return;
            }

            lock (AccountLock)
            {
                if (AccountExists(p.AccountID))
                {
                    c.Enqueue(new ServerPackets.NewAccount { Result = 7 });
                    return;
                }

                var creations = RecentCreations(c.IPAddress);
                if (creations.AccountsMade.Count >= 3)
                {
                    c.Enqueue(new ServerPackets.NewAccount { Result = 9 });
                    return;
                }
                AccountList.Add(new AccountInfo(p) { Index = ++NextAccountID, CreationIP = c.IPAddress });
                creations.AccountsMade.Add(Time);
                c.Enqueue(new ServerPackets.NewAccount { Result = 8 });
            }
        }

        public int HTTPNewAccount(ClientPackets.NewAccount p, string ip)
        {
            if (!Settings.AllowNewAccount)
            {
                return 0;
            }

            if (!AccountIDReg.IsMatch(p.AccountID))
            {
                return 1;
            }

            if (!PasswordReg.IsMatch(p.Password))
            {
                return 2;
            }
            if (!string.IsNullOrWhiteSpace(p.EMailAddress) && !EMailReg.IsMatch(p.EMailAddress) ||
                p.EMailAddress.Length > 50)
            {
                return 3;
            }

            if (!string.IsNullOrWhiteSpace(p.UserName) && p.UserName.Length > 20)
            {
                return 4;
            }

            if (!string.IsNullOrWhiteSpace(p.SecretQuestion) && p.SecretQuestion.Length > 30)
            {
                return 5;
            }

            if (!string.IsNullOrWhiteSpace(p.SecretAnswer) && p.SecretAnswer.Length > 30)
            {
                return 6;
            }

            lock (AccountLock)
            {
                if (AccountExists(p.AccountID))
                {
                    return 7;
                }

                AccountList.Add(new AccountInfo(p) { Index = ++NextAccountID, CreationIP = ip });
                return 8;
            }
        }

        private enum AccessCheck { Allowed, Denied, Blocked, NewlyBlocked }

        private AccessCheck CheckAccountAccess(AccountInfo account, string supplied, string replacement = null)
        {
            lock (account)
            {
                if (account.Banned)
                {
                    if (account.ExpiryDate > Now) return AccessCheck.Blocked;
                    account.Banned = false;
                    account.WrongPasswordCount = 0;
                }
                account.BanReason = string.Empty;
                account.ExpiryDate = DateTime.MinValue;

                if (string.CompareOrdinal(account.Password, Utils.Crypto.HashPassword(supplied, account.Salt)) != 0)
                {
                    // 延续原登录阈值，达到限制时结束本轮计数。
                    if (++account.WrongPasswordCount < 6) return AccessCheck.Denied;
                    account.WrongPasswordCount = 0;
                    account.Banned = true;
                    account.BanReason = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TooManyWrongLoginAttempts);
                    account.ExpiryDate = Now.AddMinutes(2);
                    return AccessCheck.NewlyBlocked;
                }

                account.WrongPasswordCount = 0;
                if (replacement != null)
                {
                    account.Password = replacement;
                    account.RequirePasswordChange = false;
                }
                return AccessCheck.Allowed;
            }
        }

        public void ChangePassword(ClientPackets.ChangePassword p, MirConnection c)
        {
            if (!Settings.AllowChangePassword)
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 0 });
                return;
            }

            if (!AccountIDReg.IsMatch(p.AccountID))
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 1 });
                return;
            }

            if (!PasswordReg.IsMatch(p.CurrentPassword))
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 2 });
                return;
            }

            if (!PasswordReg.IsMatch(p.NewPassword))
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 3 });
                return;
            }

            var account = GetAccount(p.AccountID);

            if (account == null)
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 4 });
                return;
            }

            var status = CheckAccountAccess(account, p.CurrentPassword, p.NewPassword);
            if (status is AccessCheck.Blocked or AccessCheck.NewlyBlocked)
            {
                c.Enqueue(new ServerPackets.ChangePasswordBanned { Reason = account.BanReason, ExpiryDate = account.ExpiryDate });
                return;
            }
            if (status != AccessCheck.Allowed)
            {
                c.Enqueue(new ServerPackets.ChangePassword { Result = 5 });
                return;
            }
            c.Enqueue(new ServerPackets.ChangePassword { Result = 6 });
        }
        public void Login(ClientPackets.Login p, MirConnection c)
        {
            if (!Settings.AllowLogin)
            {
                c.Enqueue(new ServerPackets.Login { Result = 0 });
                return;
            }

            if (!AccountIDReg.IsMatch(p.AccountID))
            {
                M2ConsoleOptions.LoginRejected();
                c.Enqueue(new ServerPackets.Login { Result = 1 });
                return;
            }

            if (!PasswordReg.IsMatch(p.Password))
            {
                M2ConsoleOptions.LoginRejected();
                c.Enqueue(new ServerPackets.Login { Result = 2 });
                return;
            }
            var account = GetAccount(p.AccountID);

            if (account == null)
            {
                M2ConsoleOptions.LoginRejected();
                c.Enqueue(new ServerPackets.Login { Result = 3 });
                return;
            }

            var status = CheckAccountAccess(account, p.Password);
            if (status != AccessCheck.Allowed)
            {
                M2ConsoleOptions.LoginRejected();
                if (status == AccessCheck.Denied)
                    c.Enqueue(new ServerPackets.Login { Result = 4 });
                else
                    c.Enqueue(new ServerPackets.LoginBanned { Reason = account.BanReason, ExpiryDate = account.ExpiryDate });
                return;
            }

            if (account.RequirePasswordChange)
            {
                c.Enqueue(new ServerPackets.Login { Result = 5 });
                return;
            }

            if (c.ReservedSlot && !account.AdminAccount && ServerFull)
            {
                c.SendDisconnect(5); //多出来的一个位置留给管理员
                return;
            }

            lock (AccountLock)
            {
                account.Connection?.SendDisconnect(1);

                account.Connection = c;
            }

            c.Account = account;
            c.Stage = GameStage.Select;

            account.LastDate = Now;
            account.LastIP = c.IPAddress;

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.UserLoggedIn), account.Connection.SessionID, account.Connection.IPAddress));
            c.Enqueue(new ServerPackets.LoginSuccess { Characters = account.GetSelectInfo() });
        }

        public int HTTPLogin(string AccountID, string Password)
        {
            if (!Settings.AllowLogin)
            {
                return 0;
            }

            if (!AccountIDReg.IsMatch(AccountID))
            {
                return 1;
            }

            if (!PasswordReg.IsMatch(Password))
            {
                return 2;
            }

            var account = GetAccount(AccountID);

            if (account == null)
            {
                return 3;
            }

            return CheckAccountAccess(account, Password) switch
            {
                AccessCheck.Blocked => 4,
                AccessCheck.NewlyBlocked => 5,
                AccessCheck.Denied => 6,
                AccessCheck.Allowed => 7,
                _ => throw new InvalidOperationException("账号校验状态无效")
            };
        }

        public void NewCharacter(ClientPackets.NewCharacter p, MirConnection c, bool IsGm)
        {
            if (!Settings.AllowNewCharacter)
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 0 });
                return;
            }

            if (!CharacterReg.IsMatch(p.Name))
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 1 });
                return;
            }

            if (!IsGm && DisabledCharNames.Contains(p.Name.ToUpper()))
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 1 });
                return;
            }

            if (p.Gender != MirGender.Male && p.Gender != MirGender.Female)
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 2 });
                return;
            }

            if (p.Class != MirClass.Warrior && p.Class != MirClass.Wizard && p.Class != MirClass.Taoist &&
                p.Class != MirClass.Assassin && p.Class != MirClass.Archer)
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 3 });
                return;
            }

            if (p.Class == MirClass.Assassin && !Settings.AllowCreateAssassin ||
                p.Class == MirClass.Archer && !Settings.AllowCreateArcher)
            {
                c.Enqueue(new ServerPackets.NewCharacter { Result = 3 });
                return;
            }

            lock (AccountLock)
            {
                if (!c.Account.HasFreeCharacterSlot)
                {
                    c.Enqueue(new ServerPackets.NewCharacter { Result = 4 });
                    return;
                }

                if (CharacterExists(p.Name))
                {
                    c.Enqueue(new ServerPackets.NewCharacter { Result = 5 });
                    return;
                }

                var creations = RecentCreations(c.IPAddress);
                if (creations.CharactersMade.Count >= 5)
                {
                    c.Enqueue(new ServerPackets.NewCharacter { Result = 6 });
                    return;
                }

                int next = AllocateCharacterIndex();
                if (next == 0)
                {
                    c.Enqueue(new ServerPackets.NewCharacter { Result = 3 });
                    return;
                }
                var info = new CharacterInfo(p, c) { Index = next, AccountInfo = c.Account };

                c.Account.Characters.Add(info);
                CharacterList.Add(info);
                creations.CharactersMade.Add(Time);

                c.Enqueue(new ServerPackets.NewCharacterSuccess { CharInfo = info.ToSelectInfo() });
            }
        }

        public bool CanCreateHero(ClientPackets.NewHero p, MirConnection c, bool IsGm)
        {
            if (!Settings.AllowNewHero)
            {
                c.Enqueue(new S.NewHero { Result = 0 });
                return false;
            }

            if (!CharacterReg.IsMatch(p.Name))
            {
                c.Enqueue(new S.NewHero { Result = 1 });
                return false;
            }

            if (!IsGm && DisabledCharNames.Contains(p.Name.ToUpper()))
            {
                c.Enqueue(new S.NewHero { Result = 1 });
                return false;
            }

            if (p.Gender != MirGender.Male && p.Gender != MirGender.Female)
            {
                c.Enqueue(new S.NewHero { Result = 2 });
                return false;
            }

            if (p.Class != MirClass.Warrior && p.Class != MirClass.Wizard && p.Class != MirClass.Taoist && p.Class != MirClass.Assassin && p.Class != MirClass.Archer)
            {
                c.Enqueue(new S.NewHero { Result = 3 });
                return false;
            }

            if (p.Class == MirClass.Warrior && !Settings.Hero_CanCreateClass[0] || p.Class == MirClass.Wizard && !Settings.Hero_CanCreateClass[1] || p.Class == MirClass.Taoist && !Settings.Hero_CanCreateClass[2] || p.Class == MirClass.Assassin && !Settings.Hero_CanCreateClass[3] || p.Class == MirClass.Archer && !Settings.Hero_CanCreateClass[4])
            {
                c.Enqueue(new S.NewHero { Result = 3 });
                return false;
            }

            lock (AccountLock)
            {
                if (CharacterExists(p.Name))
                {
                    c.Enqueue(new S.NewHero { Result = 5 });
                    return false;
                }
            }

            return true;
        }

        public bool AccountExists(string accountID)
        {
            for (var i = 0; i < AccountList.Count; i++)
                if (string.Compare(AccountList[i].AccountID, accountID, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;

            return false;
        }

        public bool CharacterExists(string name)
        {
            for (var i = 0; i < CharacterList.Count; i++)
                if (string.Compare(CharacterList[i].Name, name, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;

            return false;
        }

        public List<CharacterInfo> MatchPlayer(string PlayerID, bool match = false)
        {
            if (string.IsNullOrEmpty(PlayerID)) return new List<CharacterInfo>(CharacterList);

            List<CharacterInfo> list = new List<CharacterInfo>();

            for (int i = 0; i < CharacterList.Count; i++)
            {
                if (match)
                {
                    if (CharacterList[i].Name.Equals(PlayerID, StringComparison.OrdinalIgnoreCase))
                        list.Add(CharacterList[i]);
                }
                else
                {
                    if (CharacterList[i].Name.IndexOf(PlayerID, StringComparison.OrdinalIgnoreCase) >= 0)
                        list.Add(CharacterList[i]);
                }
            }

            return list;
        }
        public List<CharacterInfo> MatchPlayerbyItem(string itemIdentifier, bool match = false)
        {
            List<CharacterInfo> list = new List<CharacterInfo>();

            bool isNumeric = ulong.TryParse(itemIdentifier, out ulong itemId);

            for (int i = 0; i < CharacterList.Count; i++)
            {
                if (match)
                {
                    foreach (var item in CharacterList[i].Inventory)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase) || item.Info.BaseName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase)))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].AccountInfo.Storage)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase) || item.Info.BaseName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase)))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].QuestInventory)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase) || item.Info.BaseName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase)))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].Equipment)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase) || item.Info.BaseName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase)))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var mail in CharacterList[i].Mail)
                        foreach (var item in mail.Items)
                            if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase) || item.Info.BaseName.Equals(itemIdentifier, StringComparison.OrdinalIgnoreCase)))) && !list.Contains(CharacterList[i]))
                                list.Add(CharacterList[i]);
                }
                else
                {
                    foreach (var item in CharacterList[i].Inventory)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0 || item.Info.BaseName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].QuestInventory)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0 || item.Info.BaseName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].Equipment)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0 || item.Info.BaseName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);

                    foreach (var item in CharacterList[i].AccountInfo.Storage)
                        if (item != null && ((isNumeric && item.UniqueID == itemId) || (!isNumeric && (item.FriendlyName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0 || item.Info.BaseName.IndexOf(itemIdentifier, StringComparison.OrdinalIgnoreCase) >= 0))) && !list.Contains(CharacterList[i]))
                            list.Add(CharacterList[i]);
                }
            }

            return list;
        }

        public AccountInfo GetAccount(string accountID)
        {
            for (var i = 0; i < AccountList.Count; i++)
                if (string.Compare(AccountList[i].AccountID, accountID, StringComparison.OrdinalIgnoreCase) == 0)
                    return AccountList[i];

            return null;
        }

        public AccountInfo GetAccountByCharacter(string name)
        {
            for (var i = 0; i < AccountList.Count; i++)
            {
                for (int j = 0; j < AccountList[i].Characters.Count; j++)
                {
                    if (string.Compare(AccountList[i].Characters[j].Name, name, StringComparison.OrdinalIgnoreCase) == 0)
                        return AccountList[i];
                }
            }

            return null;
        }

        public List<AccountInfo> MatchAccounts(string accountID, bool match = false)
        {
            if (string.IsNullOrEmpty(accountID)) return new List<AccountInfo>(AccountList);

            var list = new List<AccountInfo>();

            for (var i = 0; i < AccountList.Count; i++)
            {
                if (match)
                {
                    if (AccountList[i].AccountID.Equals(accountID, StringComparison.OrdinalIgnoreCase))
                        list.Add(AccountList[i]);
                }
                else
                {
                    if (AccountList[i].AccountID.IndexOf(accountID, StringComparison.OrdinalIgnoreCase) >= 0)
                        list.Add(AccountList[i]);
                }
            }

            return list;
        }

        public List<AccountInfo> MatchAccountsByPlayer(string playerName, bool match = false)
        {
            if (string.IsNullOrEmpty(playerName)) return new List<AccountInfo>(AccountList);

            var list = new List<AccountInfo>();

            for (var i = 0; i < AccountList.Count; i++)
            {
                for (var j = 0; j < AccountList[i].Characters.Count; j++)
                {
                    if (match)
                    {
                        if (AccountList[i].Characters[j].Name.Equals(playerName, StringComparison.OrdinalIgnoreCase))
                            list.Add(AccountList[i]);
                    }
                    else
                    {
                        if (AccountList[i].Characters[j].Name.IndexOf(playerName, StringComparison.OrdinalIgnoreCase) >= 0)
                            list.Add(AccountList[i]);
                    }
                }
            }

            return list;
        }

        public List<AccountInfo> MatchAccountsByIP(string ipAddress, bool matchLastIP = false, bool match = false)
        {
            if (string.IsNullOrEmpty(ipAddress)) return new List<AccountInfo>(AccountList);

            var list = new List<AccountInfo>();

            for (var i = 0; i < AccountList.Count; i++)
            {
                string ipToMatch = matchLastIP ? AccountList[i].LastIP : AccountList[i].CreationIP;

                if (match)
                {
                    if (ipToMatch.Equals(ipAddress, StringComparison.OrdinalIgnoreCase))
                        list.Add(AccountList[i]);
                }
                else
                {
                    if (ipToMatch.IndexOf(ipAddress, StringComparison.OrdinalIgnoreCase) >= 0)
                        list.Add(AccountList[i]);
                }
            }

            return list;
        }


        public void CreateAccountInfo()
        {
            AccountList.Add(new AccountInfo { Index = ++NextAccountID });
        }
        public void CreateMapInfo()
        {
            MapInfoList.Add(new MapInfo { Index = ++MapIndex });
        }
        public void CreateItemInfo(ItemType type = ItemType.Nothing)
        {
            ItemInfoList.Add(new ItemInfo { Index = ++ItemIndex, Type = type, RandomStatsId = 255 });
        }
        public void CreateMonsterInfo()
        {
            MonsterInfoList.Add(new MonsterInfo { Index = ++MonsterIndex });
        }
        public void CreateNPCInfo()
        {
            NPCInfoList.Add(new NPCInfo { Index = ++NPCIndex });
        }
        public void CreateQuestInfo()
        {
            QuestInfoList.Add(new QuestInfo { Index = ++QuestIndex });
        }

        public bool TryNextGameShopIndex(out int index)
        {
            if (GameshopIndex == int.MaxValue)
            {
                index = 0;
                MessageQueue.Enqueue("商城商品编号已用完，不能再添加商品。");
                return false;
            }
            index = ++GameshopIndex;
            return true;
        }

        public void AddToGameShop(ItemInfo Info)
        {
            if (!TryNextGameShopIndex(out int index)) return;
            GameShopList.Add(new GameShopItem
            {
                GIndex = index,
                GoldPrice = (uint)(1000 * Settings.CredxGold),
                CreditPrice = 1000,
                ItemIndex = Info.Index,
                Info = Info,
                Date = Now,
                Class = "All",
                Category = Info.Type.ToString()
            });
        }

        public void Remove(MapInfo info)
        {
            MapInfoList.Remove(info);
            //Desync all objects\
        }
        public void Remove(ItemInfo info)
        {
            ItemInfoList.Remove(info);
        }
        public void Remove(MonsterInfo info)
        {
            MonsterInfoList.Remove(info);
            //Desync all objects\
        }
        public void Remove(NPCInfo info)
        {
            NPCInfoList.Remove(info);
            //Desync all objects\
        }
        public void Remove(QuestInfo info)
        {
            QuestInfoList.Remove(info);
            //Desync all objects\
        }

        public void Remove(GameShopItem info)
        {
            // 卖光了也不从头编号：购买记录按编号记，重头来会算到新商品头上。
            GameShopList.Remove(info);

            //Desync all objects\
        }

        public UserItem CreateFreshItem(ItemInfo info)
        {
            var item = new UserItem(info)
            {
                UniqueID = Interlocked.Increment(ref NextUserItemID),
                CurrentDura = info.Durability,
                MaxDura = info.Durability
            };

            UpdateItemExpiry(item);

            return item;
        }
        public List<UserItem> CreateFreshItemStacks(ItemInfo info, int count)
        {
            var items = new List<UserItem>();
            if (info.StackSize == 0) return items;

            while (count > 0)
            {
                UserItem item = CreateFreshItem(info);
                item.Count = (ushort)Math.Min(info.StackSize, count);
                items.Add(item);
                count -= item.Count;
            }

            return items;
        }

        public UserItem CreateDropItem(int index)
        {
            return CreateDropItem(GetItemInfo(index));
        }
        public UserItem CreateDropItem(ItemInfo info) => CreateDropItem(info, null);

        public UserItem CreateDropItem(ItemInfo info, EquipmentElementRules.Source? origin)
        {
            if (info == null) return null;

            var item = new UserItem(info)
            {
                UniqueID = Interlocked.Increment(ref NextUserItemID),
                MaxDura = info.Durability,
                CurrentDura = info is { Type: ItemType.Scroll, Shape: ItemInfo.RandomStoneShape }
                    ? info.Durability : (ushort)Math.Min(info.Durability, Random.Next(info.Durability) + 1000)
            };

            UpgradeItem(item, origin);

            UpdateItemExpiry(item);

            if (!info.NeedIdentify) item.Identified = true;
            return item;
        }

        public UserItem CreateShopItem(ItemInfo info, ulong id)
        {
            if (info == null) return null;

            var item = new UserItem(info)
            {
                UniqueID = id,
                CurrentDura = info.Durability,
                MaxDura = info.Durability,
                IsShopItem = true,
            };

            return item;
        }

        public void UpdateItemExpiry(UserItem item)
        {
            var expiryInfo = new ExpireInfo();

            var r = new Regex(@"\[(.*?)\]");
            var expiryMatch = r.Match(item.Info.Name);

            if (expiryMatch.Success)
            {
                var parameter = expiryMatch.Groups[1].Captures[0].Value;

                var numAlpha = new Regex("(?<Numeric>[0-9]*)(?<Alpha>[a-zA-Z]*)");
                var match = numAlpha.Match(parameter);

                var alpha = match.Groups["Alpha"].Value;
                var num = 0;

                int.TryParse(match.Groups["Numeric"].Value, out num);

                switch (alpha)
                {
                    case "m":
                        expiryInfo.ExpiryDate = Now.AddMinutes(num);
                        break;
                    case "h":
                        expiryInfo.ExpiryDate = Now.AddHours(num);
                        break;
                    case "d":
                        expiryInfo.ExpiryDate = Now.AddDays(num);
                        break;
                    case "M":
                        expiryInfo.ExpiryDate = Now.AddMonths(num);
                        break;
                    case "y":
                        expiryInfo.ExpiryDate = Now.AddYears(num);
                        break;
                    default:
                        expiryInfo.ExpiryDate = DateTime.MaxValue;
                        break;
                }

                item.ExpireInfo = expiryInfo;
            }
        }

        public void UpgradeItem(UserItem item) => UpgradeItem(item, null);

        private void UpgradeItem(UserItem item, EquipmentElementRules.Source? origin)
        {
            bool resolved = origin.HasValue && EquipmentQualityTables.Current.Apply(item, origin.Value);
            if (item.Info.RandomStats == null) return;
            var stat = item.Info.RandomStats;
            if (!resolved && stat.MaxDuraChance > 0 && Random.Next(stat.MaxDuraChance) == 0)
            {
                var dura = RandomomRange(stat.MaxDuraMaxStat, stat.MaxDuraStatChance);
                item.MaxDura = (ushort)Math.Min(ushort.MaxValue, item.MaxDura + dura * 1000);
                item.CurrentDura = (ushort)Math.Min(ushort.MaxValue, item.CurrentDura + dura * 1000);
            }

            if (!resolved && !EquipmentQualityRates.ApplyOverride(this, item, stat))
            {
                RollOriginalEquipmentStats(item, stat);
            }
            if (stat.CurseChance > 0 && Random.Next(100) <= stat.CurseChance) item.Cursed = true;

            if (stat.SlotChance > 0 && Random.Next(stat.SlotChance) == 0)
            {
                var slot = (byte)(RandomomRange(stat.SlotMaxStat - 1, stat.SlotStatChance) + 1);

                if (slot > item.Info.Slots)
                {
                    item.SetSlotSize(slot);
                }
            }
        }

        private void RollOriginalEquipmentStats(UserItem item, RandomItemStat stat)
        {
            if (stat.MaxAcChance > 0 && Random.Next(stat.MaxAcChance) == 0) item.AddedStats[Stat.MaxAC] = (byte)(RandomomRange(stat.MaxAcMaxStat - 1, stat.MaxAcStatChance) + 1);
            if (stat.MaxMacChance > 0 && Random.Next(stat.MaxMacChance) == 0) item.AddedStats[Stat.MaxMAC] = (byte)(RandomomRange(stat.MaxMacMaxStat - 1, stat.MaxMacStatChance) + 1);
            if (stat.MaxDcChance > 0 && Random.Next(stat.MaxDcChance) == 0) item.AddedStats[Stat.MaxDC] = (byte)(RandomomRange(stat.MaxDcMaxStat - 1, stat.MaxDcStatChance) + 1);
            if (stat.MaxMcChance > 0 && Random.Next(stat.MaxMcChance) == 0) item.AddedStats[Stat.MaxMC] = (byte)(RandomomRange(stat.MaxMcMaxStat - 1, stat.MaxMcStatChance) + 1);
            if (stat.MaxScChance > 0 && Random.Next(stat.MaxScChance) == 0) item.AddedStats[Stat.MaxSC] = (byte)(RandomomRange(stat.MaxScMaxStat - 1, stat.MaxScStatChance) + 1);
            if (stat.AccuracyChance > 0 && Random.Next(stat.AccuracyChance) == 0) item.AddedStats[Stat.Accuracy] = (byte)(RandomomRange(stat.AccuracyMaxStat - 1, stat.AccuracyStatChance) + 1);
            if (stat.AgilityChance > 0 && Random.Next(stat.AgilityChance) == 0) item.AddedStats[Stat.Agility] = (byte)(RandomomRange(stat.AgilityMaxStat - 1, stat.AgilityStatChance) + 1);
            if (stat.HpChance > 0 && Random.Next(stat.HpChance) == 0) item.AddedStats[Stat.HP] = (byte)(RandomomRange(stat.HpMaxStat - 1, stat.HpStatChance) + 1);
            if (stat.MpChance > 0 && Random.Next(stat.MpChance) == 0) item.AddedStats[Stat.MP] = (byte)(RandomomRange(stat.MpMaxStat - 1, stat.MpStatChance) + 1);
            if (stat.StrongChance > 0 && Random.Next(stat.StrongChance) == 0) item.AddedStats[Stat.Strong] = (byte)(RandomomRange(stat.StrongMaxStat - 1, stat.StrongStatChance) + 1);
            if (stat.MagicResistChance > 0 && Random.Next(stat.MagicResistChance) == 0) item.AddedStats[Stat.MagicResist] = (byte)(RandomomRange(stat.MagicResistMaxStat - 1, stat.MagicResistStatChance) + 1);
            if (stat.PoisonResistChance > 0 && Random.Next(stat.PoisonResistChance) == 0) item.AddedStats[Stat.PoisonResist] = (byte)(RandomomRange(stat.PoisonResistMaxStat - 1, stat.PoisonResistStatChance) + 1);
            if (stat.HpRecovChance > 0 && Random.Next(stat.HpRecovChance) == 0) item.AddedStats[Stat.HealthRecovery] = (byte)(RandomomRange(stat.HpRecovMaxStat - 1, stat.HpRecovStatChance) + 1);
            if (stat.MpRecovChance > 0 && Random.Next(stat.MpRecovChance) == 0) item.AddedStats[Stat.SpellRecovery] = (byte)(RandomomRange(stat.MpRecovMaxStat - 1, stat.MpRecovStatChance) + 1);
            if (stat.PoisonRecovChance > 0 && Random.Next(stat.PoisonRecovChance) == 0) item.AddedStats[Stat.PoisonRecovery] = (byte)(RandomomRange(stat.PoisonRecovMaxStat - 1, stat.PoisonRecovStatChance) + 1);
            if (stat.CriticalRateChance > 0 && Random.Next(stat.CriticalRateChance) == 0) item.AddedStats[Stat.CriticalRate] = (byte)(RandomomRange(stat.CriticalRateMaxStat - 1, stat.CriticalRateStatChance) + 1);
            if (stat.CriticalDamageChance > 0 && Random.Next(stat.CriticalDamageChance) == 0) item.AddedStats[Stat.CriticalDamage] = (byte)(RandomomRange(stat.CriticalDamageMaxStat - 1, stat.CriticalDamageStatChance) + 1);
            if (stat.FreezeChance > 0 && Random.Next(stat.FreezeChance) == 0) item.AddedStats[Stat.Freezing] = (byte)(RandomomRange(stat.FreezeMaxStat - 1, stat.FreezeStatChance) + 1);
            if (stat.PoisonAttackChance > 0 && Random.Next(stat.PoisonAttackChance) == 0) item.AddedStats[Stat.PoisonAttack] = (byte)(RandomomRange(stat.PoisonAttackMaxStat - 1, stat.PoisonAttackStatChance) + 1);
            if (stat.AttackSpeedChance > 0 && Random.Next(stat.AttackSpeedChance) == 0) item.AddedStats[Stat.AttackSpeed] = (sbyte)(RandomomRange(stat.AttackSpeedMaxStat - 1, stat.AttackSpeedStatChance) + 1);
            if (stat.LuckChance > 0 && Random.Next(stat.LuckChance) == 0) item.AddedStats[Stat.Luck] = (sbyte)(RandomomRange(stat.LuckMaxStat - 1, stat.LuckStatChance) + 1);
        }

        public int RandomomRange(int count, int rate)
        {
            var x = 0;
            for (var i = 0; i < count; i++) if (Random.Next(rate) == 0) x++;
            return x;
        }
        public bool BindItem(UserItem item)
        {
            for (var i = 0; i < ItemInfoList.Count; i++)
            {
                var info = ItemInfoList[i];
                if (info.Index != item.ItemIndex) continue;
                item.Info = info;

                return BindSlotItems(item);
            }
            if (ReadingMergeData) throw new InvalidDataException($"物品实例 {item.UniqueID} 引用了不存在的模板 {item.ItemIndex}。");
            NoteMissingTemplate(item.ItemIndex);
            return false;
        }

        public bool BindGameShop(GameShopItem item, bool editEnvir = true)
        {
            var items = editEnvir ? Edit.ItemInfoList : ItemInfoList;
            for (var i = 0; i < items.Count; i++)
            {
                var info = items[i];
                if (info.Index != item.ItemIndex) continue;
                item.Info = info;

                return true;
            }
            return false;
        }

        public bool BindSlotItems(UserItem item)
        {
            for (var i = 0; i < item.Slots.Length; i++)
            {
                if (item.Slots[i] == null) continue;

                if (!BindItem(item.Slots[i])) return false;
            }

            return true;
        }

        public bool BindQuest(QuestProgressInfo quest)
        {
            for (var i = 0; i < QuestInfoList.Count; i++)
            {
                var info = QuestInfoList[i];
                if (info.Index != quest.Index) continue;
                quest.Info = info;
                return true;
            }
            return false;
        }

        public Map GetMap(int index)
        {
            return MapList.FirstOrDefault(t => t.Info.Index == index);
        }

        public Map GetMap(string name, bool strict = true)
        {
            return MapList.FirstOrDefault(t => strict ? (string.Equals(t.Info.Title, name, StringComparison.CurrentCultureIgnoreCase) || string.Equals(t.Info.GameTitle, name, StringComparison.CurrentCultureIgnoreCase)) : (t.Info.Title.StartsWith(name, StringComparison.CurrentCultureIgnoreCase) || t.Info.GameTitle.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)));
        }

        public Map GetWorldMap(string name)
        {
            return MapList.FirstOrDefault(t => (t.Info.Title.StartsWith(name, StringComparison.CurrentCultureIgnoreCase) || t.Info.GameTitle.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)) && t.Info.BigMap > 0);
        }

        public MapInfo GetMapInfo(int index)
        {
            return MapInfoList.FirstOrDefault(t => t.Index == index);
        }

        public Map GetMapByNameAndInstance(string name, int instanceValue = 0)
        {
            if (instanceValue < 0) instanceValue = 0;
            if (instanceValue > 0) instanceValue--;

            var instanceMapList = MapList.Where(t => t.Info.ScriptMirrorAlias == null &&
                string.Equals(t.Info.FileName, name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (instanceValue < instanceMapList.Count) return instanceMapList[instanceValue];
            return instanceValue == 0 ? GomMirrorMaps.Find(name) : null;
        }

        public MapObject GetObject(uint objectID)
        {
            return objectsById.GetValueOrDefault(objectID);
        }

        public List<MapObject> GetObjects(int map, ObjectType race)
        {
            return Objects.Where(x => x.CurrentMapIndex == map && x.Race == race).ToList();
        }

        public MonsterInfo GetMonsterInfo(int index)
        {
            for (var i = 0; i < MonsterInfoList.Count; i++)
                if (MonsterInfoList[i].Index == index) return MonsterInfoList[i];

            return null;
        }

        public NPCInfo GetNPCInfo(int index)
        {
            for (var i = 0; i < NPCInfoList.Count; i++)
            {
                if (NPCInfoList[i].Index == index)
                    return NPCInfoList[i];
            }

            return null;
        }

        public MonsterInfo GetMonsterInfo(int ai, int effect = -1)
        {
            for (var i = 0; i < MonsterInfoList.Count; i++)
                if (MonsterInfoList[i].AI == ai && (MonsterInfoList[i].Effect == effect || effect < 0)) return MonsterInfoList[i];

            return null;
        }

        public NPCObject GetNPC(string name)
        {
            var npcs = MapList.SelectMany(map => map.NPCs);
            var exact = npcs.FirstOrDefault(t => t.Info.Name == name);
            if (exact != null) return exact;
            var found = npcs.Where(t => DisplayNames.NumberedBase(t.Info.Name) is { } plain &&
                (plain == name || plain + "[]" == name || t.Info.GameName == name)).Take(2).ToArray();
            return found.Length == 1 ? found[0] : null;
        }

        public NPCObject GetWorldMapNPC(string name)
        {
            var visible = MapList.SelectMany(map => map.NPCs).Where(t => t.Info.ShowOnBigMap);
            const StringComparison comparison = StringComparison.CurrentCultureIgnoreCase;
            return visible.FirstOrDefault(t => string.Equals(t.Info.Name, name, comparison)) ??
                visible.FirstOrDefault(t => t.Info.GameName.StartsWith(name, comparison) ||
                    t.Info.BaseGameName.StartsWith(name, comparison) ||
                    (DisplayNames.NumberedBase(t.Info.Name) is { } plain &&
                     (t.Info.Name.StartsWith(name, comparison) || string.Equals(plain + "[]", name, comparison))));
        }

        public MonsterInfo GetMonsterInfo(int id, bool strict = false)
        {
            String monsterName = MonsterInfoList.FirstOrDefault(x => x.Index == id)?.Name;

            if (monsterName == null)
            {
                return null;
            }
            else
            {
                return (GetMonsterInfo(monsterName, strict));
            }
        }

        public MonsterInfo GetMonsterInfo(string name, bool Strict = false)
        {
            for (var i = 0; i < MonsterInfoList.Count; i++)
            {
                var info = MonsterInfoList[i];
                if (Strict)
                {
                    if (info.Name != name) continue;
                    return info;
                }
                else
                {
                    if (string.Compare(info.Name, name, StringComparison.OrdinalIgnoreCase) != 0 &&
                        string.Compare(info.Name.Replace(" ", string.Empty), name.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase) != 0) continue;
                    return info;
                }
            }
            if (Strict) return null;
            var alias = GmDatabaseNameAliases.Monster(this, name);
            if (alias != null) return alias;

            // 只为带方括号编号的怪补查显示名。未编号的继续走各命令原有的查找规则。
            MonsterInfo found = FindMonsterAlias(name, out _);
            return found != null && DisplayNames.NumberedBase(found.Name) != null ? found : null;
        }

        internal MonsterInfo FindMonsterAlias(string name, out int matches)
        {
            MonsterInfo found = null;
            matches = 0;
            foreach (MonsterInfo info in MonsterInfoList)
            {
                if (!info.MatchesGameName(name)) continue;
                found = info;
                matches++;
            }
            return matches == 1 ? found : null;
        }
        public PlayerObject GetPlayer(string name)
        {
            for (var i = 0; i < Players.Count; i++)
                if (string.Compare(Players[i].Name, name, StringComparison.OrdinalIgnoreCase) == 0)
                    return Players[i];

            return null;
        }
        public PlayerObject GetPlayer(uint PlayerId)
        {
            for (var i = 0; i < Players.Count; i++)
                if (Players[i].Info.Index == PlayerId)
                    return Players[i];

            return null;
        }
        public CharacterInfo GetCharacterInfo(string name)
        {
            for (var i = 0; i < CharacterList.Count; i++)
                if (string.Compare(CharacterList[i].Name, name, StringComparison.OrdinalIgnoreCase) == 0)
                    return CharacterList[i];

            return null;
        }

        public CharacterInfo GetCharacterInfo(int index)
        {
            for (var i = 0; i < CharacterList.Count; i++)
                if (CharacterList[i].Index == index)
                    return CharacterList[i];

            return null;
        }
        public HeroInfo GetHeroInfo(int index)
        {
            return HeroList.FirstOrDefault(x => x.Index == index);
        }

        public ItemInfo GetItemInfo(int index)
        {
            for (var i = 0; i < ItemInfoList.Count; i++)
            {
                var info = ItemInfoList[i];
                if (info.Index != index) continue;
                return info;
            }
            return null;
        }

        public ItemInfo GetItemInfo(string name) => GetItemInfo(name, out _, includeDisplay: false);

        // 脚本和 GM 共用原库名、迁移前别名、显示名的优先级。兼容旧调用方的首次命中。
        internal ItemInfo GetItemInfo(string name, out int matches, bool includeDisplay = true)
        {
            matches = 0;
            if (string.IsNullOrWhiteSpace(name)) return null;
            ItemInfo result = null;
            string compact = includeDisplay ? name.Replace(" ", "") : name;
            for (var i = 0; i < ItemInfoList.Count; i++)
            {
                var info = ItemInfoList[i];
                if (string.Compare(info.Name.Replace(" ", ""), compact, StringComparison.OrdinalIgnoreCase) != 0) continue;
                if (!includeDisplay) return info;
                matches++;
                result = info;
            }
            if (matches != 0) return matches == 1 ? result : null;
            result = GmDatabaseNameAliases.Item(this, name);
            if (result != null || !includeDisplay)
            {
                if (result != null) matches = 1;
                return result;
            }
            return FindCommandAlias(ItemInfoList, name, item => DisplayNames.Item(item.Name, item.BaseName), out matches);
        }

        internal static T FindCommandAlias<T>(IEnumerable<T> entries, string name, Func<T, string> alias, out int matches)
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

        public QuestInfo GetQuestInfo(int index)
        {
            return QuestInfoList.FirstOrDefault(info => info.Index == index);
        }

        public ItemInfo GetBook(short Skill)
        {
            for (var i = 0; i < ItemInfoList.Count; i++)
            {
                var info = ItemInfoList[i];
                if (info.Type != ItemType.Book || info.Shape != Skill) continue;
                return info;
            }
            return null;
        }

        public BuffInfo GetBuffInfo(BuffType type)
        {
            for (int i = 0; i < BuffInfoList.Count; i++)
            {
                var info = BuffInfoList[i];
                if (info.Type != type) continue;

                return info;
            }

            throw new NotImplementedException($"{type} has not been implemented.");
        }

        public void MessageAccount(AccountInfo account, string message, ChatType type)
        {
            if (account?.Characters == null) return;

            for (var i = 0; i < account.Characters.Count; i++)
            {
                if (account.Characters[i].Player == null) continue;
                account.Characters[i].Player.ReceiveChat(message, type);
                return;
            }
        }


        public void MailCharacter(CharacterInfo info, UserItem item = null, uint gold = 0, int reason = 0, string customMessage = null)
        {
            string sender = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailSender);

            string message = GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailIntro);

            switch (reason)
            {
                case 1:
                    message += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailTradeReturn);
                    break;
                case 99:
                    message += GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailInventoryError);
                    break;
                default:
                    message += customMessage ?? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.SystemMailNoReason);
                    break;
            }

            MailInfo mail = new MailInfo(info.Index)
            {
                Sender = sender,
                Message = message,
                Gold = gold
            };

            if (item != null)
            {
                mail.Items.Add(item);
            }

            mail.Send();
        }

        private static string GuildNameKey(string name) =>
            (name ?? "").Trim().Replace(" ", "").Replace("　", "");

        public GuildObject GetGuild(string name)
        {
            string key = GuildNameKey(name);
            if (key.Length == 0) return null;
            for (var i = 0; i < Guilds.Count; i++)
            {
                if (!string.Equals(GuildNameKey(Guilds[i].Name), key, StringComparison.OrdinalIgnoreCase)) continue;

                return Guilds[i];
            }

            return null;
        }
        public GuildObject GetGuild(int index)
        {
            for (var i = 0; i < Guilds.Count; i++)
            {
                if (Guilds[i].Guildindex == index)
                {
                    return Guilds[i];
                }
            }

            return null;
        }

        public void ProcessNewDay()
        {
            foreach (var c in CharacterList)
            {
                ClearDailyQuests(c);

                c.NewDay = true;

                c.Player?.CallDefaultNPC(DefaultNPCType.Daily);
            }
        }

        private void ProcessRentedItems()
        {
            foreach (var characterInfo in CharacterList)
            {
                if (characterInfo.RentedItems.Count <= 0)
                {
                    continue;
                }

                foreach (var rentedItemInfo in characterInfo.RentedItems)
                {
                    if (rentedItemInfo.ItemReturnDate >= Now)
                        continue;

                    var rentingPlayer = GetCharacterInfo(rentedItemInfo.RentingPlayerName);
                    if (rentingPlayer == null)
                    {
                        RoleNotice($"{characterInfo.Name}（{characterInfo.Index}）物品 {rentedItemInfo.ItemId} 找不到租客 {rentedItemInfo.RentingPlayerName}，解除失效关系。");
                        characterInfo.RentedItemsToRemove.Add(rentedItemInfo);
                        continue;
                    }

                    for (var i = 0; i < rentingPlayer.Inventory.Length; i++)
                    {
                        if (rentedItemInfo.ItemId != rentingPlayer?.Inventory[i]?.UniqueID)
                        {
                            continue;
                        }

                        var item = rentingPlayer.Inventory[i];

                        if (item?.RentalInformation == null)
                        {
                            continue;
                        }

                        if (Now <= item.RentalInformation.ExpiryDate)
                        {
                            continue;
                        }

                        if (!ReturnRentalItem(item, item.RentalInformation.OwnerName, rentingPlayer, false)) continue;
                        rentingPlayer.Inventory[i] = null;

                        if (rentingPlayer.Player == null)
                        {
                            continue;
                        }

                        rentingPlayer.Player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemExpiredFromInventory), item.Info.FriendlyName), ChatType.Hint);
                        rentingPlayer.Player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                        rentingPlayer.Player.RefreshStats();
                    }

                    for (var i = 0; i < rentingPlayer.Equipment.Length; i++)
                    {
                        var item = rentingPlayer.Equipment[i];

                        if (item?.RentalInformation == null)
                        {
                            continue;
                        }

                        if (Now <= item.RentalInformation.ExpiryDate)
                        {
                            continue;
                        }

                        if (!ReturnRentalItem(item, item.RentalInformation.OwnerName, rentingPlayer, false)) continue;
                        rentingPlayer.Equipment[i] = null;

                        if (rentingPlayer.Player == null)
                        {
                            continue;
                        }

                        rentingPlayer.Player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.ItemExpiredInventory), item.Info.FriendlyName), ChatType.Hint);
                        rentingPlayer.Player.Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = item.Count });
                        rentingPlayer.Player.RefreshStats();
                    }

                    EndRentalWithoutItem(characterInfo, rentedItemInfo, rentingPlayer);
                }
            }

            foreach (var characterInfo in CharacterList)
            {
                if (characterInfo.RentedItemsToRemove.Count <= 0)
                {
                    continue;
                }

                foreach (var rentalInformationToRemove in characterInfo.RentedItemsToRemove)
                {
                    characterInfo.RentedItems.Remove(rentalInformationToRemove);
                }

                characterInfo.RentedItemsToRemove.Clear();
            }
        }

        // 到期时东西已经不在租客手里（符用完了、火把烧完了、限时物品到点了），没有东西可还，也要把这笔租赁结清，双方才能再租。
        private void EndRentalWithoutItem(CharacterInfo owner, ItemRentalInformation record, CharacterInfo renter)
        {
            if (owner.RentedItemsToRemove.Contains(record) || HoldsItem(renter, record.ItemId)) return;

            owner.RentedItemsToRemove.Add(record);
            renter.HasRentedItem = renter.Inventory.Concat(renter.Equipment).Any(item => item?.RentalInformation is { RentalLocked: false });
            RoleNotice($"{owner.Name}（{owner.Index}）租给 {renter.Name} 的物品 {record.ItemName}（{record.ItemId}）到期时已经不在了，结束这笔租赁。");
        }

        private static bool HoldsItem(CharacterInfo role, ulong id)
        {
            bool Has(IEnumerable<UserItem> items) => items != null && items.Any(item => item != null && (item.UniqueID == id || Has(item.Slots)));
            return Has(role.Inventory) || Has(role.Equipment) || Has(role.QuestInventory) || Has(role.Trade) || Has(role.Refine) ||
                Has([role.CurrentRefine]) || Has(role.AccountInfo?.Storage) || role.Mail.Any(mail => Has(mail.Items));
        }

        public bool ReturnRentalItem(UserItem rentedItem, string ownerName, CharacterInfo rentingCharacterInfo, bool removeNow = true)
        {
            if (rentedItem?.RentalInformation is not { RentalLocked: false }) return false;
            if (rentingCharacterInfo == null)
            {
                RoleNotice($"物品 {rentedItem.UniqueID} 找不到租客，未执行归还。");
                return false;
            }

            var owner = GetCharacterInfo(ownerName);
            if (owner == null)
            {
                MissingOwner(rentingCharacterInfo, rentedItem, ownerName);
                return false;
            }
            var records = owner.RentedItems.Where(entry => entry.ItemId == rentedItem.UniqueID &&
                string.Equals(entry.RentingPlayerName, rentingCharacterInfo.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (records.Count == 0)
            {
                RoleNotice($"物品 {rentedItem.UniqueID} 找不到物主 {ownerName} 与租客 {rentingCharacterInfo.Name} 的对应记录，保留原物。");
                return false;
            }
            owner.RentedItemsToRemove.AddRange(records);
            var returnItems = new List<UserItem>();

            rentedItem.WeddingRing = -1;
            rentedItem.RentalInformation.BindingFlags = BindMode.None;
            rentedItem.RentalInformation.RentalLocked = true;
            if (rentedItem.RentalInformation.ExpiryDate <= DateTime.MaxValue.AddDays(-1))
                rentedItem.RentalInformation.ExpiryDate = rentedItem.RentalInformation.ExpiryDate.AddDays(1);

            returnItems.Add(rentedItem);

            var mail = new MailInfo(owner.Index, true)
            {
                Sender = rentingCharacterInfo.Name,
                Message = rentedItem.Info.FriendlyName,
                Items = returnItems
            };

            mail.Send();
            rentingCharacterInfo.HasRentedItem = rentingCharacterInfo.Inventory.Concat(rentingCharacterInfo.Equipment)
                .Any(other => other?.RentalInformation is { RentalLocked: false } && other.UniqueID != rentedItem.UniqueID);

            if (removeNow)
            {
                foreach (var rentalInformationToRemove in owner.RentedItemsToRemove)
                {
                    owner.RentedItems.Remove(rentalInformationToRemove);
                }

                owner.RentedItemsToRemove.Clear();
            }

            return true;
        }

        private void ClearDailyQuests(CharacterInfo info)
        {
            foreach (var quest in QuestInfoList)
            {
                if (quest.Type != QuestType.Daily) continue;

                for (var i = 0; i < info.CompletedQuests.Count; i++)
                {
                    if (info.CompletedQuests[i] != quest.Index) continue;

                    info.CompletedQuests.RemoveAt(i);
                }
            }

            info.Player?.GetCompletedQuests();
        }

        public GuildBuffInfo FindGuildBuffInfo(int Id)
        {
            for (var i = 0; i < Settings.Guild_BuffList.Count; i++)
            {
                if (Settings.Guild_BuffList[i].Id == Id)
                {
                    return Settings.Guild_BuffList[i];
                }
            }

            return null;
        }

        public void ClearGameshopLog()
        {
            Main.GameshopLog.Clear();

            for (var i = 0; i < AccountList.Count; i++)
            {
                for (var f = 0; f < AccountList[i].Characters.Count; f++)
                {
                    AccountList[i].Characters[f].GSpurchases.Clear();
                }
            }

            ResetGS = false;
            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GameshopPurchaseLogsCleared));
        }

        public void Inspect(MirConnection con, uint id)
        {
            if (ObjectID == id) return;

            PlayerObject player = Players.SingleOrDefault(x => x.ObjectID == id || x.Pets.Count(y => y.ObjectID == id && y is HumanWizard) > 0);

            if (player == null) return;
            Inspect(con, player.Info.Index);
        }

        public void Inspect(MirConnection con, int id)
        {
            if (ObjectID == id) return;

            CharacterInfo player = GetCharacterInfo(id);
            if (player == null) return;
            if (con.Player?.Info != player)
                ScriptTriggers.SocialEvent(con.Player, "QueryUserState", ("TARGETNAME", player.Name));
            if (player.Player != null && player.Player != con.Player && MapParameters.FreeForAll(player.Player.CurrentMap)) return;

            CharacterInfo Lover = null;
            string loverName = "";

            if (player.Married != 0) Lover = GetCharacterInfo(player.Married);

            if (Lover != null)
            {
                loverName = Lover.Name;
            }

            for (int i = 0; i < player.Equipment.Length; i++)
            {
                UserItem u = player.Equipment[i];
                if (u == null) continue;

                con.CheckItem(u);
            }

            string guildname = "";
            string guildrank = "";
            GuildObject guild = null;
            GuildRank guildRank = null;
            if (player.GuildIndex != -1)
            {
                guild = GetGuild(player.GuildIndex);
                if (guild != null)
                {
                    guildRank = guild.FindRank(player.Name);
                    if (guildRank == null)
                    {
                        guild = null;
                    }
                    else
                    {
                        guildname = guild.Name;
                        guildrank = guildRank.Name;
                    }
                }
            }

            con.Enqueue(new S.PlayerInspect
            {
                Name = player.Name,
                Equipment = player.Equipment,
                GuildName = guildname,
                GuildRank = guildrank,
                Hair = player.Hair,
                Gender = player.Gender,
                Class = player.Class,
                Level = player.Level,
                LoverName = loverName,
                AllowObserve = player.AllowObserve && Settings.AllowObserve
            });

            //战斗力（claude/combat-power）：对方在线才有实时属性
            CombatPowerSystem.SendInspect(con, Players.FirstOrDefault(x => x.Info != null && x.Info.Index == player.Index));

            if (con.Player?.Info != player)
                ScriptTriggers.OtherPlayerInspected(con.Player, player.Name);
        }

        public void InspectHero(MirConnection con, int id)
        {
            if (ObjectID == id)
            {
                return;
            }

            HeroObject heroObject = Heroes.SingleOrDefault(h => h.ObjectID == id);

            if (heroObject == null)
            {
                return;
            }
            if (heroObject.Owner != con.Player && MapParameters.FreeForAll(heroObject.CurrentMap)) return;

            HeroInfo heroInfo = GetHeroInfo(heroObject.Info.Index);

            if (heroInfo == null)
            {
                return;
            }

            for (int i = 0; i < heroInfo.Equipment.Length; i++)
            {
                UserItem u = heroInfo.Equipment[i];

                if (u == null)
                {
                    continue;
                }

                con.CheckItem(u);
            }

            var ownerName = heroObject.Owner.Name;

            con.Enqueue(new S.PlayerInspect
            {
                Name = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHero), ownerName),
                Equipment = heroInfo.Equipment,
                GuildName = String.Empty,
                GuildRank = String.Empty,
                Hair = heroInfo.Hair,
                Gender = heroInfo.Gender,
                Class = heroInfo.Class,
                Level = heroInfo.Level,
                LoverName = String.Empty,
                AllowObserve = false,
                IsHero = true
            });

            CombatPowerSystem.SendInspect(con, heroObject); //战斗力（claude/combat-power）
        }

        public void Observe(MirConnection con, string Name)
        {
            var player = GetPlayer(Name);

            if (player == null) return;
            if (!player.AllowObserve || !Settings.AllowObserve) return;

            player.AddObserver(con);
        }

        public void GetRanking(MirConnection con, byte RankType, int RankIndex, bool OnlineOnly)
        {
            if (RankType > RankClass.Length || (OnlineOnly && RankType >= OnlineRankingCount.Length)) return;
            List<RankCharacterInfo> listings = RankType == 0 ? RankTop : RankClass[RankType - 1];
            if (listings == null) return;

            int total = OnlineOnly ? OnlineRankingCount[RankType] : listings.Count;
            if (RankIndex >= total || RankIndex < 0) return;

            S.Rankings p = new S.Rankings
            {
                RankType = RankType,
                Count = total
            };

            if (con.Player != null)
            {
                if (RankType == 0)
                    p.MyRank = con.Player.Info.Rank[0];
                else
                    p.MyRank = (byte)con.Player.Class == (RankType - 1) ? con.Player.Info.Rank[1] : 0;
            }

            int c = 0;
            int skip = OnlineOnly ? RankIndex : 0; // 只看在线时，页码按在线的人数算
            for (int i = OnlineOnly ? 0 : RankIndex; i < listings.Count; i++)
            {
                if (OnlineOnly && GetPlayer(listings[i].Name) == null) continue;
                if (skip-- > 0) continue;

                if (!CheckListing(con, listings[i]))
                    p.ListingDetails.Add(listings[i]);
                p.Listings.Add(listings[i].PlayerId);
                c++;

                if (c > 19 || c >= p.Count) break;
            }

            con.Enqueue(p);
        }

        private bool CheckListing(MirConnection con, RankCharacterInfo listing)
        {
            if (!con.SentRankings.ContainsKey(listing.PlayerId))
            {
                con.SentRankings.Add(listing.PlayerId, listing.LastUpdated);
                return false;
            }

            DateTime lastUpdated = con.SentRankings[listing.PlayerId];
            if (lastUpdated != listing.LastUpdated)
            {
                con.SentRankings[listing.PlayerId] = listing.LastUpdated;
                return false;
            }

            return true;
        }

        public int InsertRank(List<RankCharacterInfo> Ranking, RankCharacterInfo NewRank)
        {
            if (Ranking.Count == 0)
            {
                Ranking.Add(NewRank);
                return Ranking.Count;
            }

            for (var i = 0; i < Ranking.Count; i++)
            {
                //if level is lower
                if (Ranking[i].level < NewRank.level)
                {
                    Ranking.Insert(i, NewRank);
                    return i + 1;
                }

                //if exp is lower but level = same
                if (Ranking[i].level == NewRank.level && Ranking[i].Experience < NewRank.Experience)
                {
                    Ranking.Insert(i, NewRank);
                    return i + 1;
                }
            }

            Ranking.Add(NewRank);
            return Ranking.Count;
        }

        public bool TryAddRank(List<RankCharacterInfo> Ranking, CharacterInfo info, byte type)
        {
            var NewRank = new RankCharacterInfo() { Name = info.Name, Class = info.Class, Experience = info.Experience, level = info.Level, PlayerId = info.Index, info = info, LastUpdated = Now };
            var NewRankIndex = InsertRank(Ranking, NewRank);
            if (NewRankIndex == 0) return false;
            for (var i = NewRankIndex; i < Ranking.Count; i++)
            {
                SetNewRank(Ranking[i], i + 1, type);
            }
            info.Rank[type] = NewRankIndex;
            return true;
        }

        public int FindRank(List<RankCharacterInfo> Ranking, CharacterInfo info, byte type)
        {
            var startindex = info.Rank[type];
            if (startindex > 0)
            {
                if (startindex <= Ranking.Count && Ranking[startindex - 1].PlayerId == info.Index)
                    return startindex - 1;

                // 名次对不上时整张名单找一遍，不留两行
                int found = Ranking.FindIndex(rank => rank.PlayerId == info.Index);
                if (found >= 0) return found;
                info.Rank[type] = 0;//set the rank to 0 to tell future searches it's not there anymore
            }
            return -1;//index can be 0
        }

        public bool UpdateRank(List<RankCharacterInfo> Ranking, CharacterInfo info, byte type)
        {
            var CurrentRank = FindRank(Ranking, info, type);
            if (CurrentRank == -1) return false;//not in ranking list atm

            bool Behind(RankCharacterInfo other) =>
                other.level < info.Level || other.level == info.Level && other.Experience <= info.Experience;
            bool Ahead(RankCharacterInfo other) =>
                other.level > info.Level || other.level == info.Level && other.Experience > info.Experience;

            var NewRank = CurrentRank;
            //next find our updated rank
            while (NewRank > 0 && Behind(Ranking[NewRank - 1])) NewRank--;
            if (NewRank == CurrentRank)
                while (NewRank < Ranking.Count - 1 && Ahead(Ranking[NewRank + 1])) NewRank++; // 转生、掉级会往下走

            RankCharacterInfo rank = Ranking[CurrentRank];
            rank.level = info.Level;
            rank.Experience = info.Experience;
            rank.Name = info.Name;
            rank.LastUpdated = Now;

            if (NewRank != CurrentRank)
            {
                Ranking.RemoveAt(CurrentRank);
                Ranking.Insert(NewRank, rank);
                for (var i = Math.Min(NewRank, CurrentRank); i <= Math.Max(NewRank, CurrentRank); i++)
                {
                    if (i != NewRank) SetNewRank(Ranking[i], i + 1, type);
                }
            }
            info.Rank[type] = NewRank + 1;

            return true;
        }

        public void SetNewRank(RankCharacterInfo Rank, int Index, byte type)
        {
            Rank.LastUpdated = Now;
            if (!(Rank.info is CharacterInfo Player)) return;
            Player.Rank[type] = Index;
        }

        public void RemoveRank(CharacterInfo info)
        {
            List<RankCharacterInfo> Ranking;
            var Rankindex = -1;
            //first check overall top           
            Ranking = RankTop;
            Rankindex = FindRank(Ranking, info, 0);
            if (Rankindex >= 0)
            {
                Ranking.RemoveAt(Rankindex);
                for (var i = Rankindex; i < Ranking.Count(); i++)
                {
                    SetNewRank(Ranking[i], i + 1, 0);
                }
            }
            info.Rank[0] = 0;

            //next class based top
            RemoveClassRank(RankClass[(byte)info.Class], info);
        }

        private void RemoveClassRank(List<RankCharacterInfo> Ranking, CharacterInfo info)
        {
            int Rankindex;
            Rankindex = FindRank(Ranking, info, 1);
            if (Rankindex >= 0)
            {
                Ranking.RemoveAt(Rankindex);
                for (var i = Rankindex; i < Ranking.Count(); i++)
                {
                    SetNewRank(Ranking[i], i + 1, 1);
                }
            }
            info.Rank[1] = 0;
        }

        public void CheckRankUpdate(CharacterInfo info)
        {
            List<RankCharacterInfo> Ranking;

            //first check overall top           

            Ranking = RankTop;
            if (!UpdateRank(Ranking, info, 0))
            {
                TryAddRank(Ranking, info, 0);
            }

            RankCharacterInfo overall = Ranking[info.Rank[0] - 1];
            if (overall.Class != info.Class) // 转职后从原来的职业榜拿掉
            {
                RemoveClassRank(RankClass[(byte)overall.Class], info);
                overall.Class = info.Class;
            }

            //now check class top

            Ranking = RankClass[(byte)info.Class];
            if (!UpdateRank(Ranking, info, 1))
            {
                TryAddRank(Ranking, info, 1);
            }
        }


        public void ReloadNPCs()
        {
            if (!SaveGoods())
            {
                MessageQueue.Enqueue("【存档报警】二手货未保存，已取消重载 NPC。");
                return;
            }

            int failed = 0;
            // 新增的 CALL 目标在登记时已经加载，本轮只处理开始时的脚本。
            foreach (var script in Scripts.Values.ToArray())
            {
                try { script.Load(); }
                catch (Exception ex)
                {
                    failed++;
                    MessageQueue.Enqueue($"脚本重载失败｜{script.FileName}.txt｜已保留原脚本｜{ex.Message}");
                }
            }
            MessageQueue.Enqueue(failed == 0
                ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NpcScriptsReloaded)
                : $"NPC 脚本重载完成，{failed} 份失败并保留原内容。");
        }

        public void ReloadDrops()
        {
            for (var i = 0; i < MonsterInfoList.Count; i++)
                ReloadMonsterDrops(MonsterInfoList[i]);

            FishingDrops.Clear();
            for (int i = 0; i < 19; i++)
            {
                var path = Path.Combine(Settings.DropPath, Settings.FishingDropFilename + ".txt");
                path = path.Replace("00", i.ToString("D2"));

                DropInfo.Load(FishingDrops, $"Fishing {i}", path, (byte)i, i < 2);
            }

            AwakeningDrops.Clear();
            DropInfo.Load(AwakeningDrops, "Awakening", Path.Combine(Settings.DropPath, Settings.AwakeningDropFilename + ".txt"));
            DropInfo.RefusePages(AwakeningDrops, Settings.AwakeningDropFilename); //（claude/gom-cmd5-small）

            StrongboxDrops.Clear();
            DropInfo.Load(StrongboxDrops, "StrongBox", Path.Combine(Settings.DropPath, Settings.StrongboxDropFilename + ".txt"));
            DropInfo.RefusePages(StrongboxDrops, Settings.StrongboxDropFilename); //（claude/gom-cmd5-small）

            BlackstoneDrops.Clear();
            DropInfo.Load(BlackstoneDrops, "Blackstone", Path.Combine(Settings.DropPath, Settings.BlackstoneDropFilename + ".txt"));
            DropInfo.RefusePages(BlackstoneDrops, Settings.BlackstoneDropFilename); //（claude/gom-cmd5-small）

            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.DropsLoaded));
        }

        public void ReloadLineMessages()
        {
            LineMessages.Clear();

            var path = Path.Combine(Settings.EnvirPath, "LineMessage.txt");

            if (!File.Exists(path))
            {
                File.WriteAllText(path, "");
            }
            else
            {
                var lines = File.ReadAllLines(path);

                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith(";") || string.IsNullOrWhiteSpace(lines[i])) continue;
                    LineMessages.Add(lines[i]);
                }

                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.LineMessagesReloaded));
            }
        }

        private WorldMapIcon ValidateWorldMap()
        {
            foreach (WorldMapIcon wmi in Settings.WorldMapSetup.Icons)
            {
                MapInfo info = GetMapInfo(wmi.MapIndex);

                if (info == null)
                    return wmi;
            }
            return null;
        }

        public void DeleteGuild(GuildObject guild)
        {
            Guilds.Remove(guild);
            GuildList.Remove(guild.Info);
            foreach (var player in Players)
                if (player.PendingGuildInvite == guild) player.PendingGuildInvite = null;

            GuildRefreshNeeded = true;
            MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildWillBeDeletedFromServer), guild.Info.Name));
        }
    }
}
