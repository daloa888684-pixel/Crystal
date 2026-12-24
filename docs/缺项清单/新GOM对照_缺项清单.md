# 雄哥引擎 × 新 GOM 说明书：缺项清单

- 来源：用户发的《新GOM.chm》（GameOfMir 引擎使用说明书，含 2025–2026 更新）。共 798 页，22 页目录有但 CHM 里没内容（见文末）。
- 对照基线：`crystal/雄哥引擎脚本命令手册.md`（claude/test-all-6 + PR #24 背包专属栏 + #25 NPC 排版）。
- 按意思对照，不按名字。GOM 里同一件事常有好几个命令，这里合成一行。
- 难度：**小** = 只改服务端脚本命令，半天到一天；**中** = 要动客户端或加新配置表；**大** = 新系统。
- 逐页命令索引（命令 → 页面）在 `crystal/参考资料/新GOM命令索引.md`，后面的线程查 GOM 原文就看那份。
- 和旧清单 `主流引擎对照_缺项清单.md` 的关系：那份是按 996/GOM/翎风大方向列的，这份是按新 GOM 说明书逐条命令列的，更细。旧清单里已经做掉的（物品框、附加属性、自定义 BUFF、拦截触发、字符串、主界面按钮、NPC 排版）这里不再算缺。

---

## (a) GOM 有、我们没有的脚本命令

### a1. 判断流程

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `#OR`、`#IF(n)` | 判断里写"或"：几个条件满足任意一个（或满足 n 个）就成立 | 小 |
| `NOT 命令` | 任何判断前加 NOT 取反 | 小 |
| `While` / `Loopgoto … endloop` | 循环执行一段脚本若干次 | 小 |
| `RandomGoto 母 子:@页面…` | 按几率随机跳到几个页面之一 | 小 |
| `GOTO @页(参数\|N$返回值)`、`CALLEX` | 跳页带返回值；多个脚本里同名标签一起调用 | 中 |
| `MessageBox 文字 @确定 @取消` | 弹出确认框，点确定/取消跳不同页面 | 小 |
| `CHECKMOD` / `CALCUMOD` | 取余数判断（每 N 次一循环之类） | 小 |
| `MUL` `DIV` `PERCENT` `CalcPer` `FORMULATION` | 乘除、百分比、整条数学表达式 | 小（CALC 已能做加减，补乘除和表达式） |
| `DAYOFMONTH` / `MONTHOFYEAR` | 判断今天是几号、几月 | 小 |
| `RANDOMEX 子 母` | 子/母写法的几率判断 | 小 |
| `GetRandomNumbers` / `GetRandomTexts` | 一次取一组不重复的随机数 / 随机文字 | 小 |

### a2. 人物判断

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `CHECKHP` `CHECKMP` `CHECKHPPER` `CHECKMPPER` | 当前血、蓝，及血蓝百分比 | 小 |
| `CHECKEXP` | 当前经验 | 小 |
| `CHECKDC` `CHECKMC` `CHECKSC` | 攻、魔、道上下限（我们 CHECKSTAT 能查部分，缺上下限分开写法） | 小 |
| `CHECKSKILL` / `CheckMagicName` | 学没学某技能、技能等级 | 小 |
| `CHECKUSEITEM 位置` / `CHECKITEMW 物品` / `CHECKITEMTYPE` | 某装备位有没有东西、身上有没有戴指定物品、身上装备类型 | 小 |
| `CheckItemDura` | 身上某件装备的持久 | 小 |
| `INSAFEZONE` | 在不在安全区 | 小 |
| `CHECKONLINE 名字` / `ONLINELONGMIN` | 指定玩家在不在线；本次在线时长 | 小 |
| `CHECKPOSELEVEL` `CHECKPOSEGENDER` `CHECKPOSEDIR` / `GETPOSENAME` | 面对面那个人的等级、性别、是否面对面、名字（结婚、拜师脚本用） | 小 |
| `IsHigh` | 自己是不是全服在线攻/魔/道/防/PK 最高 | 小 |
| `CheckAttackMode` | 当前攻击模式 | 小 |
| `CHECKIPLIST` `CHECKACCOUNTLIST` `CHECKNAMEIPLIST` `CHECKACCOUNTIPLIST` | 登录 IP、账号在不在名单里（防小号、内部号） | 小 |
| `CHECKMEMBERLEVEL` `CHECKMEMBERTYPE` | 会员等级、会员类型 | 小（变量能代替，可做成正式命令） |
| `CHECKUSERDATE` / `CHECKNAMEDATETIMELIST` | 名单里的会员还剩几天 | 小 |
| `CHECKBONUSPOINT` | 剩余可分配属性点 | 中（要先有属性点系统，见 b） |
| `CHECKGAMEPOINT` `CHECKGAMEDIAMOND` `CHECKGAMEGLORY` `CHECKCREDITPOINT` `CHECKGAMEGOLDEX` | 泡点、金刚石、荣誉、声望、新游戏点等多种货币 | 中（要先有多货币） |
| `CheckOffline` | 是不是离线挂机中 | 中（要先有离线挂机） |
| `KillByHum` / `PlayDie` / `CheckKillMonName` / `HITMON` | 被人还是被怪杀；杀死的怪名；正在打的怪名（触发里已有部分文字替换） | 小 |
| `Checkfirstblood` | 一段时间内是不是第一次打这个目标（首刀） | 小 |
| `CheckSuckDamage` | 伤害吸收值 | 小 |
| `CheckNotDropItemCount` | 剩余"死亡不掉装备"次数 | 中（配合投保/保护次数） |

