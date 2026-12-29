using System.Drawing;
﻿using Server.MirEnvir;
using Server.MirDatabase;

namespace Server.MirObjects
{
    public partial class ConquestObject
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public ConquestGuildInfo GuildInfo;

        public ConquestInfo Info
        {
            get { return GuildInfo.Info; }
            set { GuildInfo.Info = value; }
        }

        public List<ConquestGuildArcherInfo> ArcherList
        {
            get { return GuildInfo.ArcherList; }
            set { GuildInfo.ArcherList = value; }
        }

        public List<ConquestGuildGateInfo> GateList
        {
            get { return GuildInfo.GateList; }
            set { GuildInfo.GateList = value; }
        }

        public List<ConquestGuildWallInfo> WallList
        {
            get { return GuildInfo.WallList; }
            set { GuildInfo.WallList = value; }
        }

        public List<ConquestGuildSiegeInfo> SiegeList
        {
            get { return GuildInfo.SiegeList; }
            set { GuildInfo.SiegeList = value; }
        }

        public List<ConquestGuildFlagInfo> FlagList
        {
            get { return GuildInfo.FlagList; }
            set { GuildInfo.FlagList = value; }
        }

        public Dictionary<ConquestGuildFlagInfo, Dictionary<GuildObject, int>> ControlPoints
        {
            get { return GuildInfo.ControlPoints; }
            set { GuildInfo.ControlPoints = value; }
        }

        public GuildObject Guild;

        public Map ConquestMap;
        public Map PalaceMap;

        private bool AtWar = false;
        private bool _reportedNearEnd;
        private long _nextDefenseSave;

        // 人为停掉的一场，同一时段不再自动开。
        private DateTime _quietUntil;

        public DateTime WarStartTime;
        public DateTime WarEndTime;

        public ConquestGame GameType;
        public ConquestType StartType;

        public long ScheduleTimer;
        public long ScoreTimer;

        public const int MAX_KING_POINTS = 18; //3 minutes
        public const int MAX_CONTROL_POINTS = 6; //1 minute

        public Dictionary<GuildObject, int> KingPoints = new Dictionary<GuildObject, int>();

        public List<SpellObject> WarEffects = new List<SpellObject>();
        public List<NPCObject> ConquestNPCs = new List<NPCObject>();

        public ConquestObject(ConquestGuildInfo guildInfo)
        {
            GuildInfo = guildInfo;
        }

