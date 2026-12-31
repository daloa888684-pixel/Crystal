using System.Drawing;

namespace Server.MirObjects
{
    public partial class MonsterObject
    {
        private Dictionary<Stat, int> _scriptStatOverrides;
        private long _scriptStatExpiry;
        private Color? _scriptNameColour;
        private Monster? _scriptAppearance;
        private ushort? _scriptMoveSpeed, _scriptAttackSpeed;
        private int _scriptLives, _scriptIncomingCap, _scriptOutgoingCap;
        private Point? _scriptRally;
        private long _scriptRallyUntil;
        private List<(ItemInfo Item, int Count)> _scriptForcedDrops;
        private bool _scriptCorpseRolled, _scriptCorpseForced;
        private MapObject _scriptTauntTarget;
        private long _scriptTauntUntil;

        public int RemainingScriptLives => _scriptLives;

        internal void ChangeScriptStat(Stat stat, string operation, int value, bool percent)
        {
            int original = Stats[stat];
            int basis = Info.Stats[stat];
            int changed = ScriptChange(original, basis, operation, value, percent, stat == Stat.HP ? 1 : 0);
            _scriptStatOverrides ??= new();
            _scriptStatOverrides[stat] = changed;
            RecalcScriptStats();
        }

        internal void ChangeScriptSpeed(bool move, string operation, int value, bool percent)
        {
            int existing = move ? MoveSpeed : AttackSpeed;
            ushort basis = move ? Info.MoveSpeed : Info.AttackSpeed;
            ushort changed = (ushort)Math.Min(60000, ScriptChange(existing, basis, operation, value, percent, 400));
            if (move) _scriptMoveSpeed = changed;
            else _scriptAttackSpeed = changed;
            RecalcScriptStats();
        }

        internal static int ScriptChange(int current, int basis, string operation, int value, bool percent, int minimum)
        {
            long delta = percent ? (long)basis * value / 100 : value;
            long changed = operation switch
            {
                "+" => current + delta,
                "-" => current - delta,
                "=" when percent || value < 0 => basis + delta,
                "=" => delta,
                _ => current
            };
            return (int)Math.Clamp(changed, minimum, 1_000_000);
        }

        internal void ChangeScriptExpiry(string operation, int seconds)
        {
            int current = (int)Math.Max(0, (_scriptStatExpiry - Envir.Time) / 1000);
            int duration = ScriptChange(current, 0, operation, seconds, false, 0);
            _scriptStatExpiry = duration > 0 ? Envir.Time + Math.Min(3600, duration) * 1000L : 0;
        }

        private void ApplyScriptMonsterChanges()
        {
            if (_scriptStatOverrides != null)
                foreach (var pair in _scriptStatOverrides) Stats[pair.Key] = pair.Value;
            if (_scriptMoveSpeed is ushort move) MoveSpeed = move;
            if (_scriptAttackSpeed is ushort attack) AttackSpeed = attack;
        }

        internal void RecalcScriptStats()
        {
            RefreshAll();
            if (HP > MaxHealth) SetHP(MaxHealth);
            if (!Dead)
            {
                RevTime = Math.Max(RevTime, Envir.Time + 3000);
                BroadcastHealthChange();
            }
        }

        private void CheckScriptMonsterExpiry()
        {
            if (_scriptStatExpiry == 0 || Envir.Time < _scriptStatExpiry) return;
            _scriptStatExpiry = 0;
            _scriptStatOverrides = null;
            _scriptMoveSpeed = _scriptAttackSpeed = null;
            RecalcScriptStats();
        }

        internal void SetScriptVisual(Monster? appearance, Color? colour, bool changeAppearance)
        {
            if (changeAppearance)
            {
                _scriptAppearance = appearance;
                BroadcastInfo();
            }
            else
            {
                _scriptNameColour = colour;
                RefreshNameColour();
            }
        }

        internal void ChangeScriptLives(string operation, int amount, bool refillCurrent)
        {
            _scriptLives = Math.Min(20, ScriptChange(_scriptLives, 0, operation, amount, false, 0));
            if (refillCurrent && !Dead) SetHP(MaxHealth);
        }

