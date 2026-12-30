using Server.MirEnvir;
using Server.MirDatabase;
using Server.Library.MirDatabase;

namespace Server.MirObjects
{
    public sealed class GuildObject
    {
        private static Envir Envir
        {
            get { return Envir.Main; }
        }

        public GuildInfo Info;

        public int Guildindex
        {
            get { return Info.GuildIndex; }
            set { Info.GuildIndex = value; }
        }

        public string Name
        {
            get { return Info.Name; }
            set { Info.Name = value; }
        }

        public bool NeedSave
        {
            get { return Info.NeedSave; }
            set { Info.NeedSave = value; }
        }

        public List<GuildRank> Ranks
        {
            get { return Info.Ranks; }
            set { Info.Ranks = value; }
        }

        public List<GuildBuff> BuffList
        {
            get { return Info.BuffList; }
            set { Info.BuffList = value; }
        }

        public GuildStorageItem[] StoredItems
        {
            get { return Info.StoredItems; }
            set { Info.StoredItems = value; }
        }

        public uint Gold
        {
            get { return Info.Gold; }
            set { Info.Gold = value; }
        }

        public long NextExpUpdate = 0;
        public List<GuildObject> WarringGuilds = new List<GuildObject>();

        public ConquestObject Conquest;

        public List<GuildObject> AllyGuilds = new List<GuildObject>();
        public int AllyCount;

        public DateTime GTRent
        {
            get { return Info.GTRent; }
            set { Info.GTRent = value; }
        }

        public DateTime GTBegin
        {
            get { return Info.GTBegin; }
            set { Info.GTBegin = value; }
        }

        public int GTIndex
        {
            get { return Info.GTIndex; }
            set { Info.GTIndex = value; }
        }

        public int GTKey
        {
            get { return Info.GTKey; }
            set { Info.GTKey = value; }
        }

        public int GTPrice
        {
            get { return Info.GTPrice; }
            set { Info.GTPrice = value; }
        }

        public bool HasGT
        {
            get
            {
                return GTRent > DateTime.Now;
            }
        }
        public GuildObject(GuildInfo info)
        {
            Info = info;

			if (!Envir.Guilds.Any(x => x.Guildindex == info.GuildIndex))
			{
				Envir.Guilds.Add(this);
			}
		}