        public void Bind()
        {
            LoadScriptWar();
            // 只有申请开战的城堡会留着报名，等下一场用；报名的行会没了也不留。
            if (GuildInfo.AttackerID != -1 && (Info.Type != ConquestType.Request ||
                Envir.Guilds.All(g => g.Guildindex != GuildInfo.AttackerID)))
            {
                GuildInfo.AttackerID = -1;
                GuildInfo.NeedSave = true;
            }
            //Bind Info to Saved Archer objects or create new objects
            for (var j = 0; j < Info.ConquestGuards.Count; j++)
            {
                var tempArcher = GuildInfo.ArcherList.FirstOrDefault(x => x.Index == Info.ConquestGuards[j].Index);

                if (tempArcher != null)
                {
                    tempArcher.Info = Info.ConquestGuards[j];
                    tempArcher.Conquest = this;
                }
                else
                {
                    GuildInfo.ArcherList.Add(new ConquestGuildArcherInfo { Info = Info.ConquestGuards[j], Alive = true, Index = Info.ConquestGuards[j].Index, Conquest = this });
                }
            }

            //Remove archers that have been removed from DB
            for (var j = 0; j < GuildInfo.ArcherList.Count; j++)
            {
                if (GuildInfo.ArcherList[j].Info == null)
                {
                    GuildInfo.ArcherList.Remove(GuildInfo.ArcherList[j]);
                }
            }

            //Bind Info to Saved Gate objects or create new objects
            for (var j = 0; j < Info.ConquestGates.Count; j++)
            {
                var tempGate = GuildInfo.GateList.FirstOrDefault(x => x.Index == Info.ConquestGates[j].Index);

                if (tempGate != null)
                {
                    tempGate.Info = Info.ConquestGates[j];
                    tempGate.Conquest = this;
                }
                else
                {
                    GuildInfo.GateList.Add(new ConquestGuildGateInfo { Info = Info.ConquestGates[j], Health = int.MaxValue, Index = Info.ConquestGates[j].Index, Conquest = this });
                }
            }

            //Bind Info to Saved Flag objects or create new objects
            for (var j = 0; j < Info.ConquestFlags.Count; j++)
            {
                GuildInfo.FlagList.Add(new ConquestGuildFlagInfo { Info = Info.ConquestFlags[j], Index = Info.ConquestFlags[j].Index, Conquest = this });
            }

            //Remove Gates that have been removed from DB
            for (var j = 0; j < GuildInfo.GateList.Count; j++)
            {
                if (GuildInfo.GateList[j].Info == null)
                {
                    GuildInfo.GateList.Remove(GuildInfo.GateList[j]);
                }
            }

            //Bind Info to Saved Wall objects or create new objects
            for (var j = 0; j < Info.ConquestWalls.Count; j++)
            {
                var tempWall = GuildInfo.WallList.FirstOrDefault(x => x.Index == Info.ConquestWalls[j].Index);

                if (tempWall != null)
                {
                    tempWall.Info = Info.ConquestWalls[j];
                    tempWall.Conquest = this;
                }
                else
                {
                    GuildInfo.WallList.Add(new ConquestGuildWallInfo { Info = Info.ConquestWalls[j], Index = Info.ConquestWalls[j].Index, Health = int.MaxValue, Conquest = this });
                }
            }

            //Remove Walls that have been removed from DB
            for (var j = 0; j < GuildInfo.WallList.Count; j++)
            {
                if (GuildInfo.WallList[j].Info == null)
                {
                    GuildInfo.WallList.Remove(GuildInfo.WallList[j]);
                }
            }


            //Bind Info to Saved Siege objects or create new objects
            for (var j = 0; j < Info.ConquestSieges.Count; j++)
            {
                var tempSiege = GuildInfo.SiegeList.FirstOrDefault(x => x.Index == Info.ConquestSieges[j].Index);

                if (tempSiege != null)
                {
                    tempSiege.Info = Info.ConquestSieges[j];
                    tempSiege.Conquest = this;
                }
                else
                {
                    GuildInfo.SiegeList.Add(new ConquestGuildSiegeInfo { Info = Info.ConquestSieges[j], Index = Info.ConquestSieges[j].Index, Health = int.MaxValue, Conquest = this });
                }
            }

            //Remove Siege that have been removed from DB
            for (var j = 0; j < GuildInfo.SiegeList.Count; j++)
            {
                if (GuildInfo.SiegeList[j].Info == null)
                {
                    GuildInfo.SiegeList.Remove(GuildInfo.SiegeList[j]);
                }
            }

            //Bind Info to Saved Flag objects or create new objects
            for (var j = 0; j < Info.ControlPoints.Count; j++)
            {
                ConquestGuildFlagInfo cp;
                GuildInfo.ControlPoints.Add(cp = new ConquestGuildFlagInfo { Info = Info.ControlPoints[j], Index = Info.ControlPoints[j].Index, Conquest = this }, new Dictionary<GuildObject, int>());
            }

            LoadArchers();
            LoadGates();
            LoadWalls();
            LoadSieges();
            LoadFlags();
            LoadNPCs();
            LoadControlPoints();
            RestoreRunningWar();
        }

        public bool WarIsOn
        {
            get
            {
                return AtWar;
            }
            set
            {
                if (AtWar && !value && (Info.Type != ConquestType.Request || StartType == ConquestType.Forced))
                {
                    QuietThisWar();
                    if (_quietUntil > Envir.Now && _scriptWar.QuietUntil != _quietUntil)
                    {
                        _scriptWar.QuietUntil = _quietUntil;
                        SaveScriptWar(_scriptWar);
                    }
                }
                UpdateWarState(value);
                if (!value) CloseWar();
            }
        }

        private void UpdateWarState(bool value, bool announceEt = true)
        {
            bool changed = AtWar != value;
            AtWar = value;
            if (changed)
            {
                GuildInfo.NeedSave = true;
                _nextDefenseSave = value ? Envir.Time + Settings.Minute : 0;
            }
            // 强制开战不占用已有的报名，打完照原来的时段开。
            if (!value && (changed && StartType != ConquestType.Forced || StartType == ConquestType.Request) &&
                GuildInfo.AttackerID != -1)
            {
                GuildInfo.AttackerID = -1;
                GuildInfo.NeedSave = true;
            }
            AtWarChanged();
            if (!changed) return;

            if (value)
            {
                if ((_scriptWarActive || StartType == ConquestType.Forced) && !CrossSiegeWar.Manages(this))
                {
                    _scriptWar.Ongoing = new RunningWar(StartType == ConquestType.Forced, GameType, WarEndTime);
                    SaveScriptWar(_scriptWar);
                }
                KingPoints.Clear();
                foreach (var points in ControlPoints.Values) points.Clear();
            }
            _reportedNearEnd = false;
            ScriptTriggers.CastleEvent(this, value ? "CastleWarStart" : "CastleWarEnd");
            if (announceEt)
                ScriptTriggers.EtCastleEvent(this, value ? "BeginCastle" : "EndCastle");
        }