        private bool TryUseScriptLife()
        {
            if (_scriptLives == 0 || MaxHealth < 1) return false;
            _scriptLives--;
            SetHP(MaxHealth);
            RevTime = Math.Max(RevTime, Envir.Time + 5000);
            BroadcastHealthChange();
            return true;
        }

        internal void SetScriptDamageCap(int outgoing, int incoming)
        {
            _scriptOutgoingCap = Math.Clamp(outgoing, 0, 1_000_000);
            _scriptIncomingCap = Math.Clamp(incoming, 0, 1_000_000);
        }

        internal int LimitScriptOutgoing(int finalDamage) =>
            _scriptOutgoingCap > 0 ? Math.Min(_scriptOutgoingCap, finalDamage) : finalDamage;

        private int LimitScriptIncoming(int finalDamage) =>
            _scriptIncomingCap > 0 ? Math.Min(_scriptIncomingCap, finalDamage) : finalDamage;

        internal void ScriptRally(Point destination, int seconds)
        {
            _scriptRally = destination;
            _scriptRallyUntil = Envir.Time + Math.Clamp(seconds, 1, 120) * 1000L;
            Target = null;
        }

        private bool ProcessScriptRally()
        {
            if (_scriptRally is not Point point) return false;
            if (CurrentLocation == point || Envir.Time >= _scriptRallyUntil)
            {
                _scriptRally = null;
                return false;
            }

            Target = null;
            if (CanMove) MoveTo(point);
            return true;
        }

        internal void ScriptTaunt(MapObject target, int seconds)
        {
            if (target == null || target.Dead || !target.IsAttackTarget(this)) return;
            _scriptRally = null;
            _scriptTauntTarget = target;
            _scriptTauntUntil = Envir.Time + Math.Clamp(seconds, 1, 20) * 1000L;
            Target = target;
        }

        private void RefreshScriptTaunt()
        {
            if (_scriptTauntTarget == null) return;
            if (Envir.Time >= _scriptTauntUntil || _scriptTauntTarget.Dead ||
                _scriptTauntTarget.CurrentMap != CurrentMap || !_scriptTauntTarget.IsAttackTarget(this))
            {
                _scriptTauntTarget = null;
                return;
            }
            Target = _scriptTauntTarget;
        }

        internal bool QueueScriptDrop(ItemInfo item, int count, PlayerObject issuer)
        {
            if (item == null || count <= 0 || Master != null || CurrentMap == null) return false;
            if (Dead)
            {
                if (!CanReDrop(issuer) || _scriptCorpseForced) return false;
                _scriptCorpseForced = true;
                return SpawnScriptDrops(item, Math.Min(20, count));
            }

            _scriptForcedDrops ??= new();
            if (_scriptForcedDrops.Sum(e => e.Count) >= 20) return false;
            _scriptForcedDrops.Add((item, Math.Min(20 - _scriptForcedDrops.Sum(e => e.Count), count)));
            return true;
        }

        private void SpawnQueuedScriptDrops()
        {
            if (_scriptForcedDrops == null) return;
            var drops = _scriptForcedDrops;
            _scriptForcedDrops = null;

            foreach (var pair in drops)
                SpawnScriptDrops(pair.Item, pair.Count);
        }

        private bool SpawnScriptDrops(ItemInfo info, int count)
        {
            bool dropped = true;
            for (int i = 0; i < count; i++)
            {
                UserItem item = Envir.CreateDropItem(info);
                if (item == null || !DropItem(item)) dropped = false;
            }
            ReportUnplacedLoot();
            return dropped;
        }

        private bool CanReDrop(PlayerObject player) => player != null && Dead && Node != null &&
            CurrentMap == player.CurrentMap && (EXPOwner == player || EXPOwner is HeroObject hero && hero.Owner == player);

        internal void ScriptReDrop(PlayerObject player)
        {
            if (_bossCorpse != null || _scriptCorpseRolled || !CanReDrop(player)) return;
            _scriptCorpseRolled = true;
            Drop();
        }

        internal void KillByScript(PlayerObject player)
        {
            if (Dead || Master != null || player == null || player.CurrentMap != CurrentMap) return;
            EXPOwner = player;
            _scriptLives = 0;
            Die();
        }
    }
}
