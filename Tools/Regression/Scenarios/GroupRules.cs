using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1304, "组队经验分配和师徒关系")]
    public static async Task<string> GroupRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "组队师徒规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-GroupMentor");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 9 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对隔图、死亡和身边队友的经验份额，师徒加伤、练技能、拜师申请和解除时的经验";
    }

    internal static void RulesGroupMentor(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        Map here = new(new MapInfo { Index = 9, FileName = "验收甲" }), there = new(new MapInfo { Index = 10, FileName = "验收乙" });
        int number = 700;
        PlayerObject Person(string name, ushort level, Map map)
        {
            var account = new AccountInfo();
            var info = new CharacterInfo { Name = name, Index = ++number, Level = level, AccountInfo = account, Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            var player = new PlayerObject { Account = account, Info = info, CurrentMap = map, CurrentLocation = new Point(10, 10), AllowMentor = true };
            player.Stats = new Stats { [Stat.SkillGainMultiplier] = 1, [Stat.MentorDamageRatePercent] = 50 };
            player.Node = new LinkedListNode<MapObject>(player);
            player.MaxExperience = 0;
            world.Players.Add(player);
            return player;
        }
        Settings.ExpRate = 1;
        world.BuffInfoList.Clear();
        world.BuffInfoList.AddRange(BuffInfo.Load());
        PlayerObject hunter = Person("验收猎手", 40, here), mate = Person("验收队友", 40, here), far = Person("验收远人", 40, there);
        long Gain(PlayerObject who, params PlayerObject[] group)
        {
            foreach (var player in new[] { hunter, mate, far }) { player.Experience = 0; player.GroupMembers = null; }
            var list = group.ToList();
            foreach (var player in group) player.GroupMembers = list;
            hunter.WinExp(10000, 40);
            return who.Experience;
        }
        long alone = 0, pair = 0;
        Run("一个人和两个人", () =>
        {
            alone = Gain(hunter);
            pair = Gain(hunter, hunter, mate);
            Check.That(alone > 0 && pair > 0 && pair < alone && mate.Experience == pair, $"单人 {alone}，两人各 {pair}/{mate.Experience}");
        });
        Run("别的地图上的队友不分", () =>
        {
            long own = Gain(hunter, hunter, far);
            Check.That(own == alone && far.Experience == 0, $"自己 {own}，应为 {alone}");
            Check.That(Gain(hunter, hunter, mate, far) == pair, "三人里有一个隔图时份额不对");
        });
        Run("死了的队友不分", () =>
        {
            mate.Dead = true;
            try { Check.That(Gain(hunter, hunter, mate) == alone && mate.Experience == 0, $"自己 {hunter.Experience}，应为 {alone}"); }
            finally { mate.Dead = false; }
        });

        PlayerObject teacher = Person("验收师父", 60, here), pupil = Person("验收徒弟", 20, here), rival = Person("验收路人", 20, here);
        Run("申请不顶掉别人的", () =>
        {
            pupil.AddMentor(teacher.Info.Name);
            Check.That(teacher.MentorRequest == pupil, "申请没有送到");
            rival.AddMentor(teacher.Info.Name);
            Check.That(teacher.MentorRequest == pupil, "别人的申请被顶掉了");
            rival.Info.Class = MirClass.Wizard;
            rival.AddMentor(teacher.Info.Name);
            Check.That(teacher.MentorRequest == pupil, "不合条件的申请把别人的清掉了");
        });
        Run("申请的人不在线", () =>
        {
            world.Players.Remove(pupil);
            try { teacher.MentorReply(true); } finally { world.Players.Add(pupil); }
            Check.That(teacher.MentorRequest == null && teacher.Info.Mentor == 0, "关系不对");
        });
        void Bind()
        {
            teacher.Info.Mentor = pupil.Info.Index; teacher.Info.IsMentor = true;
            pupil.Info.Mentor = teacher.Info.Index; pupil.Info.IsMentor = false;
        }
        Run("徒弟练技能翻倍师父不翻", () =>
        {
            Bind();
            Settings.MentorSkillBoost = true;
            teacher.Buffs.Add(new Buff(BuffType.Mentor));
            pupil.Buffs.Add(new Buff(BuffType.Mentee));
            var group = new List<PlayerObject> { teacher, pupil };
            teacher.GroupMembers = pupil.GroupMembers = group;
            int Total(PlayerObject player)
            {
                var info = new MagicInfo { Spell = Spell.Fencing, Need1 = ushort.MaxValue, Need2 = ushort.MaxValue, Need3 = ushort.MaxValue };
                int sum = 0;
                for (int i = 0; i < 600; i++)
                {
                    var magic = new UserMagic(Spell.Fencing) { Info = info };
                    player.LevelMagic(magic);
                    sum += magic.Experience;
                }
                return sum;
            }
            int learner = Total(pupil), master = Total(teacher);
            Check.That(learner > master * 3 / 2, $"徒弟 {learner}，师父 {master}");
        });
        Run("师徒组队时师父加伤", () =>
        {
            var kind = new MonsterInfo { Index = 801, Name = "QaTarget", AI = 0, Level = 1 };
            kind.Stats[Stat.HP] = 1000000;
            int Hit(List<PlayerObject>? group)
            {
                teacher.GroupMembers = pupil.GroupMembers = group;
                var target = MonsterObject.GetMonster(kind);
                target.CurrentMap = here;
                target.CurrentLocation = new Point(11, 10);
                target.RefreshAll();
                target.DamageRate = target.ArmourRate = 1;
                target.SetHP(1000000);
                return target.Attacked(teacher, 1000, DefenceType.None, false);
            }
            int solo = Hit(null), taught = Hit([teacher, pupil]);
            Check.That(solo > 0 && taught == solo * 3 / 2, $"单人 {solo}，组队 {taught}");
        });
        Run("师父不在线也记经验", () =>
        {
            Bind();
            pupil.GroupMembers = teacher.GroupMembers = null;
            teacher.Info.Experience = 5;
            pupil.MenteeEXP = 321;
            world.Players.Remove(teacher);
            try { pupil.MentorBreak(); } finally { world.Players.Add(teacher); }
            Check.That(teacher.Info.Experience == 326 && pupil.MenteeEXP == 0 && teacher.Info.Mentor == 0 && pupil.Info.Mentor == 0, $"师父经验 {teacher.Info.Experience}");
        });
        Run("已有徒弟时答应申请", () =>
        {
            Bind();
            teacher.MentorRequest = rival;
            teacher.MentorReply(true);
            Check.That(teacher.MentorRequest == null && teacher.Info.Mentor == pupil.Info.Index, "申请还挂着");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