### a3. 人物动作

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `KICK` / `KICKALLPLAY` / `KICKOFFLINE` | 踢指定人、踢全服、踢挂机号 | 小 |
| `KILL`（杀死人物）/ `REALIVE`（复活） | 脚本杀死、复活自己 | 小 |
| `LOGOUT` / `SoftClose` | 强制小退；配合触发禁止小退 | 小 |
| `GOHOME` | 回到回城点 | 小 |
| `KILLMONEXPRATE 倍数 秒` / `POWERRATE` / `KILLMONBURSTRATE` | 个人杀怪经验倍数、攻击倍数、爆率倍数，带时长（双倍卡、会员） | 小 |
| `HighLevelKillMonFixExp` | 高等级打低级怪经验不衰减 | 小 |
| `CHANGEEXP` 扩展 / `HUMANHP` `ADDHPPER` | 按百分比加减血蓝 | 小 |
| `GETHUMVAR` / `SETHUMVAR` | 读、写别的在线玩家的变量（转账、师徒、排行） | 小 |
| `MAKEPOSION` / `Detoxifcation` | 给自己加中毒、麻痹等状态；解毒 | 小 |
| `GetStateValue` / `CheckStateValue` | 取、查中毒等状态剩余时间 | 小 |
| `CHANGENAMECOLOR` / `SETBODYCOLOR` / `TestStatus` | 改名字颜色、身体颜色 | 小 |
| `ChangeAttatckMode` / `SetHumAttackMode` | 强制切攻击模式 | 小 |
| `CHANGEMODE` | 切无敌、隐身、管理模式 | 小 |
| `THROUGHHUM` | 能不能穿人、穿怪 | 小 |
| `SetSuckDamage` / `STRUCKDAMAGEABSORB` | 设伤害吸收；吸收指定怪物的伤害 | 小 |
| `ChangeDamage` / `SetNextDamage` | 改人对人/对怪的最终伤害倍数；设下一次攻击伤害（二次伤害） | 小（我们有 SETDAMAGE/DAMAGERATE，只能在触发里用） |
| `ClearSkillWaitTime` / `SetSkillDecCD` | 清技能冷却；减技能冷却 | 小 |
| `SKILLLEVEL` / `CHANGETRANPOINT` | 直接调技能等级、修炼点 | 小 |
| `DELNOJOBSKILL` / `CLEARSKILL` | 删非本职业技能、删全部技能 | 小 |
| `SetSkillPower` / `GetSkillPower` | 调某技能威力 | 中 |
| `CURRRUSEMAGICID` 等释放技能命令 | 脚本让人物放某技能（不耗蓝、不用学） | 中 |
| `ChangeSpeed` | 临时改走、跑、攻击速度 | 中 |
| `changeAppr` | 变身成怪物外形，带时长 | 中 |
| `AUTOGOTOXY` / `GotoNow` | 自动走到某地图某坐标（寻路） | 中（客户端） |
| `RecallSelf` | 召唤自己的分身 | 大 |
| `ChangeBodySize` | 改体型大小 | 大（客户端） |
| `NotDropItemCount` | 设"死亡不掉装备"次数 | 中 |
| `Gmexecute` | 脚本执行一条 GM 命令 | 小 |
| `SetShadowShow` | 跑步残影效果 | 中（客户端） |

### a4. 物品

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `GetItemsNumber` / `GetItemCount` | 背包里某物品数量、某位置物品数存进变量 | 小 |
| `GetUserItemName` / `GetItemNameByMakeIndex` | 取某装备位的装备名；按唯一 ID 取物品名 | 小 |
| `GIVE` 扩展参数 | 给物品时直接带极品属性、绑定、限时 | 中 |
| `Take` 扩展（部分匹配）/ `TakeEx` | 按名字前缀收物品；把身上装备脱到背包 | 小 |
| `SetItemBind` `SetItemState` `CheckItemBind` `CheckItemState` | 物品绑定人物、绑定状态（禁扔、禁交易、禁存仓） | 中 |
| `ChangeItemName` / `ChangeName` | 给某件装备改显示名 | 中 |
| `ChangeItemNameColor` / `CheckItemNameColor` | 改、查装备名字颜色 | 中 |
| `SetItemFlag` / `CheckItemFlag` | 在物品上存标记（随物品走） | 中 |
| `ChangeItemDura` | 改装备当前/最大持久 | 小 |
| `GETITEMCREATEINFO` / `CHANGEMAKEITEMINFO` | 物品来源信息（谁打的、哪张图、什么时间） | 中 |
| `GetDBItemFieldValue` / `GetAllDBItemFieldValue` / `GetDBMonsterFieldValue` | 读物品/怪物数据库字段到变量；全身装备某字段总和 | 小 |
| `LoopBagItems` / `DelItemByMakeIndex` / `CheckBagItem` | 遍历背包物品；按唯一 ID 删、查 | 中 |
| `EatItem` | 批量使用叠加药品 | 小 |
| `AutoTakeOnItem` / `TakeOnItem` / `OpenAutoUsePickItem` | 自动穿背包里的装备（新人出生自动穿） | 小 |
| `THROWITEM` / `CLEARITEMMAP` | 在地图某坐标放物品；清地图上指定物品 | 小 |
| `SetMonBurstItems` / `ScatterBagItems` / `KillMon`（鞭尸） | 强制怪物爆指定物品；鞭尸再爆一次 | 中 |
| `UPGRADEITEMEX` | 装备某属性按几率升级 | 小（我们强化/附加属性能拼出来，可做成一条命令） |
| `DRILLHOLE` 一组 | 装备打孔、镶嵌、拆宝石 | 大 |
| `SetItemSkillTime` | 装备附带技能冷却 | 中 |
| `SETITEMEFFECT` / `SetItemsLight` / `PLAYUSEITEMEFFECT` / `SETUSEITEMETEXT` | 装备发光、装备框上画特效、写文字 | 中（客户端） |
| `SETSHOWITEMWINDOWEFFECTINDEX` | 物品提示框背景特效 | 中（客户端） |
| `GetCustomItemProgressbarValue` | 装备进度条属性（类似刀魂） | 中 |