        public void LoadArchers()
        {
            for (int i = 0; i < ArcherList.Count; i++)
            {
                ArcherList[i].Spawn();
            }
        }

        public void LoadGates()
        {
            for (int i = 0; i < GateList.Count; i++)
            {
                GateList[i].Spawn(false);
            }
        }

        public void LoadWalls()
        {
            for (int i = 0; i < WallList.Count; i++)
            {
                WallList[i].Spawn(false);
            }
        }

        public void LoadSieges()
        {
            for (int i = 0; i < SiegeList.Count; i++)
            {
                SiegeList[i].Spawn();
            }
        }

        public void LoadFlags()
        {
            for (int i = 0; i < FlagList.Count; i++)
            {
                FlagList[i].Spawn();
            }
        }

        public void LoadNPCs()
        {
            for (int i = 0; i < ConquestMap.NPCs.Count; i++)
            {
                if (ConquestMap.NPCs[i].Info.Conquest == Info.Index)
                {
                    ConquestMap.NPCs[i].Conq = this;
                    ConquestNPCs.Add(ConquestMap.NPCs[i]);
                }
            }

            PalaceMap = Envir.GetMap(Info.PalaceIndex);

            if (PalaceMap != null)
            {
                for (int i = 0; i < PalaceMap.NPCs.Count; i++)
                {
                    if (PalaceMap.NPCs[i].Info.Conquest == Info.Index)
                    {
                        PalaceMap.NPCs[i].Conq = this;
                        ConquestNPCs.Add(PalaceMap.NPCs[i]);
                    }
                }                    
            }

            Map temp;
            for (int i = 0; i < Info.ExtraMaps.Count; i++)
            {
                temp = Envir.GetMap(Info.ExtraMaps[i]);
                if (temp == null) continue;

                for (int j = 0; j < temp.NPCs.Count; j++)
                {
                    if (temp.NPCs[j].Info.Conquest == Info.Index)
                    {
                        temp.NPCs[j].Conq = this;
                        ConquestNPCs.Add(temp.NPCs[j]);
                    }
                }
                        
            }
        }

        public void LoadControlPoints()
        {
            foreach (var cp in ControlPoints.Keys)
            {
                cp.Spawn();
            }
        }

        private void AtWarChanged(bool restoring = false)
        {
            if (WarIsOn)
            {
                if (!restoring && StartType == ConquestType.Forced)
                {
                    WarStartTime = Envir.Now;
                    WarEndTime = WarStartTime.AddMinutes(Info.WarLength);
                    GameType = Info.Game;
                }
                else if (!restoring && !_scriptWarActive)
                {
                    var war = ScheduledWar(Envir.Now) ?? (Start: Envir.Now, End: Envir.Now.AddMinutes(Info.WarLength));
                    WarStartTime = war.Start;
                    WarEndTime = war.End;
                }

                NPCVisibility(true);

                switch (GameType)
                {
                    case ConquestGame.CapturePalace:
                        break;
                    case ConquestGame.KingOfHill:
                        CreateZone(true);
                        break;
                    case ConquestGame.Random:
                        break;
                    case ConquestGame.Classic:
                        break;
                }

            }
            else
            {
                NPCVisibility(false);

                for (int i = 0; i < ArcherList.Count; i++)
                {
                    if (ArcherList[i].ArcherMonster != null)
                        ArcherList[i].ArcherMonster.Target = null;
                }

                switch (GameType)
                {
                    case ConquestGame.CapturePalace:
                        break;
                    case ConquestGame.KingOfHill:
                        CreateZone(false);
                        break;
                    case ConquestGame.Random:
                        break;
                    case ConquestGame.Classic:
                        break;
                }
            }
        }

        private void NPCVisibility(bool show = true)
        {
            //Check if Players in Conquest Zone;
            for (int j = 0; j < ConquestMap.Players.Count; j++)
            {
                ConquestMap.Players[j].CheckConquest();
            }

            PalaceMap = Envir.GetMap(Info.PalaceIndex);
            if (PalaceMap != null)
            {
                if (show)
                {
                    PalaceMap.tempConquest = this;
                }
                else
                {
                    PalaceMap.tempConquest = null;
                }

                for (int j = 0; j < PalaceMap.Players.Count; j++)
                {
                    PalaceMap.Players[j].CheckConquest();
                }
            }

            Map temp;
            for (int i = 0; i < Info.ExtraMaps.Count; i++)
            {
                temp = Envir.GetMap(Info.ExtraMaps[i]);

                if (temp == null) continue;

                if (show)
                {
                    temp.tempConquest = this;
                }
                else
                {
                    temp.tempConquest = null;
                }

                for (int k = 0; k < temp.Players.Count; k++)
                {
                    temp.Players[k].CheckConquest();
                }
            }


            //Set NPCs to invisible
            Map npcMap;
            NPCObject npcTemp;

            for (int i = 0; i < ConquestNPCs.Count; i++)
            {
                npcMap = ConquestNPCs[i].CurrentMap;
                npcTemp = ConquestNPCs[i];
                for (int j = 0; j < npcMap.Players.Count; j++)
                {
                    if (Functions.InRange(npcTemp.CurrentLocation, npcMap.Players[j].CurrentLocation, Globals.DataRange))
                        npcTemp.CheckVisible(npcMap.Players[j]);
                }

            }

        }