        public void SendMessage(string message, ChatType Type = ChatType.Guild)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.ReceiveChat(message, Type);
                    }
                }
            }
        }

        public void SendOutputMessage(string message, OutputMessageType Type = OutputMessageType.Guild)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.ReceiveOutputMessage(message, Type);
                    }
                }
            }
        }

        public List<PlayerObject> GetOnlinePlayers()
        {
            List<PlayerObject> players = new List<PlayerObject>();

            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        players.Add(player);
                    }
                }
            }

            return players;
        }

        public void PlayerLogged(PlayerObject member, bool online, bool New = false)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Id == member.Info.Index)
                    {
                        if (online)
                        {
                            Ranks[i].Members[j].Player = member;
                            Ranks[i].Members[j].Online = true;
                        }
                        else
                        {
                            Ranks[i].Members[j].LastLogin = Envir.Now;
                            Ranks[i].Members[j].Player = null;
                            Ranks[i].Members[j].Online = false;
                            NeedSave = true;
                        }
                    }
                }
            }

            SendServerPacket(new ServerPackets.GuildMemberChange() {Name = member.Name, Status = (byte)(New? 2: online? 1: 0)});

            if (online && !New)
            {
                SendGuildStatus(member);
            }
        }

        public void SendGuildStatus(PlayerObject member)
        {
            string gName = Name;

            if (Conquest != null)
            {
                gName += "[" + Conquest.Info.Name + "]";
            }

            member.Enqueue(new ServerPackets.GuildStatus()
                {
                    GuildName = gName,
                    GuildRankName = member.MyGuildRank != null? member.MyGuildRank.Name: "",
                    Experience = Info.Experience,
                    MaxExperience = Info.MaxExperience,
                    MemberCount = Info.Membercount,
                    MaxMembers = MemberLimit,
                    RankNameLength = Settings.Guild_RankNameLength,
                    Gold = Info.Gold,
                    Level = Info.Level,
                    Voting = Info.Voting,
                    SparePoints = Info.SparePoints,
                    ItemCount = (byte)Info.StoredItems.Length,
                    BuffCount = (byte)0,//(byte)BuffList.Count,
                    MyOptions = member.MyGuildRank != null? member.MyGuildRank.Options: (GuildRankOptions)0,
                    MyRankId = member.MyGuildRank != null? member.MyGuildRank.Index: 256
                });
        }

        public void NewMember(PlayerObject newMember)
        {
            if (Ranks.Count < 2)
            {
                Ranks.Add(new GuildRank() { Name = "Members", Index = 1 });
            }

            GuildRank lowestRank = Ranks[Ranks.Count - 1];
            GuildMember member = new GuildMember() { Name = newMember.Info.Name, Player = newMember, Id = newMember.Info.Index, LastLogin = Envir.Now, Online = true };
            lowestRank.Members.Add(member);

            PlayerLogged(newMember, true, true);
            Info.Membercount++;
            NeedSave = true;
        }

        public bool ChangeRank(PlayerObject self, string memberName, byte rankIndex, string rankName = "Members")
        {
            if ((self.MyGuild != this) || (self.MyGuildRank == null)) return false;
            if (rankIndex >= Ranks.Count) return false;
            GuildMember Member = null;
            GuildRank MemberRank = null;
            for (int i = 0; i < Ranks.Count; i++)
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                    if (Ranks[i].Members[j].Name == memberName)
                    {
                        Member = Ranks[i].Members[j];
                        MemberRank = Ranks[i];
                        goto Found;
                    }

            Found:
            if (Member == null) return false;

            MirDatabase.CharacterInfo Character = Envir.GetCharacterInfo(memberName);
            if (Character == null) return false;
            if ((rankIndex == 0) && (Character.Level < Settings.Guild_RequiredLevel))
            {
                self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.GuildLeaderMinLevel), Settings.Guild_RequiredLevel), ChatType.System);
                return false;
            }

            // 会长以外的人只能动比自己低的人，也只能放到比自己低的职位。
            if (self.MyGuildRank.Index != 0 &&
                (MemberRank.Index <= self.MyGuildRank.Index || rankIndex <= self.MyGuildRank.Index))
            {
                self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YourRankNotAdequate), ChatType.System);
                return false;
            }
            if (!CanMoveGuildLeader(self, MemberRank, Member)) return false;

            var nextRank = Ranks[rankIndex];
            if (MemberRank != nextRank)
            {
                var actingRank = self.MyGuildRank;
                if (!ScriptTriggers.BeforeSocialEvent(self, "GuildRankChangeBefore",
                        ("GUILDNAME", Name), ("TARGETNAME", Member.Name),
                        ("OLDRANK", MemberRank.Index.ToString()), ("OLDRANKNAME", MemberRank.Name),
                        ("NEWRANK", nextRank.Index.ToString()), ("NEWRANKNAME", nextRank.Name)))
                    return false;
                if (self.MyGuild != this || self.MyGuildRank != actingRank ||
                    !actingRank.Options.HasFlag(GuildRankOptions.CanChangeRank) ||
                    !MemberRank.Members.Contains(Member) || rankIndex >= Ranks.Count || Ranks[rankIndex] != nextRank ||
                    !CanMoveGuildLeader(self, MemberRank, Member))
                    return false;
            }

            MoveGuildMember(Member, MemberRank, nextRank, self.Info.Name);
            return true;
        }

        private static bool CanMoveGuildLeader(PlayerObject actor, GuildRank rank, GuildMember member)
        {
            if (rank.Index != 0) return true;
            if (rank.Members.Count <= 2)
            {
                actor.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildNeedsTwoLeaders), ChatType.System);
                return false;
            }

            if (rank.Members.Any(other => other != member && other.Player != null)) return true;
            actor.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.NeedOneLeaderOnline), ChatType.System);
            return false;
        }

        internal bool SetScriptLeader(string name, bool promote)
        {
            GuildRank former = Ranks.FirstOrDefault(rank => rank.Members.Any(member =>
                string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)));
            if (former == null || promote == (former.Index == 0)) return false;
            GuildMember member = former.Members.First(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
            if (promote && (Envir.GetCharacterInfo(member.Id)?.Level ?? 0) < Settings.Guild_RequiredLevel) return false;
            if (!promote && former.Members.Count < 2) return false;
            if (Ranks.Count < 2) Ranks.Add(new GuildRank { Index = 1, Name = "Members" });
            MoveGuildMember(member, former, promote ? Ranks[0] : Ranks[^1], member.Name);
            return true;
        }

        private void MoveGuildMember(GuildMember Member, GuildRank former, GuildRank MemberRank, string actorName)
        {
            former.Members.Remove(Member);
            MemberRank.Members.Add(Member);
            List<GuildRank> NewRankList = new List<GuildRank>
            {
                MemberRank
            };
            NeedSave = true;

            if (HasGT)
            {
                GTMap GTmap = null;
                foreach (var gt in Envir.GTMapList)
                {
                    if (gt.Index == GTIndex)
                    {
                        GTmap = gt;
                        break;
                    }
                }

                if (GTmap != null)
                {
                    GTmap.Leader = Ranks[0].Members[0].Name;
                    if (Ranks[0].Members.Count > 1)
                        GTmap.Leader2 = Ranks[0].Members[1].Name;
                    else
                        GTmap.Leader2 = string.Empty;
                }
            }

            PlayerObject player = (PlayerObject)Member.Player;
            if (player != null)
            {
                player.MyGuildRank = MemberRank;
                player.Enqueue(new ServerPackets.GuildMemberChange() { Name = actorName, Status = (byte)8, Ranks = NewRankList });
                player.BroadcastInfo();
            }

            for (int i = 0; i < Ranks.Count; i++)
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                    if ((Ranks[i].Members[j].Player != null) && (Ranks[i].Members[j].Player != Member.Player))
                    {
                        player = (PlayerObject)Ranks[i].Members[j].Player;
                        player.Enqueue(new ServerPackets.GuildMemberChange() { Name = Member.Name, Status = (byte)5, RankIndex = (byte)MemberRank.Index });
                        player.GuildMembersChanged = true;
                    }
        }

        public bool NewRank(PlayerObject Self)
        {
            if (Ranks.Count >= byte.MaxValue)
            {
                Self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotHaveMoreRanks), ChatType.System);
                return false;
            }
            int NewIndex = Ranks.Count > 1? Ranks.Count -1: 1;
            GuildRank NewRank = new GuildRank(){Index = NewIndex, Name = GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.RankNum),NewIndex), Options = (GuildRankOptions)0};
            Ranks.Insert(NewIndex, NewRank);
            Ranks[Ranks.Count - 1].Index = Ranks.Count - 1;
            List<GuildRank> NewRankList = new List<GuildRank>
            {
                NewRank
            };
            SendServerPacket(new ServerPackets.GuildMemberChange() { Name = Self.Name, Status = (byte)6, Ranks = NewRankList});
            NeedSave = true;
            return true;
        }

        public bool ChangeRankOption(PlayerObject Self, byte RankIndex, int Option, string Enabled)
        {
            if ((RankIndex >= Ranks.Count) || Option is < 0 or > 7)
            {
                Self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.RankNotFound), ChatType.System);
                return false;
            }
            if (Self.MyGuildRank.Index >= RankIndex)
            {
                Self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotChangeOwnRankOptions), ChatType.System);
                return false;
            }
            if ((Enabled != "true") && (Enabled != "false"))
            {
                return false;
            }
            if (Enabled == "true") Ranks[RankIndex].Options |= (GuildRankOptions)(1 << Option);
            else Ranks[RankIndex].Options &= ~(GuildRankOptions)(1 << Option);

            List<GuildRank> NewRankList = new List<GuildRank>
            {
                Ranks[RankIndex]
            };
            SendServerPacket(new ServerPackets.GuildMemberChange() { Name = Self.Name, Status = (byte)7, Ranks = NewRankList });
            NeedSave = true;
            return true;
        }
        public bool ChangeRankName(PlayerObject Self, string RankName, byte RankIndex)
        {
            int SelfRankIndex = -1;
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Player == Self)
                    {
                        SelfRankIndex = i;
                        break;
                    }
                }
            }

            if (SelfRankIndex > RankIndex)
            {
                Self.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YourRankNotAdequate), ChatType.System);
                return false;
            }

            if (RankIndex >= Ranks.Count)
            {
                return false;
            }

            Ranks[RankIndex].Name = RankName;
            List<GuildRank> NewRankList = new List<GuildRank>
            {
                Ranks[RankIndex]
            };

            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.Enqueue(new ServerPackets.GuildMemberChange() { Name = Self.Info.Name, Status = (byte)7, Ranks = NewRankList });
                        player.GuildMembersChanged = true;
                        if (i == RankIndex)
                        {
                            player.BroadcastInfo();
                        }
                    }
                }
            }

            NeedSave = true;
            return true;
        }

        public bool DeleteMember(PlayerObject Kicker, string membername)
        {
            //careful this can lead to guild with no ranks or members(or no leader)

            GuildMember Member = null;
            GuildRank MemberRank = null;

            if ((Kicker.MyGuild != this) || (Kicker.MyGuildRank == null)) return false;

            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Name == membername)
                    {
                        Member = Ranks[i].Members[j];
                        MemberRank = Ranks[i];
                        goto Found;
                    }
                }
            }

        Found:
            if (Member == null) return false;
            if ((Kicker.MyGuildRank.Index >= MemberRank.Index) && (Kicker.MyGuildRank.Index != 0) && (Kicker.Info.Name != membername))
            {
                Kicker.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YourRankNotAdequate), ChatType.System);
                return false;
            }

            if (MemberRank.Index == 0)
            {
                if (MemberRank.Members.Count < 2 && Info.Membercount < 2) //Checks if last remaining member (and leader)
                {
                    goto LeaderOk;
                }
                else
                {
                    if (MemberRank.Members.Count > 1) //Allows other leaders to leave without another leader online.
                        goto AllOk;
                }
                Kicker.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouNeedLastLeaderToDisbandGuild), ChatType.System);
                return false;
            }

        AllOk:
            MemberDeleted(membername, (PlayerObject)Member.Player, Member.Name == Kicker.Info.Name);

            if (Member.Player != null)
            {
                PlayerObject LeavingMember = (PlayerObject)Member.Player;
                LeavingMember.RefreshStats();
            }

            MemberRank.Members.Remove(Member);

            NeedSave = true;
            Info.Membercount--;

            return true;

        LeaderOk:
            if (HasStoredAssets)
            {
                Kicker.ReceiveChat("行会仓库里还有东西或金币，请先全部取出来，再解散行会。", ChatType.System);
                return false;
            }
            MemberDeleted(membername, (PlayerObject)Member.Player, Member.Name == Kicker.Info.Name);

            if (Member.Player != null)
            {
                PlayerObject LeavingMember = (PlayerObject)Member.Player;
                LeavingMember.RefreshStats();
            }

            MemberRank.Members.Remove(Member);

            CloseAffairs();
            Envir.DeleteGuild(this);
            Kicker.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouHaveDisbandedGuild), ChatType.System);

            return true;
        }

        private bool HasStoredAssets => Gold > 0 || StoredItems.Any(stored => stored?.Item != null);

        // 选人界面没有在线的 PlayerObject。按角色编号核对离线成员，旧名单再按名字找。
        internal byte RemoveForCharacterDeletion(CharacterInfo role)
        {
            var rank = Ranks.Find(r => r.Members.Exists(m => m.Id == role.Index));
            var member = rank?.Members.Find(m => m.Id == role.Index);
            if (member == null)
            {
                rank = FindRank(role.Name);
                member = rank?.Members.Find(m => m.Name == role.Name);
            }
            if (member == null) return 0; // 已经被移出，角色上还留着旧行会编号
            bool last = !Ranks.Any(r => r.Members.Any(m => m != member));
            if (!last && rank.Index == 0 && rank.Members.Count < 2) return 2;
            if (last && HasStoredAssets) return 3;

            MemberDeleted(member.Name, null, true);
            rank.Members.Remove(member);
            Info.Membercount--;
            NeedSave = true;
            if (last)
            {
                CloseAffairs();
                Envir.DeleteGuild(this);
            }
            return 0;
        }

        // 解散前把别处记着的这个行会都清掉。
        private void CloseAffairs()
        {
            foreach (var war in Envir.GuildsAtWar.Where(w => w.GuildA == this || w.GuildB == this).ToList())
            {
                Envir.GuildsAtWar.Remove(war);
                war.EndWar();
            }
            foreach (var guild in Envir.Guilds) guild.AllyGuilds.Remove(this);
            AllyGuilds.Clear();
            foreach (var castle in Envir.Conquests) castle.ForgetGuild(this);
            if (GTIndex > -1) EndGT();
        }

        public void DeleteMember(string name)
        {//carefull this can lead to guild with no ranks or members(or no leader)
            
            GuildMember Member = null;
            GuildRank MemberRank = null;
            for (int i = 0; i < Ranks.Count; i++)
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {

                    Member = Ranks[i].Members[j];
                    MemberRank = Ranks[i];

                    if (Member.Name != name) continue;

                    MemberDeleted(Member.Name, (PlayerObject)Member.Player, true);
                    if (Member.Player != null)
                    {
                        PlayerObject LeavingMember = (PlayerObject)Member.Player;
                        LeavingMember.RefreshStats();
                    }
                    MemberRank.Members.Remove(Member);
                    NeedSave = true;
                    Info.Membercount--;

                    break;
                }
        }

        public void MemberDeleted(string name, PlayerObject formerMember, bool kickSelf)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if ((Ranks[i].Members[j].Player != null) && (Ranks[i].Members[j].Player != formerMember))
                    {
                        PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                        player.Enqueue(new ServerPackets.GuildMemberChange() { Name = name, Status = (byte)(kickSelf ? 4 : 3) });
                        player.GuildMembersChanged = true;
                    }
                }
            }

            if (formerMember != null)
            {
                ScriptTriggers.SocialEvent(formerMember, "LeaveGuild", ("GUILDNAME", Name),
                    ("REMOVAL", kickSelf ? "退出" : "移除"));
                formerMember.Info.GuildIndex = -1;
                formerMember.MyGuild = null;
                formerMember.MyGuildRank = null;
                formerMember.ReceiveChat(kickSelf ? GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouHaveLeftGuild) : GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.YouRemovedFromGuild), ChatType.Guild);
                formerMember.RefreshStats();
                formerMember.Enqueue(new ServerPackets.GuildStatus() { GuildName = "", GuildRankName = "", MyOptions = (GuildRankOptions)0 });
                formerMember.BroadcastInfo();
            }
        }

        public GuildRank FindRank(string name)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Name == name)
                    {
                        return Ranks[i];
                    }
                }
            }

            return null;
        }

        public void NewNotice(List<string> notice)
        {
            Info.Notice = notice;
            NeedSave = true;

            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Player != null)
                    {
                        PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                        player.GuildNoticeChanged = true;
                    }
                }
            }

            SendServerPacket(new ServerPackets.GuildNoticeChange() { update = -1 });
        }

        public void SendServerPacket(Packet p)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.Enqueue(p);
                    }
                }
            }
        }

        public void SendItemInfo(UserItem Item)
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.CheckItem(Item);
                    }
                }
            }
        }

        // 等级或脚本配置的容量仍有效，另受全服上限约束。零表示未单独限制。
        public int MemberLimit
        {
            get
            {
                int limit = Info.MemberCap;
                if (limit == 0 && Info.Level < Settings.Guild_MembercapList.Count)
                    limit = Settings.Guild_MembercapList[Info.Level];
                if (Settings.Guild_MemberLimit == 0) return limit;
                return limit == 0 ? Settings.Guild_MemberLimit : Math.Min(limit, Settings.Guild_MemberLimit);
            }
        }

        public bool HasRoom()
        {
            int limit = MemberLimit;
            return limit == 0 || Info.Membercount < limit;
        }
        public void GainExp(uint amount)
        {
            bool Leveled = false;
            if (Info.MaxExperience <= 0) return;

            uint expAmount = (uint)(amount * Settings.Guild_ExpRate);
            if (expAmount == 0) return;

            Info.Experience += expAmount;
            NeedSave = true;

            // 升一级扣掉这一级的经验，剩下的接着攒
            while (Info.Experience > Info.MaxExperience)
            {
                Leveled = true;
                Info.Level++;
                Info.SparePoints = (byte)Math.Min(byte.MaxValue, Info.SparePoints + Settings.Guild_PointPerLevel);
                Info.Experience -= Info.MaxExperience;

                if (Info.Level < Settings.Guild_ExperienceList.Count)
                {
                    Info.MaxExperience = Settings.Guild_ExperienceList[Info.Level];
                }
                else
                {
                    Info.MaxExperience = 0;
                }

                if (Info.MaxExperience == 0) break;
                if (Info.Level == byte.MaxValue) break;
            }

            if (Leveled)
            {
                if (Info.Level < Settings.Guild_MembercapList.Count)
                {
                    Info.MemberCap = Settings.Guild_MembercapList[Info.Level];
                }

                NextExpUpdate = Envir.Time + 10000;

                for (int i = 0; i < Ranks.Count; i++)
                {
                    for (int j = 0; j < Ranks[i].Members.Count; j++)
                    {
                        if (Ranks[i].Members[j].Player != null)
                        {
                            SendGuildStatus((PlayerObject)Ranks[i].Members[j].Player);
                        }
                    }
                }
            }
            else
            {
                if (NextExpUpdate < Envir.Time)
                {
                    NextExpUpdate = Envir.Time + 10000;
                    SendServerPacket(new ServerPackets.GuildExpGain() { Amount = expAmount });
                }
            }
        }


        #region Guild Wars

        public bool GoToWar(GuildObject enemyGuild)
        {
            if (enemyGuild == null || enemyGuild.Name == Settings.NewbieGuild)
            {
                return false;
            }

            if (Envir.GuildsAtWar.Where(e => e.GuildA == this && e.GuildB == enemyGuild).Any() || Envir.GuildsAtWar.Where(e => e.GuildA == enemyGuild && e.GuildB == this).Any())
            {
                return false;
            }

            Envir.GuildsAtWar.Add(new GuildAtWar(this, enemyGuild));
            UpdatePlayersColours();
            enemyGuild.UpdatePlayersColours();
            return true;
        }

        public void UpdatePlayersColours()
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    //in a way this is a horrible spam situation, it should only broadcast to your  own guild or enemy or allies guild but not sure i wanna code yet another broadcast for that
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        //player.Enqueue(player.GetInfoEx(player));
                        player.Enqueue(new ServerPackets.ColourChanged { NameColour = player.GetNameColour(player) });
                        player.BroadcastInfo();
                    }
                }
            }
        }

        public bool IsAtWar()
        {
            if (WarringGuilds.Count == 0) return false;
            return true;
        }

        public string GetName()
        {
            if (Conquest != null)
            {
                return Name + "[" + Conquest.Info.Name + "]";
            }
            else
            {
                return Name;
            }
        }

        public bool IsEnemy(GuildObject enemyGuild)
        {
            if (enemyGuild == null) return false;
            if (enemyGuild.IsAtWar() != true) return false;

            for (int i = 0; i < WarringGuilds.Count; i++)
            {
                if (WarringGuilds[i] == enemyGuild)
                {
                    return true;
                }
            }

            return false;
        }
        #endregion

        public void RefreshAllStats()
        {
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    PlayerObject player = (PlayerObject)Ranks[i].Members[j].Player;
                    if (player != null)
                    {
                        player.RefreshStats();
                    }
                }
            }
        }


        public void Process()
        {
            //guild buffs
            bool NeedUpdate = false;
            List<GuildBuff> UpdatedBuffs = new List<GuildBuff>();
            for (int k = 0; k < BuffList.Count; k++)
            {
                if ((BuffList[k].Info == null) || (BuffList[k].Info.TimeLimit == 0)) continue; //dont bother if it's infinite buffs
                if (BuffList[k].Active == false) continue;//dont bother if the buff isnt active

                BuffList[k].ActiveTimeRemaining -= 1;

                if (BuffList[k].ActiveTimeRemaining < 0)
                {
                    NeedUpdate = true;
                    BuffList[k].Active = false;
                    UpdatedBuffs.Add(BuffList[k]);
                    //SendServerPacket(new ServerPackets.RemoveGuildBuff {ObjectID = (uint)BuffList[k].Id});
                }
            }

            if (NeedUpdate)
            {
                if (UpdatedBuffs.Count > 0)
                {
                    SendServerPacket(new ServerPackets.GuildBuffList { ActiveBuffs = UpdatedBuffs });
                }

                RefreshAllStats();
            }

            if (GTIndex > -1)
            {
                GTMap gt = LandMap;
                if (gt != null)
                    gt.Begin = GTBegin > Envir.Now ? (int)Math.Min(int.MaxValue, (GTBegin - Envir.Now).TotalSeconds) : 0;

                if (Envir.Now > GTRent)
                {
                    EndGT();
                    SendOutputMessage(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.GuildTerritoryExpired));
                }
            }
        }
        // 地图表改过以后，记着的领地可能已经不在
        private GTMap LandMap => GTIndex < 0 ? null : Envir.GTMapList.FirstOrDefault(x => x.Index == GTIndex);

        public void EndGT()
        {
            GTMap gt = LandMap;
            GTIndex = -1;
            GTRent = GTBegin = DateTime.MinValue;
            GTKey = 0;
            GTPrice = 0;
            NeedSave = true;
            if (gt == null) return;

            gt.Owner = "None";
            gt.Price = Settings.BuyGTGold;
            gt.Leader = "None";
            gt.Leader2 = string.Empty;
            gt.Days = 0;
            gt.Begin = 0;
            gt.Key = 0;

            for (int i = 0; i < gt.Maps.Count; i++)
            {
                foreach (PlayerObject player in gt.Maps[i].Players.ToArray()) // 送走会改动名单
                {
                    if (player == null || Envir.GetMap(player.BindMapIndex) is not { } home) continue;
                    player.Teleport(home, player.BindLocation);
                }
            }
        }

        public bool GTForSale(PlayerObject player, int price)
        {
            GTMap gt = LandMap;
            if (gt == null || price <= 0) return false;

            if (gt.Price > 0)
            {
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritoryAlreadyForSale), ChatType.System);
                return false;
            }

            gt.Price = price;
            GTPrice = price;
            NeedSave = true;
            return true;
        }

        public bool EndGTSale(PlayerObject player)
        {
            GTMap gt = LandMap;
            if (gt == null) return false;

            if (gt.Price <= 0)
            {
                player.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.TerritoryNotForSale), ChatType.System);
                return false;
            }

            gt.Price = 0;
            GTPrice = 0;
            NeedSave = true;
            return true;
        }

        public GuildBuff GetBuff(int Id)
        {
            for (int i = 0; i < BuffList.Count; i++ )
            {
                if (BuffList[i].Id == Id)
                {
                    return BuffList[i];
                }
            }
            return null;
        }

        public bool NewBuff(int Id, bool charge = true)
        {
            GuildBuffInfo info = Envir.FindGuildBuffInfo(Id);

            if (info == null)
            {
                return false;
            }

            if (GetBuff(Id) != null)
            {
                return false;
            }

            if (charge)
            {
                if (Info.SparePoints < info.PointsRequirement)
                    return false;

                if (info.TimeLimit > 0 && info.ActivationCost > 0)
                {
                    uint activationCost = (uint)info.ActivationCost;
                    if (Info.Gold < activationCost)
                        return false;
                }
            }

            GuildBuff buff = new GuildBuff()
            {
                Id = Id,
                Info = info,
                Active = true,
            };

            buff.ActiveTimeRemaining = buff.Info.TimeLimit;

            if (charge)
            {
                ChargeForBuff(buff);

                if (info.TimeLimit > 0 && info.ActivationCost > 0)
                {
                    uint activationCost = (uint)info.ActivationCost;
                    Info.Gold -= activationCost;
                    SendServerPacket(new ServerPackets.GuildStorageGoldChange() { Type = 2, Name = "", Amount = activationCost });
                }
            }

            BuffList.Add(buff);
            List<GuildBuff> NewBuff = new List<GuildBuff>
            {
                buff
            };

            SendServerPacket(new ServerPackets.GuildBuffList { ActiveBuffs = NewBuff });

            //now tell everyone our new sparepoints
            for (int i = 0; i < Ranks.Count; i++)
            {
                for (int j = 0; j < Ranks[i].Members.Count; j++)
                {
                    if (Ranks[i].Members[j].Player != null)
                    {
                        SendGuildStatus((PlayerObject)Ranks[i].Members[j].Player);
                    }
                }
            }

            NeedSave = true;
            RefreshAllStats();
            return true;
        }

        private void ChargeForBuff(GuildBuff buff)
        {
            if (buff == null) return;

            Info.SparePoints -= buff.Info.PointsRequirement;
        }

        public void ActivateBuff(int Id)
        {
            GuildBuff buff = GetBuff(Id);

            if (buff == null) return;
            if (buff.Active) return;//no point activating buffs if they have no time limit anyway

            if (Info.Gold < buff.Info.ActivationCost) return;

            buff.Active = true;
            buff.ActiveTimeRemaining = buff.Info.TimeLimit;

            Info.Gold -= (uint)buff.Info.ActivationCost;

            List<GuildBuff> NewBuff = new List<GuildBuff>
            {
                buff
            };

            SendServerPacket(new ServerPackets.GuildBuffList { ActiveBuffs = NewBuff });
            SendServerPacket(new ServerPackets.GuildStorageGoldChange() { Type = 2, Name = "", Amount = (uint)buff.Info.ActivationCost });

            NeedSave = true;

            RefreshAllStats();
        }

        public void RemoveAllBuffs()
        {
            //note this removes them all but doesnt reset the sparepoints!(should make some sort of 'refreshpoints' procedure for that
            SendServerPacket(new ServerPackets.GuildBuffList {Remove = 1, ActiveBuffs = BuffList});

            BuffList.Clear();
            RefreshAllStats();

            NeedSave = true;
        }      
    }

    public class GuildAtWar
    {
        public GuildObject GuildA;
        public GuildObject GuildB;
        public long TimeRemaining;

        public GuildAtWar(GuildObject a, GuildObject b)
        {
            GuildA = a;
            GuildB = b;

            GuildA.WarringGuilds.Add(GuildB);
            GuildB.WarringGuilds.Add(GuildA);

            TimeRemaining = Settings.Minute * Settings.Guild_WarTime;
        }

        internal void Forget()
        {
            GuildA.WarringGuilds.Remove(GuildB);
            GuildB.WarringGuilds.Remove(GuildA);
        }

        public void EndWar()
        {
            Forget();

            GuildA.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarEndedWithGuild), GuildB.Name), ChatType.Guild);
            GuildB.SendMessage(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.WarEndedWithGuild), GuildA.Name), ChatType.Guild);
            GuildA.UpdatePlayersColours();
            GuildB.UpdatePlayersColours();
        }
    }

    public class GuildItemVolume
    {
        public ItemInfo Item;
        public string ItemName;
        internal int SourceLine;
        public uint Amount;
    }
}
