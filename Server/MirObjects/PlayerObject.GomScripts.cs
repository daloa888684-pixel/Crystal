using System.Collections.Concurrent;
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        internal const int GomHitHistorySeconds = 3600;
        internal static bool GomTrackHits { get; set; }

        internal bool GomFullMonsterExp { get; set; }
        internal int GomDamageAbsorb { get; set; }
        internal Color GomNameColour { get; set; }
        internal MonsterInfo GomLastHitMonster { get; private set; }
        internal MonsterInfo GomLastKilledMonster { get; set; }

        private ConcurrentDictionary<MonsterInfo, int> _gomMonsterAbsorb;
        private Dictionary<uint, long> _gomRecentHits;
        private uint _gomLastHitTarget;
        private long _gomPriorHit = -1, _gomPruneTime;
        private int _gomNextDamage = -1, _gomPlayerDamageRate = 100, _gomMonsterDamageRate = 100;
        private int _gomDamagePool, _gomDamagePoolRate, _gomDamagePoolChance;
        internal const int GomDamagePoolLimit = 2_000_000_000;
        private string _gomDeathSource;
        private bool _gomExecutingCommand;
        private bool _gomModeInvisible, _gomModeInvulnerable;

        internal bool GomModeInvisible => _gomModeInvisible;
        internal bool GomModeInvulnerable => _gomModeInvulnerable;

        internal bool GomSetMode(string name, bool enabled)
        {
            switch (name.ToUpperInvariant())
            {
                case "INVINCIBLE": case "无敌":
                    _gomModeInvulnerable = enabled;
                    if (enabled && !Dead) SetHP(Stats[Stat.HP]);
                    return true;
                case "HIDDEN": case "隐身":
                    _gomModeInvisible = enabled;
                    Hidden = enabled || HasAnyBuffs(BuffType.None, BuffType.ClearRing, BuffType.Hiding, BuffType.MoonLight, BuffType.DarkBody);
                    return true;
                case "GAMEMASTER": case "管理模式":
                    if (!IsGM) return false;
                    GMGameMaster = enabled;
                    UpdateGMBuff();
                    return true;
                default:
                    return false;
            }
        }

        internal void GomChangeHealthPercent(int percent, bool mana, bool absolute)
        {
            if (Dead) return;
            int maximum = Stats[mana ? Stat.MP : Stat.HP];
            long amount = (long)maximum * percent / 100;
            if (!absolute) amount += mana ? MP : HP;
            int value = (int)Math.Clamp(amount, 0, maximum);
            if (mana) SetMP(value);
            else SetHP(value);
        }

        internal long GomPoisonRemainingSeconds(PoisonType type)
        {
            Poison poison = PoisonList.Find(entry => entry.PType == type);
            if (poison == null || poison.Time >= poison.Duration) return 0;
            long remainder = (poison.Duration - poison.Time - 1) * poison.TickSpeed + Math.Max(0, poison.TickTime - Envir.Time);
            return (remainder + 999) / 1000;
        }

        internal void GomClearPoison(PoisonType? type) =>
            PoisonList.RemoveAll(poison => type == null || poison.PType == type);

        internal bool GomExecuteGm(string value)
        {
            if (!IsGM || GMLogin || _gomExecutingCommand) return false;
            string command = value.Trim().TrimStart('@');
            string first = command.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (first == null || first.Equals("LOGIN", StringComparison.OrdinalIgnoreCase) || command.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
                return false;
            _gomExecutingCommand = true;
            try { Chat("@" + command); }
            finally { _gomExecutingCommand = false; }
            return true;
        }

        internal void GomRememberDeath(MapObject killer) => _gomDeathSource = ReferenceEquals(killer, this) ? "OTHER" : killer switch
        {
            PlayerObject or HeroObject or MonsterObject { Master: PlayerObject or HeroObject } => "PLAYER",
            MonsterObject => "MONSTER",
            _ => "OTHER",
        };

        internal bool GomHasDeathSource(string source) => source.ToUpperInvariant() switch
        {
            "PLAYER" or "人物" or "玩家" => _gomDeathSource == "PLAYER",
            "MONSTER" or "怪物" => _gomDeathSource == "MONSTER",
            "OTHER" or "其他" => _gomDeathSource == "OTHER",
            _ => false,
        };

        internal void GomRecordHit(MapObject target, long now)
        {
            _gomLastHitTarget = target.ObjectID;
            GomLastHitMonster = (target as MonsterObject)?.Info;
            _gomRecentHits ??= new Dictionary<uint, long>();
            if (now >= _gomPruneTime)
            {
                long cutoff = now - GomHitHistorySeconds * 1000L;
                foreach (uint id in _gomRecentHits.Where(hit => hit.Value <= cutoff).Select(hit => hit.Key).ToArray())
                    _gomRecentHits.Remove(id);
                _gomPruneTime = now + 60000;
            }
            _gomPriorHit = _gomRecentHits.GetValueOrDefault(target.ObjectID, -1);
            _gomRecentHits[target.ObjectID] = now;
        }

        internal bool GomIsFirstHit(int window)
        {
            uint target = _gomLastHitTarget;
            bool inAttack = ScriptTriggers.TryGetArg(this, "TARGETOBJECTID", out string value);
            if (inAttack && !uint.TryParse(value, out target)) return false;
            if (target == 0) return false;
            long now = Envir.Time;
            if (inAttack)
                return _gomRecentHits == null || !_gomRecentHits.TryGetValue(target, out long previous) || now - previous >= window * 1000L;
            if (_gomRecentHits == null || !_gomRecentHits.TryGetValue(target, out long hit) || now - hit >= window * 1000L) return false;
            return _gomPriorHit < 0 || hit - _gomPriorHit >= window * 1000L;
        }

        internal int GomGetMonsterAbsorb(MonsterInfo monster) => _gomMonsterAbsorb?.GetValueOrDefault(monster) ?? 0;

        internal void GomSetMonsterAbsorb(MonsterInfo monster, int amount)
        {
            if (amount == 0) _gomMonsterAbsorb?.TryRemove(monster, out _);
            else LazyInitializer.EnsureInitialized(ref _gomMonsterAbsorb)[monster] = amount;
        }

        internal bool GomSetDamageRate(string target, int rate)
        {
            switch (target.ToUpperInvariant())
            {
                case "ALL": case "全部":
                    _gomPlayerDamageRate = _gomMonsterDamageRate = rate;
                    return true;
                case "PLAYER": case "人物": case "玩家":
                    _gomPlayerDamageRate = rate;
                    return true;
                case "MONSTER": case "怪物":
                    _gomMonsterDamageRate = rate;
                    return true;
                default:
                    return false;
            }
        }

        internal void GomSetNextDamage(int value) => Interlocked.Exchange(ref _gomNextDamage, value);

        internal int GomAdjustOutgoingHit(MapObject target, int damage)
        {
            int next = Interlocked.Exchange(ref _gomNextDamage, -1);
            if (next >= 0) return next;
            int rate = target is MonsterObject ? _gomMonsterDamageRate : _gomPlayerDamageRate;
            return (int)Math.Min(int.MaxValue, (long)damage * rate / 100);
        }

        internal void GomSetDamagePool(string operation, int amount, int rate, int chance)
        {
            _gomDamagePool = operation switch
            {
                "+" => (int)Math.Min(GomDamagePoolLimit, (long)_gomDamagePool + amount),
                "-" => Math.Max(0, _gomDamagePool - amount),
                _ => amount
            };
            _gomDamagePoolRate = rate;
            _gomDamagePoolChance = chance;
        }

        internal int GomAdjustIncomingHit(MapObject attacker, int damage)
        {
            int perMonster = attacker is MonsterObject monster ? GomGetMonsterAbsorb(monster.Info) : 0;
            int remaining = (int)Math.Max(0, (long)damage - GomDamageAbsorb - perMonster);
            if (_gomDamagePool == 0 || remaining == 0) return remaining;

            int absorbed = (int)Math.Min(_gomDamagePool, (long)remaining * _gomDamagePoolRate / 1000);
            if (absorbed == 0 || _gomDamagePoolChance < 100 && Envir.Random.Next(100) >= _gomDamagePoolChance) return remaining;

            _gomDamagePool -= absorbed;
            return remaining - absorbed;
        }
    }
}
