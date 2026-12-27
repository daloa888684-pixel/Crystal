using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

/// <summary>人物改名以后，把新名字发给在线的人，不用重新登录。脚本改名和合区改名都走这里。</summary>
internal static class NameRefresh
{
    internal static void Send(Envir world, CharacterInfo role)
    {
        if (role.Player is PlayerObject player && player.Node != null)
        {
            var renamed = new S.ObjectName { ObjectID = player.ObjectID, Name = role.Name };
            player.Enqueue(renamed);
            player.Broadcast(renamed);
            foreach (MonsterObject pet in player.Pets) // 宝宝名字后面带着主人名，客户端靠它认是不是自己的
                if (!pet.Dead && pet.Node != null) pet.Broadcast(new S.ObjectName { ObjectID = pet.ObjectID, Name = pet.Name });
        }

        foreach (PlayerObject other in world.Players.ToArray())
        {
            other.Enqueue(new S.UserName { Id = (uint)role.Index, Name = role.Name });
            if (other.MyGuild != null && other.MyGuild.Ranks.Any(rank => rank.Members.Any(member => member.Id == role.Index)))
                other.Enqueue(new S.GuildMemberChange { Name = role.Name, Status = 5 }); // 名单变了，下次看的时候重新要
            if (other.Info.Friends.Any(friend => friend.Index == role.Index)) other.GetFriends();
            if (other.Info.Index == role.Index) continue;
            if (other.Info.Married == role.Index) other.GetRelationship(false);
            if (other.Info.Mentor == role.Index) other.GetMentor(false);
        }
    }
}