        public bool CheckDay() => CheckDay(Envir.Now.DayOfWeek);

        private bool CheckDay(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday => Info.Monday,
            DayOfWeek.Tuesday => Info.Tuesday,
            DayOfWeek.Wednesday => Info.Wednesday,
            DayOfWeek.Thursday => Info.Thursday,
            DayOfWeek.Friday => Info.Friday,
            DayOfWeek.Saturday => Info.Saturday,
            _ => Info.Sunday,
        };

        // 当前时刻落在哪一场里。时长可以跨过半夜，按开战那天算星期。
        private (DateTime Start, DateTime End)? ScheduledWar(DateTime now)
        {
            if (Info.WarLength < 1) return null;
            for (int back = 0; back <= Info.WarLength / 1440 + 1; back++)
            {
                DateTime start = now.Date.AddDays(-back).AddHours(Info.StartHour);
                DateTime end = start.AddMinutes(Info.WarLength);
                if (start <= now && now < end && CheckDay(start.DayOfWeek)) return (start, end);
            }
            return null;
        }

        private void QuietThisWar()
        {
            // 到点时下一场可能已经开始。只查本场内的时间，同时照顾中途延长和提前停战。
            DateTime when = Envir.Now;
            if (WarEndTime != default && when >= WarEndTime) when = WarEndTime.AddTicks(-1);
            _quietUntil = ScheduledWar(when)?.End ?? _quietUntil;
        }

        public void AutoSchedule()
        {
            if (WarIsOn)
            {
                if (WarEndTime <= Envir.Now) EndWar(Info.Game);
            }
            else if (Envir.Now >= _quietUntil && ScheduledWar(Envir.Now) != null &&
                (Info.Type != ConquestType.Request || GuildInfo.AttackerID != -1))
            {
                GameType = Info.Game;
                StartType = Info.Type;
                StartWar(Info.Game);
            }

            ScheduleTimer = Envir.Time + Settings.Minute;
        }

        internal DateTime? ActiveWarEndTime => WarIsOn ? WarEndTime : null;

        public void Process()
        {
            if (!CrossSiegeWar.Manages(this) && !ProcessScriptWar() && ScheduleTimer < Envir.Time) AutoSchedule();
            // 脚本和跨服攻城可独立调度，城防保存不依赖报名时间表。
            if (WarIsOn && Envir.Time >= _nextDefenseSave)
            {
                GuildInfo.NeedSave = true;
                _nextDefenseSave = Envir.Time + Settings.Minute;
            }
            if (WarIsOn && !_reportedNearEnd)
            {
                DateTime end = ActiveWarEndTime.GetValueOrDefault();
                if (end > Envir.Now && end - Envir.Now <= TimeSpan.FromMinutes(5))
                {
                    _reportedNearEnd = true;
                    ScriptTriggers.CastleEvent(this, "CastleWarSoonEnd");
                    ScriptTriggers.EtCastleEvent(this, "EndCastleHint", (int)Math.Ceiling((end - Envir.Now).TotalMinutes));
                }
            }
            if (WarIsOn && (GameType == ConquestGame.KingOfHill || GameType == ConquestGame.Classic || GameType == ConquestGame.ControlPoints)) ScorePoints();
        }

        // 城防只在开战时受伤，守城行会的人和宝宝也伤不到。
        internal bool CanDamageDefence(MapObject attacker)
        {
            if (!WarIsOn || attacker == null) return false;
            var player = attacker as HumanObject ?? (attacker as MonsterObject)?.Master as HumanObject;
            return player?.MyGuild == null || player.MyGuild.Guildindex != GuildInfo.Owner;
        }

