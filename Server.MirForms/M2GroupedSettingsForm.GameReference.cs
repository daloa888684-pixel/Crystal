using Server.MirEnvir;

namespace Server;

internal sealed partial class M2GroupedSettingsForm
{
    private GroupBox[] PkReferences() =>
    [
        UnavailableGroup("人物等级与经验联动",
            "杀人增加等级", "被杀减少等级", "被杀减少经验", "杀人增加经验",
            "增加等级数", "减少等级数", "增加经验数", "减少经验数"),
        UnavailableGroup("等级保护",
            "PK 等级", "普通 PK 保护", "PK 保护等级", "红名 PK 保护等级",
            "红名保护等级差规则", "红名保护相差等级")
    ];

    private GroupBox[] DeathReferences() =>
    [
        UnavailableGroup("按装备位置控制爆率",
            "衣服", "武器", "勋章", "项链", "头盔", "左手", "右手", "斗笠", "宝石",
            "左戒", "右戒", "毒符", "腰带", "靴子", "军鼓", "马牌", "盾牌"),
        UnavailableGroup("死亡掉物品规则", "死亡掉金币", "保护背包物品", "死亡最多掉落")
    ];

    private void AddGameReferencePages()
    {
        IniPage("环境设置", "GoodsSystem.ini", "保存后生效。在线倍率同时显示真实人数和折算值。分类日志见主界面。",
            ("广播在线人数（默认值待调）", new[]
            {
                Choose("广播方式", "OnlineNotice", "Mode", "0", ("沿用原版", "0"), ("自定义", "1"), ("关闭", "2")),
                Number("倍率", "OnlineNotice", "Factor", 1, 1, 100),
                Number("间隔时间（秒）", "OnlineNotice", "Seconds", 300, 1, 86400)
            }),
            ("控制台显示信息（默认值待调）", new[]
            {
                Flag("GM 操作信息", "Console", "ShowGm", false),
                Flag("速度异常信息", "Console", "ShowSpeed", false),
                Flag("非法登录信息", "Console", "ShowLogin", false),
                Flag("异常错误信息", "Console", "ShowErrors", false)
            }),
            ("物品数据库倍率（默认值待调）", new[]
            {
                Number("物品一 · 买入（%）", "Goods", "BuyPercent", 100, 1, 1000),
                Number("物品二 · 卖出（%）", "Goods", "SellPercent", 100, 1, 1000)
            }));

        var shoutLevel = Spin("MinimumShoutLevel", Settings.MinimumShoutLevel, 1, ushort.MaxValue);
        var nationLevel = Spin("MinimumNationLevel", Settings.MinimumNationLevel, 0, ushort.MaxValue);
        var whisperLevel = new CheckBox { Name = "ShowWhisperLevel", Text = "显示私聊发送者等级", AutoSize = true, Checked = Settings.ShowWhisperLevel };
        var whisperSuffix = new TextBox { Name = "WhisperLevelSuffix", MaxLength = 12, Text = Settings.WhisperLevelSuffix };
        var messages = Page("信息控制", "普通喊话、国家消息和私聊等级立即生效。国家消息填 0 不加等级门槛。", () =>
        {
            string suffix = whisperSuffix.Text.Trim();
            if (suffix.Length == 0) suffix = "级";
            if (suffix.Length > 12 || suffix.Contains('=') || suffix.Any(char.IsControl))
                throw new InvalidOperationException("私聊等级后缀最多 12 字，请勿输入等号或控制字符。");
            Settings.ApplySetup(() =>
            {
                Settings.MinimumShoutLevel = (int)shoutLevel.Value;
                Settings.MinimumNationLevel = (int)nationLevel.Value;
                Settings.ShowWhisperLevel = whisperLevel.Checked;
                Settings.WhisperLevelSuffix = suffix;
            });
            whisperSuffix.Text = suffix;
        });
        M2OptionLayout.ArrangePage(messages,
            [M2OptionLayout.Group("聊天等级限制", ("普通喊话最低等级", shoutLevel)),
             M2OptionLayout.Group("其他频道（默认值待调）", ("国家消息等级", nationLevel))],
            [M2OptionLayout.Group("私聊信息", (null, whisperLevel), ("等级后缀", whisperSuffix))]);

        AddChatColourPage();
        AddScriptZoneNamePage();

        ReferencePage("游戏速度",
            UnavailableGroup("操作包数量", "包数量限制", "超速掉线", "过滤值", "限制魔法包", "限制攻击包", "启用包数量控制"),
            UnavailableGroup("操作延时上限", "攻击延时上限", "魔法延时上限", "跑步延时上限",
                "走路延时上限", "转向延时上限", "挖肉延时上限"),
            UnavailableGroup("操作间隔（毫秒）", "转向间隔", "挖肉间隔", "手动用药间隔", "跑位攻击间隔",
                "跑位魔法间隔", "点击 NPC 间隔"),
            UnavailableGroup("单类操作包数量", "攻击", "魔法", "跑步", "走路", "转向", "挖肉"),
            UnavailableGroup("特殊速度处理", "停顿操作处理", "反弹卡刀处理", "自动调整攻击帧速"),
            UnavailableGroup("动作加速检测", "启用动作加速检测"),
            ActionLimits("攻击"), ActionLimits("魔法"), ActionLimits("走路"), ActionLimits("跑步"));

        var breakWearable = new CheckBox
        {
            Name = "DeleteItemDuraZero", AutoSize = true, Checked = Settings.DeleteItemDuraZero,
            Text = "装备持久为 0 时移除"
        };
        var gameRules = Page("游戏选项（1）", "保存后应用于人物的穿戴装备。", () => Settings.ApplySetup(() =>
            Settings.DeleteItemDuraZero = breakWearable.Checked));
        M2OptionLayout.ArrangePage(gameRules,
            [M2OptionLayout.Group("装备", (null, breakWearable)),
             M2OptionLayout.Group("测试服新人设置", (null, Open("打开测试服新人设置", () => new ConfigForm(ConfigForm.SetupPage.Permissions))))],
            [UnavailableGroup("试玩与计费", "试玩模式金币限制", "试玩等级", "试玩模式使用仓库", "免费模式")]);

        var dropGoldLimit = new NumericUpDown
        {
            Name = "ManualDropGoldLimit", Maximum = uint.MaxValue, Value = Settings.ManualDropGoldLimit
        };
        var restrictions = Page("游戏选项（4）", "保存后应用于手动丢弃金币。", () => Settings.ApplySetup(() =>
            Settings.ManualDropGoldLimit = (uint)dropGoldLimit.Value));
        Control[] groups = [
            UnavailableGroup("用药与中毒", "吃药恢复基数", "红毒减防和持久比例", "绿毒掉血间隔"),
            UnavailableGroup("交易和丢弃", "交易禁止取回物品", "物品丢弃价格限制"),
            M2OptionLayout.Group("手动丢弃金币", ("每次上限（0 无额外限制）", dropGoldLimit)),
            UnavailableGroup("魔法恢复", "人物恢复速度", "怪物恢复速度", "怪物恢复基数"),
            UnavailableGroup("体力恢复", "人物恢复速度", "怪物恢复速度", "怪物恢复基数"),
            UnavailableGroup("挑战规则", "挑战间隔", "确认挑战", "挑战禁止取回物品", "禁止挑战")];
        M2OptionLayout.ArrangePage(restrictions, groups.Chunk(2).ToArray());

        AddStatusControlPage();

        var rules = WorldCoordinateRules.Saved;
        var safeRadius = Spin("SafeRadius", rules.SafeRadius, 0, WorldCoordinateRules.MaxRadius);
        var newRoleRadius = Spin("NewRoleRadius", rules.NewRoleRadius, 0, WorldCoordinateRules.MaxRadius);
        var emergencyMap = new TextBox { Name = "EmergencyMap", MaxLength = 128, Text = rules.EmergencyMap };
        var emergencyX = Spin("EmergencyX", rules.EmergencyX, 0, ushort.MaxValue);
        var emergencyY = Spin("EmergencyY", rules.EmergencyY, 0, ushort.MaxValue);
        var coordinates = Page("坐标范围", "半径为 0 时沿用底板，地图留空时关闭应急回城。保存后重启服务端生效。", () =>
            WorldCoordinateRules.Update(new WorldCoordinateRules.Options((int)safeRadius.Value, (int)newRoleRadius.Value,
                emergencyMap.Text, (int)emergencyX.Value, (int)emergencyY.Value)));
        var jail = new Button { Text = "打开监狱坐标设置", AutoSize = true };
        jail.Click += (_, _) => _tabs.SelectedTab = _tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "人物死亡与坐标");
        M2OptionLayout.ArrangePage(coordinates,
            [M2OptionLayout.Group("地图坐标",
                (null, Open("打开地图信息", () => new MapInfoForm())), (null, jail))],
            [M2OptionLayout.Group($"全服坐标范围（{WorldCoordinateRules.DefaultTuningLabel}）",
                ("默认安全区半径（格）", safeRadius), ("默认新人出生半径（格）", newRoleRadius)),
             M2OptionLayout.Group($"全服应急回城点（{WorldCoordinateRules.DefaultTuningLabel}）",
                 ("地图资源键", emergencyMap), ("X 坐标", emergencyX), ("Y 坐标", emergencyY))]);