### a5. 消息和界面

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `SendCenterMsg` | 屏幕中间大字公告（可倒计时、到点跳页） | 中（客户端） |
| `SENDMOVEMSG` / `SendMoveCenterMsg` / `SENDVERTICALMOVEMSG` | 屏幕横向、竖向滚动公告 | 中（客户端） |
| `SENDTOPCHATBOARDMSG` | 聊天框顶部固定一条 | 中（客户端） |
| `SENDDELAYMSG` | 倒计时提示，到点跳页 | 中（客户端） |
| `SENDMOVEHINTMSG` / `SendMultiLineMsg` | 鼠标处向上飘字；多行文字 | 中（客户端） |
| `GuildNoticeMsg` 等 | 自定义前景、背景色的文字消息 | 小（服务端拼颜色，客户端支持颜色码） |
| `ChangeHearMsgColor` | 改某人公聊文字颜色 | 小 |
| `FILTERGLOBALMSG` | 屏蔽全服提示（只对个人生效） | 小 |
| `PLAYEFFECT` / `SCREENEFFECT` / `MAPEFFECT` / `PlayWindowEffect` / `StartFrameRect` | 人物身上、屏幕上、地图坐标上播放特效 | 中（客户端） |
| `SCENEVIBRATION` | 屏幕震动 | 中（客户端） |
| `SHOWPROGRESSBARDLG` | 读条（采集、开宝箱），读完跳页 | 中（客户端） |
| `SHOWGAMEVALIDATEDLG` | 弹验证码（防脱机挂） | 中（客户端） |
| `OpenClientDlg 界面号` | 脚本打开客户端某个窗口（仓库、邮件、商铺…） | 小 |
| `OPENEMAILDLG` / `OpenStorageView` / `OpenSndaShopDlg` | 打开邮件、仓库、商铺窗口 | 小 |
| `SetClipboardText` | 点 NPC 文字复制到剪贴板（客服 QQ、网址） | 小 |
| `SendHumVarToClient` | 货币变了实时刷新到对话框 | 小 |
| `SETITEMBAGBUTTONINFO` / `DSWButton` | 包裹、装备框上的自定义按钮 | 小（扩展 #23 主界面按钮） |
| `SetIcon`（顶戴花翎） | 人物头顶显示图标 | 中（客户端） |
| `SETWEATHEREFFECT` | 地图天气（雨、雪） | 中（客户端） |
| `PLAYMAGICBALLEFFECT` | 血球蓝球特效 | 中（客户端） |
| `PlayMP3` / `PlayMusic` | 播放网络音乐、背景音乐 | 中（客户端） |

### a6. NPC 对话框标签（在 #25 排版标签上补）

| GOM 标签 | 作用 | 难度 |
|---|---|---|
| `<ProgressBar:…>` | 对话框里画进度条 | 中 |
| `<COUNTDOWN:秒:…>` | 对话框里倒计时 | 中 |
| `<INPUTTEXT:ID:…>` | 一个页面放多个输入框（我们 `[@@页面]` 只有一个） | 中 |
| `<UserItem:位置>` / 显示物品图片和属性 | 对话框里显示身上装备、物品图标，鼠标放上看属性 | 中 |
| `<MONSTER:外形:…>` | 对话框里显示怪物外形 | 中 |
| `<ITEMBOX:…>` 多格 OK 框 | 一个页面多个放物品格子（我们物品框一次一格） | 中 |
| `{文字\|F:B:M:U}` 聊天框彩色字体 | 聊天和公告里的彩色、下划线、可点文字 | 中 |