        public void Reset()
        {
            GuildInfo.Owner = -1;
            RecordScriptOwner();
            GuildInfo.AttackerID = -1;
            GuildInfo.GoldStorage = 0;
            GuildInfo.NPCRate = 0;

            if (Guild != null)
            {
                Guild.Conquest = null;
                UpdatePlayers(Guild);
                Guild = null;
            }

            for (int i = 0; i < ArcherList.Count; i++)
            {
                ArcherList[i].Spawn(true);
            }

            for (int i = 0; i < GateList.Count; i++)
            {
                GateList[i].Repair();
            }

            for (int i = 0; i < WallList.Count; i++)
            {
                WallList[i].Repair();
            }

            for (int i = 0; i < SiegeList.Count; i++)
            {
                //SiegeList[i].Repair();
            }

            GuildInfo.NeedSave = true;
        }

        public void TakeConquest(PlayerObject player = null, GuildObject winningGuild = null)
        {
            if (winningGuild == null && (player == null || player.MyGuild == null || player.MyGuild.Conquest != null || player.Dead)) return;
            if (winningGuild != null && winningGuild.Conquest != null) return;
            if (player != null && player.MyGuild != null && player.MyGuild.Conquest != null) return;
            if (PalaceUntilEnd && player != null)
            {
                HoldPalace();
                return;
            }

            GuildObject tmpPrevious = null;
            int previousOwnerId = GuildInfo.Owner;
            int previousOwner = GuildInfo.Owner;

            switch (GameType)
            {
                case ConquestGame.CapturePalace:
                    GuildObject taker = winningGuild ?? player?.MyGuild;
                    if (taker == null) return;
                    if (StartType == ConquestType.Request)
                        if (!EligibleScriptAttacker(taker.Guildindex)) break;

                    if (Guild != null)
                    {
                        tmpPrevious = Guild;
                        Guild.Conquest = null;
                        if (StartType != ConquestType.Forced) GuildInfo.AttackerID = tmpPrevious.Guildindex;
                    }

                    GuildInfo.Owner = taker.Guildindex;
                    Guild = taker;
                    taker.Conquest = this;
                    if (!PalaceUntilEnd) EndWar(GameType);
                    break;
                case ConquestGame.KingOfHill:
                case ConquestGame.Classic:
                    if (winningGuild == null) return;
                    if (StartType == ConquestType.Request)
                        if (!EligibleScriptAttacker(winningGuild.Guildindex)) break;

                    if (Guild != null)
                    {
                        tmpPrevious = Guild;
                        Guild.Conquest = null;
                        if (StartType != ConquestType.Forced) GuildInfo.AttackerID = tmpPrevious.Guildindex;
                    }

                    GuildInfo.Owner = winningGuild.Guildindex;
                    Guild = winningGuild;
                    Guild.Conquest = this;
                    break;
                case ConquestGame.ControlPoints:
                    if (winningGuild == null) return;

                    if (Guild != null)
                    {
                        tmpPrevious = Guild;
                    }

                    GuildInfo.Owner = winningGuild.Guildindex;
                    Guild = winningGuild;
                    Guild.Conquest = this;

                    List<ConquestGuildFlagInfo> keys = new List<ConquestGuildFlagInfo>(ControlPoints.Keys);
                    foreach (ConquestGuildFlagInfo key in keys)
                    {
                        key.ChangeOwner(Guild);
                        ControlPoints[key] = new Dictionary<GuildObject, int>();
                    }
                    
                    break;
            }

            for (int i = 0; i < FlagList.Count; i++)
            {
                FlagList[i].Guild = Guild;
                FlagList[i].UpdateImage();
                FlagList[i].UpdateColour();
            }

            if (Guild != null &&
                (tmpPrevious == null || Guild != tmpPrevious))
            {
                if (GuildInfo.Owner != previousOwnerId) RecordScriptOwner();
                if (GuildInfo.Owner != previousOwner)
                {
                    ScriptTriggers.CastleEvent(this, "CastleTaken");
                    ScriptTriggers.EtCastleEvent(this, "BattleCastle");
                }
                UpdatePlayers(Guild);
                if (tmpPrevious != null)
                {
                    tmpPrevious.Conquest = null;
                    UpdatePlayers(tmpPrevious);
                }
                GuildInfo.NeedSave = true;
            }
        }