        GroupBox ActionLimits(string action) =>
            action == "走路"
                ? UnavailableGroup(action + "加速检测", "允许次数", "连续超速次数", "调试显示")
                : UnavailableGroup(action + "加速检测", "允许次数", "判定严格度", "连续超速次数", "调试显示");
    }

    private void AddScriptZoneNamePage()
    {
        var name = new TextBox { Name = "ScriptZoneName", Text = ScriptZoneName.ReadSaved() };
        var page = Page("区服名称配置", "脚本区服名供 <$SERVERNAME> 使用，通常在五秒内读回。登录器列表使用登录器自己的区服设置。", () =>
        {
            ScriptZoneName.Save(name.Text);
            name.Text = ScriptZoneName.ReadSaved();
        });
        M2OptionLayout.ArrangePage(page,
            [M2OptionLayout.Group("脚本使用的区服名（默认值待调）", ("区服名称", name))]);
    }

    private void AddStatusControlPage()
    {
        var rules = StatusControlRules.Saved;
        var walk = Action("AllowParalysedWalk", "麻痹时允许走动", ParalysisActions.Walk);
        var run = Action("AllowParalysedRun", "麻痹时允许跑动", ParalysisActions.Run);
        var attack = Action("AllowParalysedAttack", "麻痹时允许攻击", ParalysisActions.Attack);
        var cast = Action("AllowParalysedCast", "麻痹时允许魔法", ParalysisActions.Cast);
        var mode = new ComboBox { Name = "ForcedAttackMode", DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange(["沿用角色设置", "和平", "组队", "行会", "敌对行会", "红褐名", "全体"]);
        mode.SelectedIndex = rules.ForcedAttackMode.HasValue ? (int)rules.ForcedAttackMode.Value + 1 : 0;

        var page = Page("状态控制", "修改后重启服务端生效。麻痹操作只处理人物的普通麻痹。", () =>
        {
            ParalysisActions allowed = ParalysisActions.None;
            if (walk.Checked) allowed |= ParalysisActions.Walk;
            if (run.Checked) allowed |= ParalysisActions.Run;
            if (attack.Checked) allowed |= ParalysisActions.Attack;
            if (cast.Checked) allowed |= ParalysisActions.Cast;
            AttackMode? selected = mode.SelectedIndex == 0 ? null : (AttackMode)(mode.SelectedIndex - 1);
            StatusControlRules.Update(new StatusControlRules.Options(allowed, selected));
        });
        M2OptionLayout.ArrangePage(page,
            [M2OptionLayout.Group($"麻痹操作（{StatusControlRules.DefaultTuningLabel}）",
                 (null, walk), (null, run), (null, attack), (null, cast)),
             M2OptionLayout.Group($"攻击模式（{StatusControlRules.DefaultTuningLabel}）", ("全服攻击模式", mode))]);

        CheckBox Action(string name, string text, ParalysisActions value) =>
            new() { Name = name, Text = text, Checked = rules.Allowed.HasFlag(value), AutoSize = true };
    }

    private void AddChatColourPage()
    {
        var input = new List<(ChatColours.Channel Channel, TextBox Text, TextBox Background)>();
        string[] order = ["组队聊天", "传音筒", "国家聊天", "喊话", "红色提示", "蓝色提示", "普通聊天",
            "绿色提示", "千里传音", "私聊", "物品掉落提示", "行会聊天", "祝福语", "GM 私聊"];
        var channels = ChatColours.Channels.ToDictionary(channel => channel.Caption);
        Control[] groups = order.Select(caption =>
        {
            if (!channels.TryGetValue(caption, out var channel))
                return UnavailableGroup(caption, "文字颜色", "背景颜色");
            var pair = ChatColours.Get(channel);
            var text = new TextBox { Name = channel.Key + "Text", Text = pair.Text, MaxLength = 7, Width = 105 };
            var back = new TextBox { Name = channel.Key + "Background", Text = pair.Background, MaxLength = 7, Width = 105 };
            input.Add((channel, text, back));
            string title = channel.TuningPending ? $"{caption}（{ChatColours.DefaultTuningLabel}）" : caption;
            return M2OptionLayout.Group(title, ("文字颜色", text), ("背景颜色", back));
        }).ToArray();
        var page = Page("文字颜色", "填 #RRGGBB 或留空沿用原色。GM 发信、两种卷轴、国家、祝福和掉落保存生效，其余重登。",
            () => ChatColours.Update(input.Select(item => (item.Channel, item.Text.Text, item.Background.Text))));
        M2OptionLayout.ArrangePage(page, groups.Chunk(2).ToArray());
    }

    private void ReferencePage(string caption, params Control[] groups)
    {
        var page = Page(caption, "灰色项目暂未实现。");
        M2OptionLayout.ArrangePage(page, groups.Chunk(2).ToArray());
    }
}