### a7. 地图和怪物

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `MoveMapPlay` | 把一张图里的人全部传到另一张图（活动结束清场） | 小 |
| `GetMapHumCount` / `GetMapMonCount` / `CheckRangeHumCount` / `CheckRangeMonCount` / `CheckMapSameMonCount` | 地图或坐标范围内人数、怪数（取到变量或判断） | 小 |
| `FindMonPoint` / `PROBEMON` / `FindMapMonsterHealth` | 找最近的怪的坐标；探测怪物；取某怪当前血量 | 小 |
| `CHECKMAPMOVE` | 某坐标能不能走到 | 小 |
| `ChangeMapDesc` | 临时改地图显示名 | 小 |
| `MAPKILLMONEXPRATE` | 某地图杀怪经验倍数 | 小 |
| `AddMapRoute` / `DelMapRoute` / `GetMapRouteInfo` | 动态加、删地图连接点（限时开门） | 中 |
| `AddMirrorMap` / `DelMirrorMap` | 动态复制一张地图（我们副本系统有类似） | 中 |
| `MonGenEx` 扩展 | 刷怪带名字颜色、带标识 | 小 |
| `RandomKillMon` / `MoveMonToPos` | 随机杀地图怪；把怪移到新坐标 | 小 |
| `ChangeMonAbility` / `RecalcMonAbility` | 改地图里怪物属性 | 中 |
| `CHANGEMONREVIVALCOUNT` | 怪物多段血（死几次才真死） | 中 |
| `SetRangeMonAddByte` / `CheckMonAddByte` | 给怪打临时标识，再判断 | 小 |
| `DelMonHp` / `DelMonHpEx` | 按百分比切怪物血（切割） | 小 |
| `DoTaunt` / `MOBDOTAUNT` | 吸怪、嘲讽 | 中 |
| `MOBFIREBURN` | 地图坐标上放持续伤害光环 | 中 |
| `ADDNPC`（动态建 NPC）/ `DELNPC` | 脚本创建、删除 NPC | 中 |

### a8. 行会和攻城

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `AddGuild` / `ChangeGuildMaster` / `DelGuildMaster` | 脚本建行会、换掌门、删副掌门 | 小 |
| `GUILDMAPMOVE` / `GUILDMOVE` | 掌门把在线会员传到某图 | 小 |
| `GETGUILDMEMBERCOUNT` / `CheckGuildMemberCount` / `GetGuildHum` | 行会人数 | 小 |
| `CHANGEGUILDMEMBERMAXLIMITCOUNT` / `AddGuildMemberCount` / `CHECKGUILDMEMBERMAXLIMITCOUNT` | 改、查行会人数上限 | 小 |
| `AddGuildHumVar` / `GuildSaveToList` / `SortGuildToList` | 累加全会员变量；导出会员、按在线人数排行会 | 小 |
| `MapHumIsSameGuild` / `CheckWarGuild` / `CheckAllyGuild` | 地图里是不是同一行会；目标是不是敌对/联盟 | 小 |
| `GUILDBUILDPOINT` 等 | 行会建设度、人气、繁荣度 | 中 |
| `SETGUILDWAR` / `AddWarGuild` | 脚本让两个行会开战 | 小 |
| `AddAttackSabukAll` / `ADDTOCASTLEWARLIST` | 全部行会同时攻城；把行会加进攻城列表 | 小 |
| `CHECKUNDERWAR` / `CHECKCASTLEWARAREA` / `CASTLEWARAY` / `CASTLECHANGEDAY` / `CHECKCASTLEDOOR` | 是否正在攻城、是否在攻城区、上次攻城天数、占领天数、城门状态 | 小 |

### a9. 宝宝

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `ChangeSlaveLevel` / `ChangeSlaveAbility` / `ChangeSlavePowerRate` / `GetSlaveAbility` / `GetSlaveInfo` | 调宝宝等级、属性、攻击倍数；取宝宝信息 | 小 |
| `ChangeSlaveAbil` | 把人物属性叠加给宝宝 | 小 |
| `MOVESLAVE` / `CheckSlaveInRange` | 宝宝移到坐标；宝宝离自己多远（押镖） | 小 |
| `ChangeSlaveNameColor` / `MEBabyHP` | 宝宝名字颜色；给宝宝回血 | 小 |
| `KillCallMob` / `GetCallMob` | 杀指定宝宝；宝宝立即叛变 | 小 |
| `ChangeSlaveAttackHumPowerRate` | 宝宝不打人（打人伤害倍数） | 小 |
| `CHANGEMAXTAMMINGSLAVECOUNT` | 改可诱惑宝宝数量上限 | 小 |

### a10. 文件、文本、外部数据

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `AddTextList` / `AddTextListEx` / `DelText` / `GetListString` / `GetTextLineCount` | 按行写、删、读文本文件，取行数 | 小 |
| `CHECKTEXTLIST` / `GetStringPos` / `GetStringPosEx` | 字符串在不在文件里、在第几行 | 小 |
| `CREATEFILE` / `CopyFile` / `ForceDirectories` / `FileExists` | 建文件、复制、建目录、判断文件存在 | 小 |
| `WriteConfigFileItem` / 读 ini | 读写 ini 配置项 | 小 |
| `ADDIPLIST` `DelIPList` `AddAccountList` `DelAccountList` | 往名单里加、删 IP 和账号 | 小 |
| `ReadExcel` / CSV 读取命令 | 读表格某行到变量 | 中 |
| `ParseJsonToStr` / `HttpGetEx` / `HTTPPOST` | 调外部网址、解析 JSON（礼包码核销、数据上报） | 中 |
| `GOMHashTable…` | 内存键值表（高速存取） | 中 |
| `DEFINE`（自定义常量文件） | 脚本里用常量名代替数字 | 小 |

### a11. 触发页面

