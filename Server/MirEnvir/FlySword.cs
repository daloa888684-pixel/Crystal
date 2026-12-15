using System.Drawing;
using Server.MirDatabase;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 飞剑。人物身边转圈，附近有可攻击的怪物就逐把飞出去，打完再飞回来。
    /// 目标、命中时间和伤害在这里决定；客户端只按包里的种子画弯曲轨迹。
    /// 配置在 Configs/FlySword.ini，不写进别的配置文件。
    /// </summary>
    public static class FlySword
    {
        public const int MaxSwords = 8;

        public static bool Enabled = true;
        public static bool AllowWithoutSkill = false;
        public static int Count = 5;
        public static int DurationSeconds = 0;
        public static int AttackRange = 6;
        public static int DamagePercent = 100;
        public static int LaunchGap = 240;
        public static int MpPerLaunch = 0;
        public static bool AttackPlayers = false;

        static bool _loaded;
        static readonly Dictionary<uint, Aura> Auras = new Dictionary<uint, Aura>();

        sealed class SwordSlot
        {
            public byte Index;
            public byte Colour;
            public bool Out;
            public bool HitDone;
            public uint TargetId;
            public long LaunchAt;
            public long HitAt;
            public long BackAt;
            public int FlightMs;
            public int ReturnMs;
            public int Seed;
            public Point Cell;
        }

        sealed class Aura
        {
            public bool Active;
            public long ExpireAt;
            public int MapIndex = -1;
            public long NextLaunch;
            public SwordSlot[] Swords = System.Array.Empty<SwordSlot>();
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;

            InIReader reader = new InIReader(Path.Combine(Server.Settings.ConfigPath, "FlySword.ini"));
            Enabled = reader.ReadBoolean("General", "Enabled", Enabled);
            AllowWithoutSkill = reader.ReadBoolean("General", "AllowWithoutSkill", AllowWithoutSkill);
            Count = Clamp(reader.ReadInt32("General", "Count", Count), 1, MaxSwords);
            DurationSeconds = Math.Max(0, reader.ReadInt32("General", "DurationSeconds", DurationSeconds));
            AttackRange = Clamp(reader.ReadInt32("General", "AttackRange", AttackRange), 1, 12);
            DamagePercent = Clamp(reader.ReadInt32("General", "DamagePercent", DamagePercent), 0, 1000);
            LaunchGap = Clamp(reader.ReadInt32("General", "LaunchGap", LaunchGap), 80, 5000);
            MpPerLaunch = Math.Max(0, reader.ReadInt32("General", "MpPerLaunch", MpPerLaunch));
            AttackPlayers = reader.ReadBoolean("General", "AttackPlayers", AttackPlayers);
        }

        public static void Process(PlayerObject player)
        {
            if (player == null) return;
            Load();
            if (!Auras.TryGetValue(player.ObjectID, out Aura aura) || !aura.Active) return;

            if (player.Node == null || player.Dead || player.CurrentMap == null)
            {
                Stop(player, false);
                return;
            }

            long now = Envir.Main.Time;
            if (aura.ExpireAt > 0 && now >= aura.ExpireAt)
            {
                Stop(player, true);
                return;
            }

            int mapIndex = player.CurrentMap.Info?.Index ?? -1;
            if (aura.MapIndex != mapIndex)
            {
                aura.MapIndex = mapIndex;
                for (int i = 0; i < aura.Swords.Length; i++)
                    aura.Swords[i].Out = false;
                BroadcastState(player);
            }

            for (int i = 0; i < aura.Swords.Length; i++)
            {
                SwordSlot sword = aura.Swords[i];
                if (!sword.Out) continue;

                if (!sword.HitDone && now >= sword.HitAt)
                {
                    sword.HitDone = true;
                    ApplyHit(player, sword);
                }

                if (now >= sword.BackAt)
                    sword.Out = false;
            }

            if (now < aura.NextLaunch) return;

            SwordSlot free = null;
            for (int i = 0; i < aura.Swords.Length; i++)
            {
                if (!aura.Swords[i].Out)
                {
                    free = aura.Swords[i];
                    break;
                }
            }
            if (free == null) return;

            MapObject target = PickTarget(player, aura);
            if (target == null) return;

            if (MpPerLaunch > 0)
            {
                if (player.MP < MpPerLaunch) return;
                player.ChangeMP(-MpPerLaunch);
            }

            Launch(player, free, target);
            aura.NextLaunch = now + LaunchGap + Envir.Main.Random.Next(0, LaunchGap / 3 + 1);
        }

        public static void Command(PlayerObject player, string[] parts)
        {
            Load();
            if (!Enabled)
            {
                player.ReceiveChat("飞剑功能已关闭。", ChatType.Hint);
                return;
            }

            if (!CanUse(player))
            {
                player.ReceiveChat("还没有学会飞剑术。", ChatType.Hint);
                return;
            }

            bool? on = null;
            int? seconds = null;
            for (int i = 1; i < parts.Length; i++)
            {
                string arg = parts[i];
                if (arg == "开" || arg.Equals("on", StringComparison.OrdinalIgnoreCase))
                    on = true;
                else if (arg == "关" || arg.Equals("off", StringComparison.OrdinalIgnoreCase))
                    on = false;
                else if (int.TryParse(arg, out int sec))
                    seconds = Math.Max(0, sec);
                else
                {
                    player.ReceiveChat("用法：@飞剑 开|关 [秒]。秒数为 0 表示直到关闭或死亡。", ChatType.Hint);
                    return;
                }
            }

            if (seconds.HasValue && on == null)
                on = true;

            Toggle(player, on, seconds);
        }

        public static void Toggle(PlayerObject player, bool? on, int? seconds)
        {
            Load();
            if (player == null) return;
            if (!Enabled)
            {
                player.ReceiveChat("飞剑功能已关闭。", ChatType.Hint);
                return;
            }

            bool turnOn = on ?? !IsActive(player);
            if (!turnOn)
            {
                Stop(player, true);
                return;
            }

            if (!CanUse(player))
            {
                player.ReceiveChat("还没有学会飞剑术。", ChatType.Hint);
                return;
            }

            if (!IsActive(player) && !PayOpenCost(player))
                return;

            Start(player, seconds ?? DurationSeconds);
        }

        public static void Stop(MapObject who, bool tell)
        {
            if (who is not PlayerObject player) return;
            if (!Auras.TryGetValue(player.ObjectID, out Aura aura) || !aura.Active)
            {
                Auras.Remove(player.ObjectID);
                return;
            }

            aura.Active = false;
            for (int i = 0; i < aura.Swords.Length; i++)
                aura.Swords[i].Out = false;

            if (player.Node != null)
                BroadcastState(player);

            Auras.Remove(player.ObjectID);
            if (tell && player.Node != null)
                player.ReceiveChat("飞剑已关闭。", ChatType.Hint);
        }

        public static void NotifySeen(HumanObject seen, HumanObject viewer)
        {
            if (seen is PlayerObject owner && viewer is PlayerObject watcher && owner != watcher && IsActive(owner))
                SendState(owner, watcher);
        }

        public static void SendState(PlayerObject owner, MirConnection viewer)
        {
            if (owner == null || viewer == null || !IsActive(owner)) return;
            owner.Enqueue(BuildState(owner), viewer);
        }

        static void Start(PlayerObject player, int seconds)
        {
            Aura aura = new Aura
            {
                Active = true,
                ExpireAt = seconds > 0 ? Envir.Main.Time + seconds * 1000L : 0,
                MapIndex = player.CurrentMap?.Info?.Index ?? -1,
                NextLaunch = Envir.Main.Time + 200,
                Swords = new SwordSlot[Count]
            };

            for (byte i = 0; i < aura.Swords.Length; i++)
            {
                aura.Swords[i] = new SwordSlot
                {
                    Index = i,
                    Colour = (byte)(i % 5)
                };
            }

            Auras[player.ObjectID] = aura;
            BroadcastState(player);

            if (seconds > 0)
                player.ReceiveChat($"飞剑已开启，{seconds} 秒后消散。", ChatType.Hint);
            else
                player.ReceiveChat("飞剑已开启。", ChatType.Hint);
        }

        static bool IsActive(PlayerObject player)
        {
            return player != null && Auras.TryGetValue(player.ObjectID, out Aura aura) && aura.Active;
        }

        static bool CanUse(PlayerObject player)
        {
            if (player.IsGM || AllowWithoutSkill) return true;
            return HasSkill(player);
        }

        static bool HasSkill(PlayerObject player)
        {
            if (player.Info?.Magics == null) return false;
            for (int i = 0; i < player.Info.Magics.Count; i++)
                if (player.Info.Magics[i].Spell == Spell.FlyingSword)
                    return true;
            return false;
        }

        static bool PayOpenCost(PlayerObject player)
        {
            UserMagic magic = player.GetMagic(Spell.FlyingSword);
            if (magic?.Info == null) return true;

            int cost = magic.Info.BaseCost + magic.Level * magic.Info.LevelCost;
            if (cost <= 0) return true;
            if (player.MP < cost)
            {
                player.ReceiveChat("魔法值不足。", ChatType.Hint);
                return false;
            }

            player.ChangeMP(-cost);
            return true;
        }

        static MapObject PickTarget(PlayerObject player, Aura aura)
        {
            List<MapObject> found = new List<MapObject>();
            int range = AttackRange;
            for (int y = player.CurrentLocation.Y - range; y <= player.CurrentLocation.Y + range; y++)
            {
                if (y < 0 || y >= player.CurrentMap.Height) continue;
                for (int x = player.CurrentLocation.X - range; x <= player.CurrentLocation.X + range; x++)
                {
                    if (x < 0 || x >= player.CurrentMap.Width) continue;
                    if (Math.Max(Math.Abs(x - player.CurrentLocation.X), Math.Abs(y - player.CurrentLocation.Y)) > range)
                        continue;

                    Cell cell = player.CurrentMap.GetCell(x, y);
                    if (cell?.Objects == null) continue;

                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];
                        if (ob == null || ob.Dead || ob == player) continue;
                        if (ob.Race != ObjectType.Monster && !(AttackPlayers && ob.Race == ObjectType.Player))
                            continue;
                        if (!ob.IsAttackTarget(player)) continue;
                        found.Add(ob);
                    }
                }
            }

            if (found.Count == 0) return null;

            MapObject best = null;
            int bestLoad = int.MaxValue;
            int bestDist = int.MaxValue;
            for (int i = 0; i < found.Count; i++)
            {
                MapObject ob = found[i];
                int load = 0;
                for (int s = 0; s < aura.Swords.Length; s++)
                    if (aura.Swords[s].Out && aura.Swords[s].TargetId == ob.ObjectID)
                        load++;

                int dist = Functions.MaxDistance(player.CurrentLocation, ob.CurrentLocation);
                if (load < bestLoad || (load == bestLoad && dist < bestDist))
                {
                    best = ob;
                    bestLoad = load;
                    bestDist = dist;
                }
            }

            return best;
        }

        static void Launch(PlayerObject player, SwordSlot sword, MapObject target)
        {
            int dist = Functions.MaxDistance(player.CurrentLocation, target.CurrentLocation);
            int flight = 280 + dist * 90;
            flight = Clamp(flight, 340, 1100);
            flight = flight * (88 + Envir.Main.Random.Next(25)) / 100;
            int back = Clamp((240 + dist * 75) * (88 + Envir.Main.Random.Next(25)) / 100, 300, 1000);

            long now = Envir.Main.Time;
            sword.Out = true;
            sword.HitDone = false;
            sword.TargetId = target.ObjectID;
            sword.Cell = target.CurrentLocation;
            sword.LaunchAt = now;
            sword.FlightMs = flight;
            sword.ReturnMs = back;
            sword.HitAt = now + flight;
            sword.BackAt = now + flight + back;
            sword.Seed = Envir.Main.Random.Next();

            var packet = new S.FlySwordSortie
            {
                ObjectID = player.ObjectID,
                SwordIndex = sword.Index,
                Colour = sword.Colour,
                TargetID = target.ObjectID,
                FlightMs = flight,
                ReturnMs = back,
                Seed = sword.Seed,
                ElapsedMs = 0,
                TargetX = target.CurrentLocation.X,
                TargetY = target.CurrentLocation.Y
            };

            player.Enqueue(packet);
            player.Broadcast(packet);
        }

        static void ApplyHit(PlayerObject player, SwordSlot sword)
        {
            if (player.CurrentMap == null || player.Dead) return;

            MapObject target = null;
            int reach = AttackRange + 3;
            for (int y = player.CurrentLocation.Y - reach; y <= player.CurrentLocation.Y + reach && target == null; y++)
            {
                if (y < 0 || y >= player.CurrentMap.Height) continue;
                for (int x = player.CurrentLocation.X - reach; x <= player.CurrentLocation.X + reach; x++)
                {
                    if (x < 0 || x >= player.CurrentMap.Width) continue;
                    Cell cell = player.CurrentMap.GetCell(x, y);
                    if (cell?.Objects == null) continue;
                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];
                        if (ob != null && ob.ObjectID == sword.TargetId)
                        {
                            target = ob;
                            break;
                        }
                    }
                    if (target != null) break;
                }
            }

            if (target == null || target.Dead || target.CurrentMap != player.CurrentMap) return;
            if (!target.IsAttackTarget(player)) return;
            if (!Functions.InRange(player.CurrentLocation, target.CurrentLocation, AttackRange + 3)) return;

            int damage = player.GetAttackPower(player.Stats[Stat.MinDC], player.Stats[Stat.MaxDC]);
            damage = damage * DamagePercent / 100;
            if (damage < 0) damage = 0;

            if (target.Attacked(player, damage, DefenceType.ACAgility, false) > 0)
            {
                UserMagic magic = player.GetMagic(Spell.FlyingSword);
                if (magic?.Info != null)
                    player.LevelMagic(magic);
            }
        }

        static void SendState(PlayerObject owner, PlayerObject viewer)
        {
            if (owner == null || viewer == null) return;
            viewer.Enqueue(BuildState(owner));
        }

        static void BroadcastState(PlayerObject owner)
        {
            var packet = BuildState(owner);
            owner.Enqueue(packet);
            owner.Broadcast(packet);
        }

        static S.FlySwordState BuildState(PlayerObject owner)
        {
            Auras.TryGetValue(owner.ObjectID, out Aura aura);
            bool active = aura != null && aura.Active;
            var packet = new S.FlySwordState
            {
                ObjectID = owner.ObjectID,
                Active = active,
                Count = (byte)(active ? aura.Swords.Length : 0)
            };

            if (!active) return packet;

            int n = 0;
            long now = Envir.Main.Time;
            for (int i = 0; i < aura.Swords.Length; i++)
                if (aura.Swords[i].Out) n++;

            packet.SwordIndex = new byte[n];
            packet.Colour = new byte[n];
            packet.TargetID = new uint[n];
            packet.FlightMs = new int[n];
            packet.ReturnMs = new int[n];
            packet.Seed = new int[n];
            packet.ElapsedMs = new int[n];
            packet.TargetX = new int[n];
            packet.TargetY = new int[n];

            int w = 0;
            for (int i = 0; i < aura.Swords.Length; i++)
            {
                SwordSlot sword = aura.Swords[i];
                if (!sword.Out) continue;
                packet.SwordIndex[w] = sword.Index;
                packet.Colour[w] = sword.Colour;
                packet.TargetID[w] = sword.TargetId;
                packet.FlightMs[w] = sword.FlightMs;
                packet.ReturnMs[w] = sword.ReturnMs;
                packet.Seed[w] = sword.Seed;
                packet.ElapsedMs[w] = (int)Math.Max(0, now - sword.LaunchAt);
                packet.TargetX[w] = sword.Cell.X;
                packet.TargetY[w] = sword.Cell.Y;
                w++;
            }

            return packet;
        }

        static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