        public void UpdatePlayers(GuildObject tempGuild)
        {
            PlayerObject player = null;
            Packet p;

            for (int i = 0; i < tempGuild.Ranks.Count; i++)
                for (int j = 0; j < tempGuild.Ranks[i].Members.Count; j++)
                {
                    player = (PlayerObject)tempGuild.Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        tempGuild.SendGuildStatus(player);
                        p = new ServerPackets.ObjectGuildNameChanged { ObjectID = player.ObjectID, GuildName = player.MyGuild.GetName()};
                        BroadcastGuildName(player, p);
                    }
                }
        }

        public void BroadcastGuildName(PlayerObject player, Packet p)
        {
            if (player.CurrentMap == null) return;

            for (int i = player.CurrentMap.Players.Count - 1; i >= 0; i--)
            {
                PlayerObject tempPlayer = player.CurrentMap.Players[i];
                if (tempPlayer == player) continue;

                if (Functions.InRange(player.CurrentLocation, tempPlayer.CurrentLocation, Globals.DataRange))
                {
                    if (p != null)
                        tempPlayer.Enqueue(p);
                }
            }
        }

        private void CreateZone(bool create = true)
        {
            if (create)
            { 
                WarEffects.Clear();
                for (int y = Info.KingLocation.Y - Info.KingSize; y <= Info.KingLocation.Y + Info.KingSize; y++)
                {
                    if (y < 0) continue;
                    if (y >= ConquestMap.Height) break;
                    for (int x = Info.KingLocation.X - Info.KingSize; x <= Info.KingLocation.X + Info.KingSize; x += Math.Abs(y - Info.KingLocation.Y) == Info.KingSize ? 1 : Info.KingSize * 2)
                    {
                        if (x < 0) continue;
                        if (x >= ConquestMap.Width) break;
                        if (!ConquestMap.Cells[x, y].Valid) continue;

                        SpellObject spell = new SpellObject
                        {
                            ExpireTime = long.MaxValue,
                            Spell = Spell.TrapHexagon,
                            TickSpeed = int.MaxValue,
                            CurrentLocation = new Point(x, y),
                            CurrentMap = ConquestMap,
                            Decoration = true
                        };

                        ConquestMap.Cells[x, y].Add(spell);
                        WarEffects.Add(spell);
                        spell.Spawned();
                    }
                }
            }
            else
            {
                for (int i = 0; i < WarEffects.Count; i++)
                {
                    //if (WarEffects[i].CurrentLocation != null)
                    //{
                        WarEffects[i].Despawn();
                        ConquestMap.RemoveObject(WarEffects[i]);
                    //}                
                        
                }

                WarEffects.Clear();
            }
        }

        public void ScorePoints()
        {
            bool pointsChanged = false;

            switch (GameType)
            {
                case ConquestGame.ControlPoints:
                    {
                        int points;

                        foreach (KeyValuePair<ConquestGuildFlagInfo, Dictionary<GuildObject, int>> item in ControlPoints)
                        {
                            pointsChanged = false;

                            ConquestGuildFlagInfo controlFlag = null;
                            Dictionary<GuildObject, int> controlFlagPoints = null;

                            for (int i = 0; i < ConquestMap.Players.Count; i++)
                            {
                                if (!ConquestMap.Players[i].WarZone || ConquestMap.Players[i].Dead ||
                                    !MayHoldFlag(ConquestMap.Players[i].MyGuild)) continue;

                                controlFlag = item.Key;
                                controlFlagPoints = item.Value;

                                if (!Functions.InRange(controlFlag.Info.Location, ConquestMap.Players[i].CurrentLocation, 3)) continue;

                                controlFlagPoints.TryGetValue(ConquestMap.Players[i].MyGuild, out points);

                                if (points == 0)
                                {
                                    controlFlagPoints[ConquestMap.Players[i].MyGuild] = 1;
                                    ConquestMap.Players[i].MyGuild.SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GainingControlOf), ((double)controlFlagPoints[ConquestMap.Players[i].MyGuild] / MAX_CONTROL_POINTS), controlFlag.Info.Name));
                                }
                                else if (points < MAX_CONTROL_POINTS)
                                {
                                    controlFlagPoints[ConquestMap.Players[i].MyGuild] += 1;
                                    ConquestMap.Players[i].MyGuild.SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GainingControlOf), ((double)controlFlagPoints[ConquestMap.Players[i].MyGuild] / MAX_CONTROL_POINTS), controlFlag.Info.Name));
                                }

                                List<GuildObject> guilds = controlFlagPoints.Keys.ToList();
                                foreach (var guild in guilds)
                                {
                                    if (ConquestMap.Players[i].MyGuild == guild) continue;
                                    controlFlagPoints.TryGetValue(ConquestMap.Players[i].MyGuild, out points);
                                    if (controlFlagPoints[guild] > 0)
                                    {
                                        controlFlagPoints[guild] -= 1;
                                    }
                                }

                                pointsChanged = true;
                            }

                            if (pointsChanged)
                            {
                                GuildObject tempWinning = Guild;
                                int tempInt;

                                //Check Scores
                                for (int i = 0; i < Envir.Guilds.Count; i++)
                                {
                                    if (!MayHoldFlag(Envir.Guilds[i])) continue;
                                    controlFlagPoints.TryGetValue(Envir.Guilds[i], out points);
                                    if (tempWinning != null)
                                        controlFlagPoints.TryGetValue(tempWinning, out tempInt);
                                    else tempInt = 0;

                                    if (points > tempInt)
                                    {
                                        tempWinning = Envir.Guilds[i];
                                    }
                                }

                                if (tempWinning != null && tempWinning != controlFlag.Guild)
                                {
                                    controlFlag.ChangeOwner(tempWinning);

                                    for (int j = 0; j < ConquestMap.Players.Count; j++)
                                    {
                                        ConquestMap.Players[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerCapturedFlagAtLocation), tempWinning.Name, controlFlag.Info.Name, Info.Name), ChatType.System);
                                    }
                                }
                            }
                        }
                    }
                    break;
                case ConquestGame.KingOfHill:
                    {
                        int points;

                        for (int i = 0; i < ConquestMap.Players.Count; i++)
                        {
                            if (ConquestMap.Players[i].WarZone && IsSiegeGuild(ConquestMap.Players[i].MyGuild) &&
                                !ConquestMap.Players[i].Dead && Functions.InRange(Info.KingLocation, ConquestMap.Players[i].CurrentLocation, Info.KingSize))
                            {
                                if (StartType == ConquestType.Request && !EligibleScriptAttacker(ConquestMap.Players[i].MyGuild.Guildindex)) continue;

                                if (ConquestMap.Players[i].MyGuild.Conquest != null && ConquestMap.Players[i].MyGuild.Conquest != this) continue;

                                KingPoints.TryGetValue(ConquestMap.Players[i].MyGuild, out points);

                                if (points == 0)
                                {
                                    KingPoints[ConquestMap.Players[i].MyGuild] = 1;
                                    ConquestMap.Players[i].MyGuild.SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GainingControlOfGuild), ((double)KingPoints[ConquestMap.Players[i].MyGuild] / MAX_KING_POINTS), Info.Name));
                                }
                                else if (points < MAX_KING_POINTS)
                                {
                                    KingPoints[ConquestMap.Players[i].MyGuild] += 1;
                                    ConquestMap.Players[i].MyGuild.SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GainingControlOfGuild), ((double)KingPoints[ConquestMap.Players[i].MyGuild] / MAX_KING_POINTS), Info.Name));
                                }

                                List<GuildObject> guilds = KingPoints.Keys.ToList();
                                foreach (var guild in guilds)
                                {
                                    if (ConquestMap.Players[i].MyGuild == guild) continue;
                                    KingPoints.TryGetValue(ConquestMap.Players[i].MyGuild, out points);
                                    if (KingPoints[guild] > 0)
                                    {
                                        KingPoints[guild] -= 1;
                                        guild.SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.LosingControlOf), ((double)KingPoints[guild] / MAX_KING_POINTS), Info.Name));
                                    }
                                }

                                pointsChanged = true;
                            }
                        }

                        if (pointsChanged)
                        {
                            GuildObject tempWinning = Guild;
                            int tempInt;

                            //Check Scores
                            for (int i = 0; i < Envir.Guilds.Count; i++)
                            {
                                if (!IsSiegeGuild(Envir.Guilds[i])) continue;
                                KingPoints.TryGetValue(Envir.Guilds[i], out points);
                                if (tempWinning != null)
                                    KingPoints.TryGetValue(tempWinning, out tempInt);
                                else tempInt = 0;

                                if (points > tempInt)
                                {
                                    tempWinning = Envir.Guilds[i];
                                }
                            }

                            if (tempWinning != Guild)
                            {
                                TakeConquest(null, tempWinning);

                                for (int j = 0; j < ConquestMap.Players.Count; j++)
                                {
                                    ConquestMap.Players[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PlayerHasCapturedHill), tempWinning.Name), ChatType.System);
                                }
                            }
                        }
                    }
                    break;
                case ConquestGame.Classic:
                    if (PalaceMap == null) return;
                    GuildObject takingGuild = null;
                    foreach (var player in PalaceMap.Players)
                    {
                        if (player.Dead || !IsSiegeGuild(player.MyGuild)) continue;
                        if (takingGuild != null && takingGuild != player.MyGuild) return;
                        takingGuild = player.MyGuild;
                    }

                    if (takingGuild != null && takingGuild != Guild)
                    {
                        if (StartType == ConquestType.Request && !EligibleScriptAttacker(takingGuild.Guildindex)) return;
                        TakeConquest(null, takingGuild);
                    }

                    break;
                
                default:
                    return;
            }
        }

        public void StartWar(ConquestGame type)
        {
            if (!WarIsOn) RecordWarStarted();
            WarIsOn = true;

            foreach (var pl in Envir.Players)
                pl.BroadcastInfo();
        }

        // 按时段自动开的「占领皇宫」打到点才算完，中途占下只换城主
        private bool PalaceUntilEnd => WarIsOn && StartType == ConquestType.Auto && GameType == ConquestGame.CapturePalace;

        // 打到点才算完的这种攻城，没打完谁也不能从城堡金库取钱。时段里刚重开服、还没接着打的那一小会儿也一样
        private bool PalaceUndecided => PalaceUntilEnd || !WarIsOn && Info.Type == ConquestType.Auto && Info.Game == ConquestGame.CapturePalace &&
            Envir.Now >= _quietUntil && ScheduledWar(Envir.Now) != null && !CrossSiegeWar.Manages(this);

        internal bool TreasuryLocked(PlayerObject player)
        {
            if (!PalaceUndecided) return false;
            player.ReceiveChat($"{Info.Name} 正在攻城，金库的钱要等打完才能取，到时候归谁谁取。", ChatType.System);
            return true;
        }

        // 每秒看一次：到点就停，没到点就看皇宫在谁手里
        internal void ProcessPalace()
        {
            if (!PalaceUntilEnd) return;
            if (Envir.Now >= WarEndTime) EndWar(GameType);
            else HoldPalace();
        }

        // 皇宫里活着的只剩一个行会的人，城就换成它的。没有行会的人和新手行会的人不算。皇宫空了，原来的城主还是城主
        private void HoldPalace()
        {
            if (PalaceMap == null || Envir.Now >= WarEndTime) return;
            GuildObject holder = null;
            foreach (PlayerObject player in PalaceMap.Players)
            {
                if (player.Dead || player.MyGuild == null || player.MyGuild == holder ||
                    string.Equals(player.MyGuild.Name, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase)) continue;
                if (holder != null) return;
                holder = player.MyGuild;
            }
            if (holder == null || holder == Guild || holder.Conquest != null) return;
            TakeConquest(null, holder);
            if (Guild == holder) TellSiege($"{Info.Name} 的皇宫被「{holder.Name}」占领，攻城打到 {SiegeEndText()}，到时候谁占着就归谁。");
        }

        // 喊给玩家看的钟点，和脚本里的时间用同一个时区
        private string SiegeEndText() => ScriptLang.ToLocal(WarEndTime).ToString("HH:mm");

        private void TellSiege(string text)
        {
            foreach (PlayerObject player in Envir.Players)
                if (ContainsScriptWarArea(player)) player.ReceiveChat(text, ChatType.System);
        }

        // 每一种停战最后都走这里，下一场不受这一场影响。
        private void CloseWar()
        {
            CompleteScriptWar();
            StartType = Info.Type;
            if (GuildInfo.AttackerID != -1 && GuildInfo.AttackerID == GuildInfo.Owner)
            {
                GuildInfo.AttackerID = -1;
                GuildInfo.NeedSave = true;
            }
        }

        // 占旗最多的行会；一样多时守方保留。没人占的旗不算。
        private GuildObject FlagWinner()
        {
            var held = ControlPoints.Keys.Select(flag => flag.Guild).Where(g => g != null && Envir.Guilds.Contains(g) && MayHoldFlag(g))
                .GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
            GuildObject winner = Guild;
            int best = Guild == null ? 0 : held.GetValueOrDefault(Guild);
            foreach (var (guild, count) in held)
                if (count > best) (winner, best) = (guild, count);
            return winner;
        }

        private static bool IsSiegeGuild(GuildObject guild) =>
            guild != null && !string.Equals(guild.Name, Settings.NewbieGuild, StringComparison.OrdinalIgnoreCase);

        // 申请开战时，只有守方和报了名的能占控制点。
        private bool MayHoldFlag(GuildObject guild) => IsSiegeGuild(guild) &&
            (StartType != ConquestType.Request || guild == Guild || EligibleScriptAttacker(guild.Guildindex));

        public void EndWar(ConquestGame type)
        {
            bool wasActive = WarIsOn, untilEnd = PalaceUntilEnd;
            if (untilEnd) QuietThisWar();
            // 归属按这一场的开战方式和报名名单算，停战会把它们清掉，所以先算好。
            GuildObject winner = type == ConquestGame.ControlPoints ? FlagWinner() : null;
            UpdateWarState(false, announceEt: false);
            if (winner != null) TakeConquest(null, winner);

            CloseWar();
            if (wasActive) ScriptTriggers.EtCastleEvent(this, "EndCastle");
            if (untilEnd)
                TellSiege(Guild == null ? $"{Info.Name} 攻城结束，没有行会占下皇宫，还是没有城主。" : $"{Info.Name} 攻城结束，归「{Guild.Name}」。");
            foreach (var pl in Envir.Players)
                pl.BroadcastInfo();
        }
    }
}