| GOM 触发 | 作用 | 难度 |
|---|---|---|
| `[@Startup]`（QManage） | 服务器启动后跑一次 | 小 |
| `[@KillPlay]` | 杀死玩家 | 小 |
| `[@GetExp]` | 获得经验时（能改经验） | 小 |
| `[@Revival]` | 复活时 | 小 |
| `[@PlayReconnection]` / `[@PlayOffLine]` | 小退、大退分开 | 小 |
| `[@SoftClose]` | 小退前（能禁止小退） | 小 |
| `[@StopItemDrop]` / `[@DropItemX]` | 丢物品前（能阻止）；丢物品后 | 小 |
| `[@GroupCreate]` 等 | 组队创建、加人 | 小 |
| `[@ConfirmGuildAddMember]` / 入会、退会触发 | 加入行会前（能阻止）、加入后、退出后 | 小 |
| `[@SaveStorageItem]` / 取仓库触发 | 存、取仓库 | 小 |
| `[@BlastHit]` | 暴击时 | 小 |
| `[@KillSlave]` / `[@SlaveDie]` / 宝宝升级 | 杀了别人宝宝、自己宝宝死、宝宝升级 | 小 |
| `[@ItemDamage]` | 装备持久归零 | 小 |
| `[@QueryUserState]` | 查看别人装备时 | 小 |
| `[@OPENBIGMAP]` / `[@OPENSHOP]` / 商铺购买成功 | 开大地图、开商铺、商铺买东西 | 小 |
| 攻城开始、快结束、结束 / 占领沙巴克 | 攻城相关全局触发 | 小 |
| `[@ConfirmMove]` / `[@ConfirmDearRecall]` | 用传送、夫妻/师徒传送前（能阻止） | 小 |
| `[@OnHorse]` | 上马、下马 | 小 |
| `[@GroupItemOn]` / `[@GroupItemOff]` | 套装凑齐、拆散 | 中（要先有套装表） |
| `[@UsePlugin]` | 检测到外挂 | 中 |
| 地图事件触发（踩坐标、进出区域，带配置表） | 我们有 `_MapCoord`，缺配置表和区域 | 中 |
| `[@HeroLogin]` / `[@HeroLevelUp]` / `[@HeroGetExp]` | 英雄上线、升级、得经验 | 小 |

### a12. 英雄

| GOM 命令 | 作用 | 难度 |
|---|---|---|
| `CheckHaveHero` / `CheckHeroJob` / `CheckHeroPkPoint` | 有没有英雄、英雄职业、英雄 PK 值 | 小 |
| `ChangeHeroJob` / `ClearHeroAllSkill` | 改英雄职业、清英雄技能 | 小 |
| `CheckHeroLoyal` / `ChangeHeroLoyal` | 英雄忠诚度 | 中（我们英雄没有忠诚度） |
| `SetHeroSuckDamage` / `CheckHeroSuckDamage` | 英雄伤害吸收 | 小 |

### a13. 文字替换 `<$…>`

GOM 有 364 个，我们 140 个，大部分 GOM 独有的是它自己的装备位、内功、国战。常用又缺的：

`<$KILLMONNAME>` `<$KILLMONX>` `<$KILLMONY>`（杀怪名和坐标）、`<$KILLER>` `<$LASTKILLER>`、`<$LOGINTIME>` `<$LOGINLONG>`（登录时间、在线时长）、`<$EXP>` `<$MAXEXP>`、`<$SERVERNAME>`、`<$YEAR>` `<$MONTH>` `<$DAY>` `<$MINUTE>`（我们有 `<$TIME(格式)>` 能代替）、`<$SLAVECOUNT>`、`<$GROUPMEMBERCOUNT>`、`<$LUCK>`、`<$IPADDR>`、`<$CASTLENAME>` `<$CASTLEGOLD>`、`<$HIGHLEVELINFO>` `<$HIGHPKINFO>`（全服最高）、`<$CURRTEMNAME>` 等（触发里当前物品的名字、持久、唯一 ID）、`<$MACHINEID>`（机器码）、`<$SCREENWIDTH>` `<$SCREENHEIGHT>`。难度都是小（`<$MACHINEID>` 中，要客户端上报）。

---

## (b) GOM 有、我们没有的引擎功能和选项

