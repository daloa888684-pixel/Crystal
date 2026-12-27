using Client.MirObjects;
using Client.MirScenes.Dialogs;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    /// <summary>自己在线改了名：头顶、人物面板、队伍和行会这些按名字认自己的地方一起换。</summary>
    private void OwnNameChanged(string name)
    {
        string old = User.Name;
        if (string.IsNullOrEmpty(name) || old == name) return;

        User.Name = name;
        Settings.SaveTrackedQuests(name); // 任务追踪按人物名存，不带过去的话下次登录就空了
        AutoPlay.EnsureLoaded();          // 内挂设置也按人物名存，照现在的带过去
        AutoPlay.SaveConfig();

        for (int i = 0; i < GroupDialog.GroupList.Count; i++)
            if (GroupDialog.GroupList[i] == old) GroupDialog.GroupList[i] = name;

        GuildDialog.MembersChanged = true;
        if (MentorDialog.Visible) MentorDialog.UpdateInterface();
        if (RelationshipDialog.Visible) RelationshipDialog.UpdateInterface();
    }
}
