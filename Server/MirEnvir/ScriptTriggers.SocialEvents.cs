using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir
{
    public static partial class ScriptTriggers
    {
        internal static readonly string[] SocialPageNames =
        {
            "CreateGroup", "AddGroupMember", "LeaveGroup", "KickGroupMember",
            "JoinGuildBefore", "JoinGuild", "LeaveGuild", "CreateGuildBefore", "GuildNoticeChanged",
            "TradeBefore", "TradeComplete", "StoreItem", "TakeBackItem",
            "KillOtherSlave", "SlaveDied", "SlaveLevelUp", "GetSlave",
            "Triggerchat", "ClickNPC", "QueryUserState", "ConfirmMove", "ConfirmDearRecall", "ConfirmMasterRecall",
            "CastleWarStart", "CastleWarSoonEnd", "CastleWarEnd", "CastleTaken",
            "BeginCastle", "BattleCastle", "EndCastleHint", "EndCastle",
            "LookHumInfo", "ReadMail", "GetMailItem",
            "GroupCreate",
            "DealBefore", "DealEnd",
            "GroupAddMember", "GroupDelMember",
            "ConfirmGuildAddMember", "GuildAddMember", "GuildDelMember",
            "StartGroup",
            "SlaveDie", "KillSlave",
            "SaveStorageItem", "TakeStorageItem",
            "GuildRankChangeBefore",
            "MobTreachery"
        };

        internal const string GroupCreationMark = "__GROUPCREATION";
        internal const string GuildAdmissionMark = "__GUILDADMISSION";
        internal const string GuildAdmissionBlocked = "__GUILDADMISSIONBLOCKED";

        private static Dictionary<string, string> SocialArgs(IEnumerable<(string Key, string Value)> values)
        {
            var args = new Dictionary<string, string>();
            foreach (var (key, value) in values) args[key] = value ?? string.Empty;
            return args;
        }

        internal static void SocialEvent(PlayerObject player, string name, params (string Key, string Value)[] values)
        {
            if (player?.Node == null) return;
            var keys = GomKeys(name, name);
            if (keys != null) Enqueue(player, keys, SocialArgs(values));
            else if (name == "LeaveGuild" && GomKeys("GuildDelMember", "GuildDelMember") is { } guildKeys)
                Enqueue(player, guildKeys, SocialArgs(values));
            else if (name == "CreateGroup" && GomKeys("GroupCreate", "GroupCreate") is { } legacyKeys)
            {
                var args = SocialArgs(values);
                args["S0"] = args.GetValueOrDefault("MEMBERNAME", string.Empty);
                Enqueue(player, legacyKeys, args);
            }
        }

        internal static bool BeforeGroupCreation(PlayerObject leader, PlayerObject firstMember)
        {
            var keys = GomKeys("StartGroup", "StartGroup");
            return keys == null || RunIntercept(leader, keys, new Dictionary<string, string>
            {
                [GroupCreationMark] = "1",
                ["LEADERNAME"] = leader.Name,
                ["MEMBERNAME"] = firstMember.Name
            });
        }

        internal static void GroupLeaderMemberEvent(PlayerObject leader, string memberName, bool added)
        {
            if (leader?.Node == null) return;
            if (added && GomKeys("AddGroupMember", "AddGroupMember") is { } nativeKeys)
            {
                Enqueue(leader, nativeKeys, SocialArgs(new[] { ("LEADERNAME", leader.Name), ("MEMBERNAME", memberName) }));
                return;
            }

            string alias = added ? "GroupAddMember" : "GroupDelMember";
            if (GomKeys(alias, alias) is { } keys)
                Enqueue(leader, keys, SocialArgs(new[]
                {
                    ("LEADERNAME", leader.Name), ("MEMBERNAME", memberName), ("S0", memberName)
                }));
        }

        internal static void OtherPlayerInspected(PlayerObject viewer, string targetName)
        {
            if (viewer?.Node == null || HasGomTrigger("QueryUserState", "QueryUserState")) return;
            SocialEvent(viewer, "LookHumInfo", ("LOOKHUMNAME", targetName), ("TARGETNAME", targetName));
        }

        internal static bool BeforeSocialEvent(PlayerObject player, string name, params (string Key, string Value)[] values)
        {
            if (player?.Node == null) return true;
            var keys = GomKeys(name, name);
            if (keys == null && name == "TradeBefore")
                keys = GomKeys("DealBefore", "DealBefore");
            if (name == "ConfirmDearRecall" && values.Contains(("RECALLTYPE", "师徒"))) // GOM 的师徒传送单独一页；没写就还跑夫妻那页（claude/gom-cmd3-places）
                keys = GomKeys("ConfirmMasterRecall", "ConfirmMasterRecall") ?? keys;
            return keys == null || RunIntercept(player, keys, SocialArgs(values));
        }

        internal static bool BeforeGuildAdmission(PlayerObject player, GuildObject guild)
        {
            if (player?.Node == null) return true;

            var keys = GomKeys("JoinGuildBefore", "JoinGuildBefore");
            if (keys != null)
                return RunIntercept(player, keys, SocialArgs(new[] { ("GUILDNAME", guild.Name) }));

            keys = GomKeys("ConfirmGuildAddMember", "ConfirmGuildAddMember");
            if (keys == null) return true;

            var args = new Dictionary<string, string>
            {
                [GuildAdmissionMark] = "1",
                ["GUILDNAME"] = guild.Name,
                ["CURRRTARGETNAME"] = player.Name,
                ["PARAM1"] = guild.Name,
                ["PARAM2"] = guild.Info.Membercount.ToString(CultureInfo.InvariantCulture)
            };
            return RunIntercept(player, keys, args) && !args.ContainsKey(GuildAdmissionBlocked);
        }

        internal static void PlayerJoinedGuild(PlayerObject player, GuildObject guild)
        {
            if (player?.Node == null) return;
            var keys = GomKeys("JoinGuild", "JoinGuild");
            if (keys != null)
                Enqueue(player, keys, SocialArgs(new[] { ("GUILDNAME", guild.Name) }));
            else if (GomKeys("GuildAddMember", "GuildAddMember") is { } aliasKeys)
                Enqueue(player, aliasKeys, new Dictionary<string, string>
                {
                    ["GUILDNAME"] = guild.Name,
                    ["GUILDMEMBERCNT"] = guild.Info.Membercount.ToString(CultureInfo.InvariantCulture)
                });
        }

        internal static void PlayerTradeCompleted(PlayerObject player, string targetName, ulong lastItemId, ulong itemCount)
        {
            if (player?.Node == null) return;
            var keys = GomKeys("TradeComplete", "TradeComplete");
            if (keys != null)
                Enqueue(player, keys, SocialArgs(new[] { ("TARGETNAME", targetName) }));
            else if (GomKeys("DealEnd", "DealEnd") is { } dealKeys)
            {
                var args = SocialArgs(new[]
                {
                    ("TARGETNAME", targetName),
                    ("PARAM1", lastItemId.ToString(CultureInfo.InvariantCulture)),
                    ("PARAM2", itemCount.ToString(CultureInfo.InvariantCulture)),
                    ("PARAM3", targetName)
                });
                Enqueue(player, dealKeys, args);
            }
        }

        internal static bool BeforePlayerChat(PlayerObject player, string message)
        {
            if (!HasGomTrigger("Triggerchat", "Triggerchat")) return true;
            return BeforeSocialEvent(player, "Triggerchat", ("CHATMSG", message));
        }

        internal static void StorageEvent(PlayerObject player, string name, UserItem item, int from, int to)
        {
            if (player?.Node == null || item?.Info == null) return;
            var keys = GomKeys(name, name);
            bool legacy = keys == null;
            if (legacy)
            {
                string alias = name == "StoreItem" ? "SaveStorageItem" : "TakeStorageItem";
                keys = GomKeys(alias, alias);
                if (keys == null) return;
            }

            var args = new Dictionary<string, string>
            {
                ["ITEMCODE"] = item.Info.Name,
                ["ITEMNAME"] = item.Info.FriendlyName,
                ["CURITEMMAKEINDEX"] = item.UniqueID.ToString(CultureInfo.InvariantCulture),
                ["FROMSLOT"] = from.ToString(CultureInfo.InvariantCulture),
                ["TOSLOT"] = to.ToString(CultureInfo.InvariantCulture),
            };

            if (legacy)
            {
                var details = ItemInstanceStore.Read(item);
                args["CURITEMNAME"] = item.Info.Name;
                args["G_CURRTEMNAME"] = string.IsNullOrEmpty(details.Name) ? item.Info.FriendlyName : details.Name;
                args["CURRTEMINDEX"] = item.Info.Index.ToString(CultureInfo.InvariantCulture);
                args["CURRTEMSHAPE"] = item.Info.Shape.ToString(CultureInfo.InvariantCulture);
                args["CURRTEMLOOKS"] = item.Info.Image.ToString(CultureInfo.InvariantCulture);
                args["CURITEMDURA"] = item.CurrentDura.ToString(CultureInfo.InvariantCulture);
                args["CURRTEMDURAMAX"] = item.MaxDura.ToString(CultureInfo.InvariantCulture);
                args["ITEMTYPE"] = ((byte)item.Info.Type).ToString(CultureInfo.InvariantCulture);
                args["ITEMCOLORARGB"] = details.Color.ToString(CultureInfo.InvariantCulture);
            }

            Enqueue(player, keys, args);
        }

        private static PlayerObject PetOwner(MapObject actor) => actor as PlayerObject ?? (actor as HeroObject)?.Owner;

        internal static void PetSocialEvent(string name, MapObject master, MonsterObject pet)
        {
            if (pet.Race != ObjectType.Monster || PetOwner(master) is not { Node: not null } owner) return;

            var keys = GomKeys(name, name);
            if (keys == null && name == "SlaveDied") keys = GomKeys("SlaveDie", "SlaveDie");
            if (keys == null && name == "SlaveLevelUp") keys = GomKeys("SlaveLevel", "SlaveLevel"); //claude/gom-cmd3-combat
            if (keys == null) return;

            var args = SocialArgs(new[]
            {
                ("SLAVENAME", pet.Info.GameName),
                ("SLAVECODE", pet.Info.Name),
                ("SLAVELEVEL", pet.PetLevel.ToString(CultureInfo.InvariantCulture)),
                ("CURRRSLAVENAME", pet.Info.GameName)
            });
            if (name == "MobTreachery")
            {
                args["MOBTREACHERYNAME"] = pet.Info.GameName;
                args["OWNERNAME"] = owner.Name;
            }
            Enqueue(owner, keys, args);
        }

        internal static void PetDied(MonsterObject pet, MapObject deathAttacker)
        {
            if (pet.Master == null || pet.Race != ObjectType.Monster) return;
            PetSocialEvent("SlaveDied", pet.Master, pet);

            var victim = PetOwner(pet.Master);
            var keys = GomKeys("KillOtherSlave", "KillOtherSlave");
            if (keys != null)
            {
                var existingKiller = PetOwner(pet.EXPOwner);
                if (existingKiller?.Node != null && existingKiller != victim)
                    Enqueue(existingKiller, keys, SocialArgs(new[] { ("SLAVENAME", pet.Info.GameName), ("OWNERNAME", victim?.Name) }));
                return;
            }

            keys = GomKeys("KillSlave", "KillSlave");
            var killer = PetOwner(deathAttacker);
            if (keys == null || killer?.Node == null || victim == null || killer == victim) return;

            Enqueue(killer, keys, SocialArgs(new[]
            {
                ("SLAVENAME", pet.Info.GameName),
                ("CURRRSLAVENAME", pet.Info.GameName),
                ("KILLSLAVECODE", pet.Info.Name),
                ("OWNERNAME", victim.Name)
            }));
        }

        internal static void CastleEvent(ConquestObject castle, string name)
        {
            if (!HasGomTrigger(name, name)) return;
            foreach (var player in Envir.Players)
                SocialEvent(player, name, ("CASTLENAME", castle.Info.Name), ("GUILDNAME", castle.Guild?.Name));
        }
    }
}