| GOM 功能 | 作用 | 难度 |
|---|---|---|
| 离线挂机 + 自动登录离线挂机人物 | 下线后角色继续挂机，重启后自动上线 | 大 |
| 假人（DUMMYLOGON、假人练功、锁怪、摆摊、排行榜假人） | 机器人角色撑人气 | 大 |
| 摆摊 / 个人商店（上下架、取款、冻结、触发） | 玩家自己开店 | 中到大 |
| 角色交易 | 把角色挂出去卖 | 大 |
| 镶嵌宝石（打孔、镶嵌、拆） | 宝石系统 | 大 |
| 套装配置表 + 套装备注 | 套装属性、套装百分比属性 | 中 |
| 属性点系统（BONUSPOINT、USEBONUSPOINT、重置） | 升级给点自己分配 | 中 |
| 多种货币（泡点、金刚石、灵符、荣誉、声望、新游戏点），包裹上显示 | 多货币 | 中 |
| 泡点（地图里按时间自动给点数） | 挂机给点 | 小（脚本加定时）到中（做成地图参数） |
| 装备投保 / 死亡不掉装备次数 | 掉装备保护 | 中 |
| 物品绑定（绑人、禁扔、禁交易、禁存仓的规则） | 绑定物品 | 中 |
| 物品来源记录（谁打的、哪张图） | 提示框显示来源 | 中 |
| 可视化仓库 / 首饰盒 6 格 / 神佑袋 | 仓库界面、额外首饰格 | 中（#17、#24 已做一部分） |
| 开宝箱（双击开箱选奖励界面） | 宝箱玩法 | 中 |
| 人物在线改名 | 付费改名 | 中 |
| 元素属性（火冰雷风等攻击和抗性） | 元素系统 | 中到大 |
| 地图参数表（地图经验倍数、限时地图 TIMEMAP、浑水摸鱼 SECRET 等） | 地图规则 | 中 |
| 浑水摸鱼地图 | 隐藏名字的乱斗图 | 中 |
| 怪物多段血 / 怪物伤害封顶 / 怪物属性扩展 MonSpAbilList | 怪物强化 | 中 |
| 怪物说话配置 | 怪物喊话 | 小 |
| 刷怪 MonGen 名字颜色 | 怪名字颜色 | 小 |
| 精准爆率（QF 决定爆不爆）、限爆表 MonDropLimitList、爆率透视（玩家看怪掉什么） | 爆率控制 | 中 |
| 防脱机验证码（定时弹验证码） | 防挂 | 中 |
| 天气效果 | 下雨下雪 | 中 |
| 点击小地图自动寻路 | 小地图寻路 | 中 |
| 技能 CD 显示 / 技能备注 SkillDesc | 技能栏显示冷却、技能说明 | 小到中 |
| 简装 / 时装外显开关 ShowFashion | 统一外观；时装显隐 | 小 |
| 装备对比 | 提示框里和身上的比较 | 中 |
| 顶戴花翎 / 顶部特殊备注 | 头顶图标、提示框顶部备注 | 中 |
| 装备框、悬浮框背景特效；自定义装备进度条（刀魂） | 提示框美化 | 中 |
| LineNotice.txt 彩色滚动公告 | 定时彩色公告 | 小 |
| 登录点安全区 | 出生点安全区 | 小 |
| 自定义常量 DEFINE | 脚本常量 | 小 |
| GM 命令名可配 Command.ini；查看私聊 ViewWhisper | GM 工具 | 小 |
| 机器码（MACHINEID） | 按电脑限多开 | 中 |
| 高速哈希表 / 高速文件读写 | 脚本性能 | 中 |
| 跨服（角色跨区、跨服喇叭） | 跨服 | 大 |
| 国战 / 阵营 | 国家阵营玩法 | 大 |
| 内功、经络连击、英雄合击 | GOM 特色技能体系 | 大（不建议） |
| 自定义技能系统、自定义怪物系统 | 不改源码加新技能、新怪 | 大 |

---

## (c) 我们有、名字不同的命令（移植 GOM 脚本用）

| GOM 写法 | 雄哥引擎写法 | 备注 |
|---|---|---|
| `SENDMSG 类型 文字` | `LOCALMESSAGE "文字" 类型` / `GLOBALMESSAGE` | 类型名不同，见手册 5.4 |
| `GIVE 物品 数量` | `GIVEITEM 物品 数量` | 我们要写内部名 |
| `TAKE 物品 数量` | `TAKEITEM 物品 数量` | |
| `CHECKITEM 物品 数量` | `CHECKITEM` | 同名 |
| `CHECKLEVELEX > 40` | `LEVEL >= 40` | |
| `CHANGELEVEL` / `CHANGEEXP` | `CHANGELEVEL` / `GIVEEXP` | |
| `CHANGEJOB` | `CHANGECLASS` | 职业写英文 |
| `CHANGEGENDER` / `ChangeHair` | `CHANGEGENDER` / `CHANGEHAIR` | |
| `ADDSKILL` / `DELSKILL` | `GIVESKILL` / `REMOVESKILL` | |
| `CHANGEPKPOINT` / `CHECKPKPOINTEX` | `SETPKPOINT`、`REDUCEPKPOINT` / `CHECKPKPOINT` | |
| `GAMEGOLD` / `CHECKGAMEGOLD`（元宝） | `GIVECREDIT`、`TAKECREDIT` / `CHECKCREDIT` | |
| `CONFERTITLE` / `DEPRIVETITLE` / `CHECKTITLE` | `CONFERTITLE`、`GIVETITLE` / `TAKETITLE` / `CHECKTITLE` | #7 |
| `CHECKRENEWLEVEL` / 转生 | `CHECKREBIRTH`、`CHECKRENEWLEVEL` / `REBIRTH`、`RENEWLEVEL` | #7 |
| `ClearRenewLevel` | `SETREBIRTH 0` | |
| `MAPMOVE` / `MOVE` / `MOVR` | `MAPMOVE` / `MOVE` / `MOVR` | 同名 |
| `GROUPMAPMOVE` / `GROUPMOVE` | `GROUPTELEPORT` / `GROUPRECALL` | GOM 多一个最低等级参数 |
| `TIMERECALL` / `BREAKTIMERECALL` | 同名 | |
| `DELAYGOTO` / `DelayCall` | `DELAYGOTO` | |
| `SETONTIMER` / 定时触发 | `SETTIMER` / `CHECKTIMER` / `[@_TIME(…)]` | |
| `ISONMAP` / `CHECKMAPNAME` | `CHECKMAP` | |
| `CheckMapHumanCount` / `CheckMonMap` | `CHECKHUM` / `CHECKMON` | |
| `CheckHumInRange` | `CHECKRANGE` | |
| `HOUR` / `MIN` / `DAYOFWEEK` | 同名；`CHKTIME`、`CHKDATE`、`CHKWEEKDAY` | |
| `RANDOM` | `RANDOM`、`RANDOMNUM`、`MOVR`、`RANDOMWEIGHT` | |
| `MOV` `INC` `DEC` `CALC` | 同名 | |
| `newvarInteger` / 自定义变量 | `VAR`、命名变量 `HUMAN(名)` `GLOBAL(名)` | 第七章 |
| `SortVarToList` / `SortHumVarToListEx` | `SORTVAR` / `GETRANK` | |
| `IsSysOp` / `ISADMIN` | `ISADMIN` | |
| `ISNEWHUMAN` | `ISNEWHUMAN` | 意思不完全一样（我们看账号里角色数） |
| `ISGROUPMASTER` / `CHECKGROUPMEMBERCOUNT` | `GROUPLEADER` / `GROUPCOUNT` | |
| `HAVEGUILD` / `CHECKOFGUILD` | `INGUILD` | |
| `ISCASTLEGUILD` / `ISCASTLEMASTER` | `CHECKCONQUEST` / `CONQUESTOWNER` | 意思接近 |
| `ADDGUILDMEMBER` / `DelGuildMember` | `ADDTOGUILD` / `REMOVEFROMGUILD` | |
| `ADDNAMELIST` `DelNameList` `CLEARNAMELIST` `CHECKNAMELIST` | 同名（`DELNAMELIST`） | |
| `addguildList` `delguildList` `checkGuild` | `ADDGUILDNAMELIST` `DELGUILDNAMELIST` `CHECKGUILDNAMELIST` | |
| `CHECKSLAVECOUNT` / `CHECKSLAVELEVEL` / `CHECKSLAVENAME` | `PETCOUNT` / `PETLEVEL` / `CHECKPET` | |
| `RECALLMOB` / `KILLSLAVE` | `RECALLMOB`、`GIVEPET` / `CLEARPETS`、`REMOVEPET` | |
| `MonGenEx` / `CLEARMAPMON` | `MONGEN` / `MONCLEAR` | |
| `ChangeHumAbility`（临时属性） | `ADDHUMSTAT`、`ADDSTATBUFF` | #20、#16 |
| `SetClientBuff`（右上角 BUFF 图标倒计时） | `ADDCUSTOMBUFF` + `[@_BuffEnd]` | #20 |
| `CHANGEITEMADDVALUE` / `CHECKITEMADDVALUE` / `GetItemAbil` | `CHANGEITEMADDVALUE` / `CHECKITEMADDVALUE` / `GETITEMADDVALUE`、`GETITEMSTAT` | #19 |
| `OPENUPGRADEDLG` / `OpenItemBoxEx`（OK 框） | `OPENITEMBOX` | #19 |
| `TAKEDLGITEM` / `RECLAIMITEM` | `TAKEOKITEM` / `RETURNOKITEM` | #19 |
| `GETRANDOMLINETEXT` / `GetRandomText` | `GETRANDOMTEXT` | |
| `TextSplit` / `EXTRACTSTRING` | `STRSPLIT` | #22 |
| `ANSIREPLACETEXT` / `TextLength` | `STRREPLACE` / `STRLEN` | #22 |
| `CheckContainsText` / `CheckStringlength` | `CHKSTR` / `CHKSTRLEN` | #22 |
| `DaysBetween` / `Taketime` | `TIMEDIFF` | #22 |
| `DecodeSecTime` / `UNIXTOSTR` | `SECTOSTR` / `<$TIME(格式)>` | #22 |
| `ADDBUTTON` / `DELBUTTON`（游戏界面自定义按钮） | `SHOWMAINBUTTON` / `HIDEMAINBUTTON` | #23 |
| `<Layout:…>` `<IMGEX:…>` `FCOLOR` / `OpenBigDialogBox` `AddDlg` | `<Text>` `<Img>` `<Button>` `<Layout>` `<Panel>` | #25 |
| `PlayMusic` / `playsound` | `PLAYSOUND` | |
| `OpenWebSite` / `OpenUrl` / `WebBrowser` | `OPENBROWSER` | |
| `SendMail` / `MailGive` | `COMPOSEMAIL` + `ADDMAILITEM` + `SENDMAIL` | |
| `PICKUPITEMS` / 内挂捡取 / 物品光柱 | 拾取光柱、内挂自动拾取 | #3、#4 |
| `StartAutoPlayGame` / 内挂自动挂机 | 内挂 | #4 |
| `TakeBagItem` 一键回收 | `@回收` | #5 |
| 宝石升级 / 装备升星 `UPGRADEITEMEX` | `OPENSTRENGTHEN` / `SETSTRENGTHEN` / `CHECKSTRENGTHEN` | #11，玩法不完全一样 |
| 镜像副本 `AddMirrorMap` | `ENTERDUNGEON` / `INSTANCEMOVE` | #18 |
| 新版自定义属性 / 特殊属性 | `NewStats.ini` 新属性 | #16 |
| 物品合成系统 | `CRAFT` / `RECIPE`（原版） | |
| `[@Login]` | `[@_Login]` | |
| `[@LevelUp]` | `[@_LevelUp]` | |
| `[@PlayDie]` / `[@HumDropItem]` | `[@_Die]` / `[@_DieDrop]`、`[@_DieDropItem]` | |
| `[@ONKILLMON]` / `[@KillMon]` | `[@_KillMob]` | |
| 拣物品触发 `[@PickUpItem]` | `[@_PickUp]` | |
| `[@TakeOnEx]` `[@TakeOn0…]` / `[@TakeOff0…]` | `[@_Equip]` / `[@_Unequip]` | |
| `[@StopTakeOn]` / `[@StopTakeOff]` | `[@_TakeOnBefore]` / `[@_TakeOffBefore]` | #21 |
| 魔法触发 | `[@_Magic]` / `[@_BeginMagic]` | |
| `[@AttackDamage]` / `[@StruckDamage]` / `ChangeDamageValue` | `[@_AttackDamage]` / `[@_StruckDamage]` + `SETDAMAGE`、`DAMAGERATE` | #21 |
| 切换地图触发 | `[@_MapEnter(地图)]` | |
| 物品双击触发（STDMODE） | `[@_UseItem(编号)]` | |
| 在线命令弹出菜单 `MemberFunc` | `[@_CustomCommand(命令)]` | |
| `[@PlayOffLine]` 大退 | `[@_Logout]` | 我们不分小退大退 |
| 增益状态消失触发 | `[@_BuffEnd]` | 只管自定义 BUFF |
| `<$PARAM(0)>` 自定义命令参数 | `<$PARAM1>` 等 | |

---

## (d) 建议接下来先做的 10 项（小、常用优先）

1. **判断流程补强**：`#OR` / `#IF(n)`、`NOT` 取反、`While` 循环、`RandomGoto`、`MessageBox` 确认框。GOM 脚本里到处是 #OR，不补移植时要拆很多页。小。
2. **人物数值判断**：`CHECKHP` `CHECKMP` `CHECKHPPER`、`CHECKEXP`、`CHECKSKILL`（学会没、几级）、`CHECKUSEITEM`（某位有没有装备）、`CHECKITEMW`（戴没戴指定物品）、`INSAFEZONE`、`CheckItemDura`。小。
3. **管人命令**：`KICK` `KICKALLPLAY`、`KILL`、`REALIVE`、`LOGOUT`、`GOHOME`，加禁止小退。小。
4. **个人和地图倍率**：`KILLMONEXPRATE`、`POWERRATE`、`KILLMONBURSTRATE`（都带时长）、`MAPKILLMONEXPRATE`。双倍经验卡、会员、活动地图都靠它。小。
5. **取数到变量**：`GetItemsNumber`、`GetMapHumCount` `GetMapMonCount`、范围人数怪数、`GETGUILDMEMBERCOUNT`、`DAYOFMONTH` `MONTHOFYEAR`、`CHECKMOD`、乘除和表达式。小。
6. **读写别人的变量**：`GETHUMVAR` `SETHUMVAR` + `CHECKONLINE`，元宝转账、师徒、送礼脚本要用。小。
7. **文本文件和名单**：按行读写删文本、取行数、`CHECKTEXTLIST`、读写 ini、IP/账号名单（`ADDIPLIST` `CHECKIPLIST` `CHECKACCOUNTLIST`）。小。
8. **常用触发补齐**：`[@Startup]`、`[@KillPlay]`、`[@GetExp]`、`[@Revival]`、小退大退分开 + `[@SoftClose]`、丢物品前、组队、存取仓库、入会退会。小。
9. **整图和行会传送**：`MoveMapPlay`、行会传送 `GUILDMAPMOVE` `GUILDMOVE`、组队传送带最低等级、`ChangeMapDesc`、`THROWITEM` `CLEARITEMMAP`。小。
10. **技能和宝宝**：`ClearSkillWaitTime` 清冷却、`SKILLLEVEL` 调技能等级、`DELNOJOBSKILL`、`ChangeSlaveLevel` `ChangeSlaveAbility` `MOVESLAVE` `KillCallMob`。小。

这 10 项都只改服务端，不动客户端，可以每项一个小 PR，按现有多 agent 规则走。

中等里最值得排在后面的：**屏幕中间大字 / 滚动 / 倒计时公告**（`SendCenterMsg` 一组，几乎每个 GOM 版本都在用）、**物品绑定**、**`GIVE` 带属性绑定限时**、**NPC 对话框进度条、倒计时、多输入框**（接在 #25 后面）、**套装表**、**属性点**。

---

## 读不到的内容

- CHM 里 22 页目录有但没有内容：MOV INC DEC变量操作命令、高速文件读写 LoadFileToMemory、高速文件读写支持通区、IncFileList、清除SendCenterMsg DelayGoto、通过脚本建立NPC、秒杀保护、设置人物名称称号、检查字符串是否在指定文件中（包含检测）、NPC对话框显示物品图片、大包裹、捡取精灵、无限刀、自定义装备属性/文本、自定义装备进度条、装备框悬浮框背景特效、跨服喇叭、顶部备注、拣物品触发，以及 3 篇常见问题。这些在上面只按标题判断。
- 204 张图片没看，只用了文字。
- 命令名是从页面"格式"行自动取的，个别页面取错（例如几页显示成 `CheckLevelEx`，那是例子里的判断，不是命令本身）。做之前以 `参考资料/新GOM命令索引.md` 对应页面原文为准。
