# 老 GOM 写法对照

写了多年 GOM 的人按老习惯查这一章。左边是 GOM 写法，中间说能不能照抄，右边是这里该写什么。能搜索的网页版在 `老GOM写法对照.html`，内容一样，还多收了三百多个不常用命令，标明认不认。

一共 431 条，按已经合进引擎的代码核对，其中 325 条在隔离服里实际跑过，其余对着代码看过。标「等合并」的，那几批更新还没合进引擎。

## 最容易写错的 13 处

1. **判断少写符号，等于没写。** `CHECKGOLD 10000` 谁都能过，要写 `CHECKGOLD >= 10000`。红名、地图人数也一样。
2. **不认的判断，也等于没写。** 不会报错，直接往下给东西。改完版本先用脚本体检工具扫一遍。
3. **N1、P1、S1 不能加减、不能比。** 换成 `N$名字`、`S$名字`。U、T、G、A 照旧。
4. **金币不是物品。** 给用 `GIVEGOLD`，收用 `TAKEGOLD`。
5. **`<$GAMEGOLD>` 在这里是金币。** 元宝是 `<$CREDIT>`，给元宝是 `GIVECREDIT`。
6. **没有 `SENDMSG`。** 全服用 `GLOBALMESSAGE`，自己用 `LOCALMESSAGE`。
7. **`DELAYGOTO` 写秒，不是毫秒。** 照抄 5000 会等 83 分钟。
8. **`[@Login]` 要写成 `[@_Login]`。** 升级、杀怪、穿脱装备这几个也要换名字。
9. **刷怪、给宝宝只认数据库里的怪名。** 底板的怪是英文名，写中文刷不出来。
10. **装备位置写中文名，别写数字。** 有的命令 1 是武器，有的 1 是衣服，写「武器」才不会错。
11. **`RANDOMGOTO` 最后一页写满 100。** 这里一个一个单独抽，写 30 和 70 有五分之一的机会哪也不去，前面扣了钱就白扣。
12. **先查再给。** `TAKE` 收不到也不会停，后面照给；`BREAK` 只管后面几段，同一段里它下面的行照跑。收东西前用 `CHECKITEM` 查，`BREAK` 写在一段的最后一行。
13. **转生要自己加一。** `RENEWLEVEL 1 30 0` 在这里是设成 1 转，照抄会每次收钱、次数不涨。写法看「转生」那一条。


## 判断：人物

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 查等级 | `CHECKLEVELEX > 40` | 要改写 | `LEVEL > 40` | 换个名字，符号照写。照抄等于没写这一行，谁都能过。 |
| 查等级（老写法） | `CHECKLEVEL 40` | 要改写 | `LEVEL >= 40` | 老写法不带符号，意思是大于等于。照抄等于没写这一行，谁都能过。 |
| 查职业 | `CHECKJOB Warr` | 要改写 | `CHECKCLASS Warrior` | 职业写英文全名：Warrior 战士、Wizard 法师、Taoist 道士。照抄等于没写这一行，谁都能过。 |
| 查性别 | `GENDER MAN` | 要改写 | `CHECKGENDER Male` | 男 Male，女 Female。照抄等于没写这一行，谁都能过。 |
| 查转生等级 | `CHECKRENEWLEVEL > 3` | 能用 | 同左 |  |
| 查血量 | `CHECKHP > 5` | 能用 | 同左 |  |
| 查魔法 | `CHECKMP >= 0` | 能用 | 同左 |  |
| 查血量百分比 | `CHECKHPPER < 30` | 能用 | 同左 | 魔法用 CHECKMPPER，写法一样。 |
| 查经验 | `CHECKEXP > 10000` | 能用 | 同左 |  |
| 查攻击 | `CHECKDC MIN > 500 MAX < 900` | 要改写 | `CHECKDC > 500 < 900` | 不写 MIN、MAX，前面一对比下限，后面一对比上限。魔法 CHECKMC、道术 CHECKSC 一样。照抄永远不成立。 |
| 查红名 | `CHECKPKPOINT 2` | 要改写 | `CHECKPKPOINT >= 200` | GOM 写的是红名等级，1 级等于 100 点。这里直接写点数，还要带符号。照抄等于没写这一行，谁都能过。 |
| 查 PK 值 | `CHECKPKPOINTEX > 100` | 要改写 | `CHECKPKPOINT > 100` | 少两个字母。照抄等于没写这一行，谁都能过。 |
| 查声望 | `CHECKCREDITPOINT > 10` | 能用 | 同左 |  |
| 查剩余属性点 | `CHECKBONUSPOINT > 10` | 等合并 | — | 照抄等于没写这一行，谁都能过。在更新 #400 里。 |
| 查幸运 | `CHECKLUCKYPOINT 5` | 要改写 | `CHECKSTAT 幸运 >= 5` | 照抄等于没写这一行，谁都能过。更新 #398 合并后照抄也行。 |
| 学没学技能 | `CHECKMAGIC 烈火剑法` | 要改写 | `CHECKSKILL 烈火剑法` | 技能写中文名就行。CHECKMAGICNAME 也认。照抄等于没写这一行，谁都能过。 |
| 查技能等级 | `CHECKSKILL 烈火剑法 = 3` | 能用 | 同左 |  |
| 是不是新人 | `ISNEWHUMAN` | 认得，意思不一样 | 同左 | 这里看的是账号里是不是只有一个角色，不看有没有进过游戏。领新手礼包请用变量记。 |
| 是不是管理员 | `ISSYSOP` | 要改写 | `ISADMIN` | ISADMIN 两边一样。照抄等于没写这一行，谁都能过。 |
| 查会员类型 | `CHECKMEMBERTYPE = 1` | 要改写 | `CHKVAR HUMAN 会员类型 = 1` | 现在这条不带符号，写 CHECKMEMBERTYPE 金卡，比的是个人文字变量「会员类型」。照抄永远不成立。更新 #391 合并后照抄也行。 |
| 查会员等级 | `CHECKMEMBERLEVEL > 1` | 认得，意思不一样 | 同左 | 查的是个人变量「会员等级」，用 CALCVAR HUMAN 会员等级 = 2 去设。 |
| 会员还剩几天 | `CHECKUSERDATE ..\QuestDiary\会员.txt > 0 P0 P1` | 要改写 | `CHECKUSERDATE ..\QuestDiary\会员.txt > 0` | 后面取天数的两个变量现在不收。名单每行写「名字\|到期日期」。照抄永远不成立。更新 #391 合并后照抄也行。 |
| 查攻击模式 | `CHECKATTACKMODE = 1` | 要改写 | `CHECKATTACKMODE 和平` | 不带等号，数字也和 GOM 不一样，写中文最稳：和平、组队、行会、敌对、红名、全体。照抄永远不成立。 |
| 某人在不在线 | `CHECKONLINE 张三` | 能用 | 同左 | 也能写 张三.CHECKONLINE。 |
| 这次在线几分钟 | `ONLINELONGMIN > 60` | 能用 | 同左 |  |
| 是不是离线挂机 | `CHECKOFFLINE` | 没有 | — | 引擎没有离线挂机。照抄等于没写这一行，谁都能过。 |
| 有没有称号 | `CHECKTITLE 称号名` | 能用 | 同左 | 称号先在 Configs 里配好，写称号名或编号。 |
| 在不在这一圈里 | `CHECKHUMINRANGE 3 330 330 10` | 要改写 | `CHECKMAP 3` <br> `CHECKRANGE 330 330 10` | 拆成两行：先查地图，再查坐标。照抄等于没写这一行，谁都能过。更新 #398 合并后照抄也行。 |
| 在不在安全区 | `INSAFEZONE` | 能用 | 同左 |  |
| 骑没骑马 | `CHECKONHORSE` | 等合并 | — | 没有这个判断。上马下马会跑 [@OnHorse]，可以在那里记变量。照抄等于没写这一行，谁都能过。在更新 #414 里。 |
| 登录 IP 在不在名单 | `CHECKIPLIST ..\QuestDiary\IP.txt` | 能用 | 同左 |  |
| 账号在不在名单 | `CHECKACCOUNTLIST ..\QuestDiary\帐号.txt` | 能用 | 同左 |  |
| 名字在不在名单 | `CHECKNAMELIST ..\QuestDiary\名单.txt` | 认得，意思不一样 | 同左 | 名单文件不存在时，这一行会被悄悄扔掉，等于人人都在名单里。先把空文件建好再载脚本。 |
| 名字在名单第几行 | `CHECKNAMELISTPOSITION ..\QuestDiary\名单.txt < 10 P0` | 等合并 | — | 照抄等于没写这一行，谁都能过。在更新 #398 里。 |
| 名单里的到期时间 | `CHECKNAMEDATETIMELIST ..\QuestDiary\会员.txt > 0` | 能用 | 同左 | 按天算，到期当天是 0。 |
| 验证码 | `CHECKRANDOMNO` | 等合并 | — | 现在用 MOVR 生成一个数，让玩家在 @@ 输入框里填，再比对。合并后先写 SETRANDOMNO 出数，再写 CHECKRANDOMNO，后面不带数。照抄等于没写这一行，谁都能过。在更新 #413 里。 |

## 判断：物品和钱

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 背包里有没有 | `CHECKITEM 骨头 2` | 能用 | 同左 | 中文名、内部名都行。第三个数是最低持久。 |
| 查金币 | `CHECKGOLD 10000` | 要改写 | `CHECKGOLD >= 10000` | 一定要带符号。少了符号整行会被悄悄扔掉，等于没查钱。 |
| 查金币（当物品查） | `CHECKITEM 金币 10000` | 认得，意思不一样 | `CHECKGOLD >= 10000` | 金币不是物品，照抄永远不成立，日志里会报没有这件物品。 |
| 查元宝 | `CHECKGAMEGOLD > 100` | 要改写 | `CHECKCREDIT > 100` | 元宝在这里叫 CREDIT。照抄等于没写这一行，谁都能过。 |
| 查泡点 | `CHECKGAMEPOINT > 100` | 能用 | 同左 | 金刚石 CHECKGAMEDIAMOND、灵符 CHECKGAMEGIRD、荣誉 CHECKGAMEGLORY 一样。 |
| 身上穿没穿 | `CHECKITEMW 屠龙` | 能用 | 同左 |  |
| 这个位置穿没穿东西 | `CHECKUSEITEM 1` | 能用 | 同左 | 位置号和 GOM 一样：0 衣服 1 武器 2 照明 3 项链 4 头盔 5 右镯 6 左镯 7 右戒 8 左戒 9 符 10 腰带 11 鞋 12 宝石。 |
| 这个位置穿的哪一类 | `CHECKITEMTYPE 1 5` | 能用 | 同左 | 类型写 GOM 的 StdMode。也能写中文：CHECKITEMTYPE 1 武器。 |
| 背包物品持久 | `CHECKDURA 木剑 10` | 要改写 | `CHECKITEM 木剑 1 10` | 第三个数就是最低持久，按显示的点数写。照抄等于没写这一行，谁都能过。 |
| 身上装备持久 | `CHECKITEMDURA 1 < 5000` | 能用 | 同左 | 1000 等于显示的 1 点，和 GOM 一样。 |
| 背包空几格 | `CHECKBAGSIZE 5` | 能用 | 同左 | 也能写 HASBAGSPACE >= 5。 |
| 背包还有没有空位 | `CHECKBAGGAGE` | 要改写 | `CHECKBAGSIZE 1` | 照抄等于没写这一行，谁都能过。更新 #398 合并后照抄也行。 |
| 装备附加属性 | `CHECKITEMADDVALUE 1 0 > 5` | 认得，意思不一样 | `CHECKITEMADDVALUE 武器 攻击 > 5` | 照抄不会报错，但位置号和属性号都和 GOM 不一样，1 在这里是衣服。写中文名才不会错。 |
| 装备有没有绑定 | `CHECKITEMBIND 1` | 认得，意思不一样 | `CHECKITEMBIND 武器 1` | 位置号和 GOM 不一样，1 在这里是衣服。写中文名。最后的 1 是绑了，写 0 是没绑。 |
| 查矿石纯度 | `CHECKMINE 黑铁矿石 5 = 20` | 等合并 | — | 用 CHECKITEM 黑铁矿石 5 20，能查到最低持久，查不了刚好等于。照抄等于没写这一行，谁都能过。在更新 #415 里。 |
| 死亡不掉次数 | `CHECKNOTDROPITEMCOUNT > 0` | 能用 | 同左 |  |
| 格子里有没有东西 | `CHECKBOXITEMCOUNT 0 1` | 要改写 | `CHECKOKITEM` | 查单格物品框里放没放东西，后面能跟物品名。照抄等于没写这一行，谁都能过。 |

## 判断：地图和时间

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 在不在这张图 | `ISONMAP 3` | 能用 | 同左 | CHECKMAP、CHECKMAPNAME 也认。 |
| 地图怪物数 | `CHECKMONMAP 3 100` | 认得，意思不一样 | `CHECKMON >= 100 3` | 照抄能用，但这里要「多于」100 才成立，GOM 是「达到」。CHECKMON 的顺序是 符号 数量 地图。 |
| 地图人数 | `CHECKMAPHUMANCOUNT 3 > 10` | 能用 | 同左 |  |
| 地图人数（老写法） | `CHECKHUM 3 10` | 要改写 | `CHECKHUM >= 10 3` | 顺序是 符号 数量 地图。照抄等于没写这一行，谁都能过。 |
| 范围里的怪物数 | `CHECKRANGEMONCOUNT 3 稻草人 330 330 10 > 5` | 要改写 | `CHECKRANGEMONCOUNTEX 3 稻草人 330 330 10 > 5` | 要按怪名数，名字后面加 EX。不带怪名写 CHECKRANGEMONCOUNT 3 330 330 10 > 5。照抄永远不成立。 |
| 范围里的人数 | `CHECKRANGEHUMCOUNT 3 330 330 10 > 0` | 能用 | 同左 |  |
| 这张图某种怪的数量 | `CHECKMAPSAMEMONCOUNT 3 稻草人 > 5` | 能用 | 同左 |  |
| 这个点能不能站 | `CHECKMAPMOVE 3 330 330` | 能用 | 同左 | 有人站着时也算不能站。 |
| 几点到几点 | `HOUR 20 21` | 认得，意思不一样 | `CHKTIME 20:00 21:59` | 照抄只看第一个数，还按世界时算，差 8 小时。CHKTIME 按北京时间。 |
| 几分到几分 | `MIN 0 30` | 认得，意思不一样 | `CHECKCALC <$TIME(mm)> >= 0` <br> `CHECKCALC <$TIME(mm)> <= 59` | 照抄只看第一个数。要写范围就拆成两行。 |
| 星期几 | `DAYOFWEEK MON` | 认得，意思不一样 | `CHKWEEKDAY 1` | 照抄按世界时算，半夜到早上 8 点会错一天。CHKWEEKDAY 按北京时间，1 到 7 是周一到周日。 |
| 几号 | `DAYOFMONTH > 15` | 认得，意思不一样 | `DAYOFMONTH 16 31` | 带符号的照抄不报错，但永远不成立。写从几号到几号。 |
| 几月 | `MONTHOFYEAR = 10` | 认得，意思不一样 | `MONTHOFYEAR 10 10` | 同上，写从几月到几月。 |
| 白天黑夜 | `DAYTIME SUNRAISE` | 要改写 | `CHKTIME 06:00 18:00` | 用时间段代替。照抄等于没写这一行，谁都能过。更新 #414 合并后照抄也行。 |
| 十分之一几率 | `RANDOM 10` | 能用 | 同左 | 一样。变量里是 0 会出错，先查大于 0。 |
| 几率（子母写法） | `RANDOMEX 10 10` | 能用 | 同左 | 前面是子，后面是母。 |

## 判断：组队行会沙城

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 组队人数 | `CHECKGROUPCOUNT 3` | 要改写 | `CHECKGROUPMEMBERCOUNT >= 3` | 没组队按 0 人算。照抄等于没写这一行，谁都能过。 |
| 是不是队长 | `ISGROUPMASTER` | 能用 | 同左 |  |
| 有没有行会 | `HAVEGUILD` | 要改写 | `INGUILD` | 照抄等于没写这一行，谁都能过。 |
| 是不是会长 | `ISGUILDMASTER` | 要改写 | `CHKSTR <$RANKNAME> = Leader` | 比的是封号。新建行会的会长，封号是英文 Leader，会长改过封号就跟着改。照抄等于没写这一行，谁都能过。更新 #391 合并后照抄也行。 |
| 是不是某行会的人 | `CHECKOFGUILD 天下行会` | 能用 | 同左 |  |
| 行会人数 | `CHECKGUILDMEMBERCOUNT > 10` | 能用 | 同左 |  |
| 行会在不在名单 | `CHECKGUILDLIST ..\QuestDiary\行会.txt` | 能用 | 同左 |  |
| 是不是沙城成员 | `ISCASTLEGUILD` | 要改写 | `CHKSTR <$CASTLENAME> != ""` | 照抄等于没写这一行，谁都能过。更新 #391 合并后照抄也行。 |
| 是不是沙城城主 | `ISCASTLEMASTER` | 等合并 | — | 照抄等于没写这一行，谁都能过。在更新 #391 里。 |
| 城门状态 | `CHECKCASTLEDOOR 开启` | 能用 | 同左 | 状态写 损坏、开启、关闭。有几座城时前面加城名。 |
| 占领几天 | `CASTLECHANGEDAY > 3` | 能用 | 同左 |  |
| 离上次攻城几天 | `CASTLEWARDAY > 3` | 要改写 | `CASTLEWARAY > 3` | 引擎认的是说明书里少一个 D 的拼法。照抄等于没写这一行，谁都能过。 |
| 是不是在攻城 | `CHECKUNDERWAR` | 能用 | 同左 |  |
| 人在不在攻城区 | `CHECKINWARAREA` | 能用 | 同左 | 也能写 CHECKCASTLEWARAREA。 |
| 沙城金币 | `CHECKCASTLEGOLD > 10000` | 等合并 | — | 对话里能用 `<$CASTLEGOLD>` 显示。照抄等于没写这一行，谁都能过。在更新 #415 里。 |

## 判断：婚姻师徒和对面

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 结婚没有 | `CHECKMARRY` | 等合并 | — | 现在脚本里查不到。照抄等于没写这一行，谁都能过。在更新 #392 里。 |
| 对面结婚没有 | `CHECKPOSEMARRY` | 等合并 | — | 照抄等于没写这一行，谁都能过。在更新 #392 里。 |
| 有没有师父 | `CHECKMASTER` | 等合并 | — | HAVEMASTER 一样。照抄等于没写这一行，谁都能过。在更新 #392 里。 |
| 是不是师父 | `CHECKISMASTER` | 等合并 | — | 照抄等于没写这一行，谁都能过。在更新 #392 里。 |
| 有没有人面对面 | `CHECKPOSEDIR 1` | 要改写 | `CHECKPOSEDIR` | 不写后面的数。要查异性，再加一行 CHECKPOSEGENDER。照抄永远不成立。更新 #392 合并后照抄也行。 |
| 对面等级 | `CHECKPOSELEVEL > 30` | 能用 | 同左 |  |
| 对面性别 | `CHECKPOSEGENDER WOMAN` | 认得，意思不一样 | `CHECKPOSEGENDER Female` | 照抄不报错，但 WOMAN 认不出，永远不成立。写 女 或 Female。 |

## 判断：宝宝和怪物

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 宝宝数量 | `CHECKSLAVECOUNT > 0` | 要改写 | `PETCOUNT > 0` | 照抄等于没写这一行，谁都能过。 |
| 有没有这种宝宝 | `CHECKSLAVENAME 鸡` | 要改写 | `CHECKPET Hen` | 名字写数据库里的内部名，底板是英文名。照抄等于没写这一行，谁都能过。 |
| 宝宝等级 | `CHECKSLAVELEVEL > 3` | 要改写 | `PETCOUNT > 0` <br> `PETLEVEL > 3` | 只写 PETLEVEL 时，没宝宝也算成立，所以先查数量。照抄等于没写这一行，谁都能过。更新 #398 合并后照抄也行。 |
| 宝宝在不在身边 | `CHECKSLAVEINRANGE 神兽 5` | 能用 | 同左 |  |
| 是不是被人杀的 | `KILLBYHUM` | 能用 | 同左 |  |
| 杀的是不是它 | `CHECKKILLMONNAME 白野猪` | 能用 | 同左 | 只杀某种怪时，直接写触发页 [@_KillMob(白野猪)] 更省事。 |
| 打的是不是它 | `CHECKHITMONNAME 白野猪` | 要改写 | `HITMON 白野猪` | 照抄等于没写这一行，谁都能过。更新 #409 合并后照抄也行。 |
| 打的是不是敌对行会 | `CHECKWARGUILD` | 要改写 | `CHECKWARGUILD 对方行会名` | 要写行会名，查的是两个行会在不在打行会战。照抄永远不成立。 |

## 判断：变量和文字

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 查标记 | `CHECK [100] 1` | 能用 | 同左 | 标记跟着人物存，下线、重启都在。 |
| 等于 | `EQUAL N1 10` | 要改写 | `EQUAL N$次数 10` | N1、P1、D1 这类编号变量不认，整行会被悄悄扔掉，等于没查。换成 N$名字，或者 U1。 |
| 大于 | `LARGE N1 10` | 要改写 | `LARGE N$次数 10` | 同上。照抄等于没写这一行，谁都能过。 |
| 小于 | `SMALL N1 10` | 要改写 | `SMALL N$次数 10` | 同上。照抄等于没写这一行，谁都能过。 |
| 等于（两边都是值） | `EQUAL <$STR(N1)> 10` | 要改写 | `CHKSTR <$STR(N$次数)> = 10` | EQUAL 左边只能写变量名。左边是 `<$…>` 时换成 CHKSTR。照抄等于没写这一行，谁都能过。 |
| 比大小（两边都是值） | `LARGE <$LEVEL> 10` | 要改写 | `CHECKCALC <$LEVEL> > 10` | 左边是 `<$…>` 时用 CHECKCALC。照抄等于没写这一行，谁都能过。 |
| 文字相等 | `EQUAL S1 你好` | 要改写 | `EQUAL S$口令 你好` | S1 换成 S$名字。照抄等于没写这一行，谁都能过。 |
| 查自定义变量 | `CHECKVAR HUMAN 积分 > 10` | 能用 | 同左 | 也能写 CHKVAR。全服的写 GLOBAL。 |
| 取余 | `CHECKMOD <$STR(N1)> 5 = 0` | 认得，意思不一样 | `CHECKMOD <$STR(N$次数)> 5 0` | 不写等号。照抄会把等号当成数，永远不成立。 |
| 取反 | `NOT CHECKITEM 骨头 1` | 能用 | 同左 | 任何判断前面都能加 NOT。 |
| 或者 | `#OR` | 能用 | 同左 | 一样，一行成立就算成立。#IF(2) 是满足两行。 |
| 文字里有没有 | `CHECKCONTAINSTEXT S1 你好` | 认得，意思不一样 | `CHECKCONTAINSTEXT <$STR(S$话)> 你好` | 照抄不报错，但会拿「S1」这两个字去比。变量要写成 `<$STR(…)>`。 |
| 文字长度 | `CHECKSTRINGLENGTH S1 > 5` | 认得，意思不一样 | `CHECKSTRINGLENGTH <$STR(S$话)> > 5` | 同上，要写成 `<$STR(…)>`。一个汉字算 2。 |
| 文本里有没有这一行 | `CHECKTEXTLIST ..\QuestDiary\对照试.txt 你好` | 能用 | 同左 |  |
| 文件在不在 | `FILEEXISTS ..\QuestDiary\没有这个.txt` | 能用 | 同左 |  |
| 点按钮带来的参数 | `CHECKSCRIPTPARAM 1,2,3` | 要改写 | `CHKSTR <$PARAM1> = 1` | 链接写 `<点我/@页,1,2>`，目标页用 `<$PARAM1>`、`<$PARAM2>` 取。照抄等于没写这一行，谁都能过。更新 #413 合并后照抄也行。 |
| 定时器在不在 | `CHECKTIMER` | 没有 | — | 引擎有同名判断，但没有定时器时也算成立，别用它当冷却。冷却用 GETTIME 记时间。照抄等于没写这一行，谁都能过。 |

## 动作：物品和钱

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 给物品 | `GIVE 骨头 3` | 能用 | 同左 | 背包放不下时要看数量：比背包总格子还多，一件都不给；放得下一部分的，多出来的会丢掉。给之前先查 HASBAGSPACE。 |
| 给绑定的物品 | `GIVE 木剑 1 1` | 认得，意思不一样 | `GIVE 木剑 1 BIND=1` | 第三个数不认，照抄东西发不出来。还能写 EXPIRE=7d 限时。 |
| 给金币 | `GIVE 金币 10000` | 认得，意思不一样 | `GIVEGOLD 10000` | 金币不是物品，照抄会去找一件叫「金币」的东西，什么都不给。 |
| 给经验 | `GIVE 经验 10000` | 认得，意思不一样 | `GIVEEXP 10000` | 同上。 |
| 收物品 | `TAKE 骨头 2` | 能用 | 同左 | 收之前先用 CHECKITEM 查够不够。 |
| 收金币 | `TAKE 金币 10000` | 认得，意思不一样 | `TAKEGOLD 10000` | 同上，照抄一分钱都不收。 |
| 收身上穿的 | `TAKEW 屠龙 1` | 要改写 | `UNEQUIPITEM Weapon` <br> `#IF` <br> `CHECKITEM 屠龙 1` <br> `#ACT` <br> `TAKE 屠龙 1` <br> `给奖励` | 先脱下来，再查一遍包里有没有，有才收、才给奖励。背包满了或者装备脱不下来时，东西还在身上，不查就等于白送。照抄这一步不会做，也不报错。更新 #391 合并后照抄也行。 |
| 脱下装备 | `TAKEOFFITEM 1` | 要改写 | `UNEQUIPITEM Weapon` | 写部位英文名。背包满了脱不下来，要靠它收东西就再查一遍。照抄这一步不会做，也不报错。 |
| 脱下装备（扩展） | `TAKEEX 1` | 认得，意思不一样 | `TAKEEX 武器` | 位置号和 GOM 不一样，1 在这里是衣服，写中文名。脱到背包里，背包满了不脱。 |
| 穿上装备 | `TAKEON 屠龙 1` | 要改写 | `TAKEONITEM 屠龙 武器` | 背包里要有这件，等级职业要够。照抄这一步不会做，也不报错。更新 #391 合并后照抄也行。 |
| 一键回收 | `TAKEBAGITEM 回收.txt` | 要改写 | `TAKEBAGITEM 木剑\|铁剑 100 0 20 0 0 N$收了 0 2` | 写法不一样：名单、最多几件，每件给多少元宝、金币、泡点、经验，记数变量，最后写 0 2（带附加属性的不收）。整套看样例 19。照抄日志会报错，这一步不做。 |
| 加元宝 | `GAMEGOLD + 100` | 要改写 | `GIVECREDIT 100` | 照抄整行被悄悄扔掉，钱没给。 |
| 扣元宝 | `GAMEGOLD - 100` | 要改写 | `TAKECREDIT 100` | 照抄整行被悄悄扔掉，东西就白给了。 |
| 设元宝 | `GAMEGOLD = 100` | 要改写 | `TAKECREDIT <$CREDIT>` <br> `GIVECREDIT 100` | 先清零再给。照抄这一步不会做，也不报错。 |
| 加泡点 | `GAMEPOINT + 100` | 能用 | 同左 | 金刚石 GAMEDIAMOND、灵符 GAMEGIRD、荣誉 GAMEGLORY、声望 CREDITPOINT 一样。扣的时候不够，就一点都不扣，后面的行照跑，所以先查够不够。 |
| 定时加元宝 | `AUTOADDGAMEGOLD START 60 1` | 要改写 | `SETONTIMER 9 60` | 开个 60 秒的定时器，在 [@OnTimer9] 里写 GIVECREDIT 1。停用 SETOFFTIMER 9。照抄这一步不会做，也不报错。 |
| 收刚查的那件 | `TAKECHECKITEM` | 没有 | — | 再写一遍物品名去收。照抄这一步不会做，也不报错。 |
| 改装备附加属性 | `CHANGEITEMADDVALUE 1 0 + 5` | 认得，意思不一样 | `CHANGEITEMADDVALUE 武器 攻击 + 5` | 照抄不报错，但会改到别的部位、别的属性。位置和属性写中文名。 |
| 装备改名 | `CHANGEITEMNAME 1 我的屠龙` | 认得，意思不一样 | `CHANGEITEMNAME 武器 我的屠龙` | 照抄不报错，但 1 在这里是衣服，改到衣服上去了。写中文名。 |
| 装备名字改颜色 | `CHANGEITEMNAMECOLOR 1 250` | 认得，意思不一样 | `CHANGEITEMNAMECOLOR 武器 250` | 照抄不报错，但 1 在这里是衣服。写中文名。 |
| 改装备持久 | `CHANGEITEMDURA 1 + 1000` | 要改写 | `CHANGEITEMDURA 武器 CURRENT + 1000` | 中间多一个词：CURRENT 当前持久，MAX 最大持久。照抄日志会报错，这一步不做。更新 #414 合并后照抄也行。 |
| 特修身上装备 | `REPAIRALL` | 等合并 | — | 现在让玩家点 `<特修/@SREPAIR>`。合并后 REPAIRALL 写在 #IF 的最后一条，成立就扣钱修好；不扣钱的写 ACTREPAIRALL。照抄这一步不会做，也不报错。在更新 #400 里。 |
| 装备升级 | `UPGRADEITEMEX 1 0 10 100 1` | 要改写 | `UPGRADEITEMEX 武器 MaxDC 2 50 N$成没成` | 写法不一样：部位、属性、加几点、百分之几、结果变量。成功写 1，没成功写 0，失败不会碎。照抄日志会报错，这一步不做。 |
| 打开放装备的框 | `OPENUPGRADEDLG 装备升级` | 要改写 | `OPENITEMBOX @放好了 放入装备` | 玩家点确定后跳到 [@放好了]。照抄这一步不会做，也不报错。更新 #400 合并后照抄也行。 |
| 框里的东西退回去 | `RECLAIMITEM` | 要改写 | `RETURNOKITEM` | 照抄这一步不会做，也不报错。更新 #400 合并后照抄也行。 |
| 收走框里的东西 | `TAKEDLGITEM` | 能用 | 同左 | TAKEOKITEM 也一样。 |
| 地上撒东西 | `THROWITEM 3 330 330 10 回城卷 5 60 1` | 认得，意思不一样 | `THROWITEM 3 330 330 10 回城卷 5\|60 1 1` | 数量和秒数中间用竖线，照抄时秒数不起作用。撒金币一行最多 500，要多撒就多写几行。 |
| 清地上的东西 | `CLEARITEMMAP 3 330 330 10 金币` | 能用 | 同左 |  |
| 爆背包 | `SCATTERBAGITEMS` | 没有 | — | 不带参数什么都不做。后面写怪名，是在脚下撒一份那只怪的爆率，也不动背包。 |
| 刷新背包 | `REFRESHBAG` | 没有 | — | 不用写，东西变了客户端自己会刷新。照抄这一步不会做，也不报错。 |
| 加背包格子 | `CHANGEBAGCOUNT + 6` | 没有 | — | 照抄这一步不会做，也不报错。 |
| 加负重 | `ADDMAXWEIGHT + 100` | 要改写 | `ADDHUMSTAT 负重 BagWeight 100` | 第一个词是来源名字，自己起。下线就没了，上线时再加一遍。照抄这一步不会做，也不报错。更新 #406 合并后照抄也行。 |
| 加死亡不掉次数 | `NOTDROPITEMCOUNT = 3` | 能用 | 同左 | 加写 >，减写 <，像 NOTDROPITEMCOUNT > 1。写成 + 和 - 不动，也不报错。只保到下线。 |
| 加进名单 | `ADDNAMELIST ..\QuestDiary\名单.txt` | 能用 | 同左 | 删是 DELNAMELIST，清空是 CLEARNAMELIST。名单按名字认人，防重复领改用 [编号] 标记更稳。 |
| 行会加进名单 | `ADDGUILDLIST ..\QuestDiary\行会.txt` | 能用 | 同左 | 删是 DELGUILDLIST。 |
| 加会员到期时间 | `ADDUSERDATE ..\QuestDiary\会员.txt` | 等合并 | — | 照抄这一步不会做，也不报错。在更新 #391 里。 |

## 动作：人物

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 加等级 | `CHANGELEVEL + 1` | 认得，意思不一样 | `MOV N$新等级 <$LEVEL>` <br> `INC N$新等级 1` <br> `CHANGELEVEL <$STR(N$新等级)>` | 照抄不报错，但什么都不变，这里只能直接设。 |
| 设等级 | `CHANGELEVEL = 50` | 认得，意思不一样 | `CHANGELEVEL 50` | 照抄不报错，但什么都不变。不写等号。 |
| 加经验 | `CHANGEEXP + 50` | 能用 | 同左 |  |
| 转职业 | `CHANGEJOB Wizard` | 要改写 | `CHANGECLASS Wizard` | Warrior 战士、Wizard 法师、Taoist 道士。技能不会清，要另外写 CLEARSKILL。照抄这一步不会做，也不报错。 |
| 换性别 | `CHANGEGENDER 1` | 认得，意思不一样 | `CHANGEGENDER` | 后面的数没用，只会男变女、女变男。先用 CHECKGENDER 查一下。 |
| 设 PK 值 | `CHANGEPKPOINT = 0` | 要改写 | `SETPKPOINT 0` | 照抄这一步不会做，也不报错。 |
| 减 PK 值 | `CHANGEPKPOINT - 100` | 要改写 | `REDUCEPKPOINT 100` | 加是 INCREASEPKPOINT。照抄这一步不会做，也不报错。 |
| 转生 | `RENEWLEVEL 1 30 0` | 认得，意思不一样 | `MOV N$转 <$RELEVEL>` <br> `INC N$转 1` <br> `RENEWLEVEL <$STR(N$转)> 30` | 这里是把转生次数直接设成 1，不是加 1。照抄的话，每次照样收钱、降级，次数永远停在 1，3 转的点一下变回 1 转。要先取出现在几转，加 1 再设。一次转几次，INC 后面就写几。第三个数（属性点）不起作用。 |
| 清转生 | `RESTRENEWLEVEL` | 要改写 | `SETREBIRTH 0` | 照抄这一步不会做，也不报错。 |
| 给属性点 | `BONUSPOINT + 10` | 等合并 | — | 照抄这一步不会做，也不报错。在更新 #400 里。 |
| 加永久属性 | `USEBONUSPOINT 1 + 20` | 要改写 | `ADDHUMSTAT 永久 攻击 1` | ADDHUMSTAT 下线就没了，记进变量，上线时再加一遍。写法看样例 29。照抄这一步不会做，也不报错。更新 #400 合并后照抄也行。 |
| 临时加属性 | `CHANGEHUMABILITY 5 + 100 60` | 要改写 | `ADDCUSTOMBUFF 名字 60` | 先在 Configs\CustomBuffs.ini 里配好这个 BUFF 加什么。照抄这一步不会做，也不报错。更新 #391 合并后照抄也行。 |
| 改模式（无敌隐身） | `CHANGEMODE 1 1` | 认得，意思不一样 | `CHANGEMODE INVINCIBLE ON` | 照抄不报错，但数字不认，什么都不变。无敌 INVINCIBLE，隐身 HIDDEN，关写 OFF。 |
| 改模式带时间 | `CHANGEMODEEX 1 60` | 要改写 | `CHANGEMODE INVINCIBLE ON` <br> `DELAYGOTO 60 @关无敌` | 到时间在 [@关无敌] 里写 CHANGEMODE INVINCIBLE OFF。照抄这一步不会做，也不报错。更新 #406 合并后照抄也行。 |
| 临时特殊属性 | `CHANGESP 7 1 40` | 等合并 | — | 麻痹、复活、护身这些。照抄这一步不会做，也不报错。在更新 #406 里。 |
| 加血 | `HUMANHP + 5` | 能用 | 同左 | 一样。扣血写 -，也能写 GIVEHP 5、GIVEHP -5。 |
| 设血量 | `HUMANHP = 5` | 能用 | 同左 | 一样。只写一个数的 HUMANHP 50（百分之五十）没有反应，按百分比加用 ADDHPPER。 |
| 加魔法 | `HUMANMP + 100` | 要改写 | `GIVEMP 100` | 照抄这一步不会做，也不报错。更新 #398 合并后照抄也行。 |
| 按百分比加血 | `ADDHPPER 100` | 能用 | 同左 | 魔法写 ADDHPPER 100 MP。 |
| 杀死自己 | `KILL` | 能用 | 同左 |  |
| 复活 | `REALIVE` | 能用 | 同左 | 只能在死了以后还会跑的页里用，比如定时器。 |
| 让人中毒 | `MAKEPOSION 0 10 5` | 认得，意思不一样 | `MAKEPOSION 绿毒 10 5` | 照抄不报错，但编号和 GOM 不一样。写中文：绿毒、红毒、减速、冰冻、眩晕、麻痹。 |
| 学技能 | `ADDSKILL 烈火剑法 3` | 要改写 | `GIVESKILL FlamingSword 3` | 技能写英文名。中英对照看手册第二十七章。照抄这一步不会做，也不报错。 |
| 删技能 | `DELSKILL 烈火剑法` | 要改写 | `REMOVESKILL FlamingSword` | 同上。照抄这一步不会做，也不报错。 |
| 删全部技能 | `CLEARSKILL` | 能用 | 同左 | 只删别的职业的：DELNOJOBSKILL。 |
| 改技能等级 | `SKILLLEVEL 烈火剑法 = 3` | 能用 | 同左 | 加一级写 SKILLLEVEL 烈火剑法 + 1。 |
| 清技能冷却 | `CLEARSKILLWAITTIME 烈火剑法` | 能用 | 同左 |  |
| 换技能 | `CONVERTSKILL 野蛮冲撞 烈火剑法` | 要改写 | `REMOVESKILL ShoulderDash` <br> `GIVESKILL FlamingSword 0` | 删一个学一个。照抄这一步不会做，也不报错。更新 #414 合并后照抄也行。 |
| 换发型 | `HAIRSTYLE 2` | 要改写 | `CHANGEHAIR 2` | 0 到 9。照抄这一步不会做，也不报错。 |
| 名字前后加称号 | `SETRANKLEVELNAME [王者]%s` | 要改写 | `CONFERTITLE 称号名` | 改用称号，先在 Configs 里配好。照抄这一步不会做，也不报错。 |
| 改人名颜色 | `CHANGENAMECOLOR 250` | 认得，意思不一样 | `CHANGENAMECOLOR #00FF00` | 颜色写 #红绿蓝 或英文名，GOM 的色号对不上。DEFAULT 恢复原样。 |
| 给称号 | `CONFERTITLE 称号名` | 能用 | 同左 | 收称号 DEPRIVETITLE，全收写 DEPRIVETITLE ALL。 |
| 人物改名 | `CHANGEHUMNAME 新名字` | 没有 | — | 照抄这一步不会做，也不报错。 |
| 设会员等级 | `SETMEMBERLEVEL = 1` | 要改写 | `CALCVAR HUMAN 会员等级 = 1` | 类型一样：CALCVAR HUMAN 会员类型 = 1。照抄这一步不会做，也不报错。更新 #391 合并后照抄也行。 |
| 踢下线 | `KICK` | 能用 | 同左 | 踢别人写 KICK 名字，踢全部 KICKALLPLAY。 |
| 小退 | `LOGOUT` | 能用 | 同左 |  |
| 改管理权限 | `CHANGEPERMISSION 10` | 没有 | — | 不做，太危险。照抄这一步不会做，也不报错。 |
| 清仓库密码 | `CLEARPASSWORD` | 没有 | — | 照抄这一步不会做，也不报错。 |
| 杀怪经验倍数 | `KILLMONEXPRATE 200 3600` | 能用 | 同左 | 一样，200 是两倍。攻击 POWERRATE、爆率 KILLMONBURSTRATE 也一样。 |
| 改速度 | `CHANGESPEED 0 3` | 要改写 | `CHANGESPEED 1 3` | 第一个数写 1 到 3，1 跑步、2 攻击、3 施法。写 0 没反应。 |
| 强制攻击模式 | `SETHUMATTACKMODE 1` | 认得，意思不一样 | `SETHUMATTACKMODE 全体` | 照抄不报错，但数字和 GOM 不一样，1 在这里是组队。写中文。 |
| 在线泡经验 | `SETAUTOGETEXP 60 100 1 3` | 要改写 | `SETONTIMER 8 60` | 开个定时器，在 [@OnTimer8] 里查 INSAFEZONE 再给经验。照抄这一步不会做，也不报错。更新 #399 合并后照抄也行。 |
| 右上角 BUFF 图标 | `SETCLIENTBUFF 1 100 60 1 0` | 要改写 | `ADDCUSTOMBUFF 名字 60` | 图标、名字、属性都在 Configs\CustomBuffs.ini 里配。照抄这一步不会做，也不报错。 |
| 变身 | `CHANGEAPPR 10 60` | 能用 | 同左 | 外观编号只到 99，和 GOM 的编号对不上。 |

## 动作：传送和地图

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 随机传到一张图 | `MAP 3` | 能用 | 同左 |  |
| 传到坐标 | `MAPMOVE 3 330 330` | 能用 | 同左 | MOVE 一样。 |
| 传到坐标附近 | `MAPMOVE 3 330 330 5` | 认得，意思不一样 | `MOVR N$传X 325 335` <br> `MOVR N$传Y 325 335` <br> `MOVE 3 <$STR(N$传X)> <$STR(N$传Y)>` | 第四个数（范围）没用，都落在同一格。要散开就自己随机坐标。 |
| 回城 | `GOHOME` | 能用 | 同左 |  |
| 到时间拉回来 | `TIMERECALL 30` | 认得，意思不一样 | `TIMERECALL 1800 @到点` | GOM 写分钟，这里写秒，照抄 30 分钟会变成 30 秒。后面写到点跳哪一页。 |
| 取消拉回 | `BREAKTIMERECALL` | 能用 | 同左 |  |
| 整队传送 | `GROUPMAPMOVE 3 330 330 40` | 能用 | 同左 | 一样，40 级以下的留在原地。随机坐标用 GROUPMOVE。 |
| 整行会传送 | `GUILDMAPMOVE 3 330 330 40` | 能用 | 同左 | 要会长点才行。 |
| 一张图的人全传走 | `MOVEMAPPLAY 3 0 330 330` | 能用 | 同左 |  |
| 记住这里 | `TAGMAPINFO 1` | 要改写 | `MOV S$记图 <$MAP>` <br> `MOV N$记X <$X_COORD>` <br> `MOV N$记Y <$Y_COORD>` | 用三个变量记。整套写法看样例 02。照抄这一步不会做，也不报错。更新 #399 合并后照抄也行。 |
| 回到记住的地方 | `TAGMAPMOVE 1` | 要改写 | `MOVE <$STR(S$记图)> <$STR(N$记X)> <$STR(N$记Y)>` | 同上。照抄这一步不会做，也不报错。更新 #399 合并后照抄也行。 |
| 批量传送 | `BATCHMOVE 3 5 @页` | 等合并 | — | 用 DELAYGOTO 一页接一页写。照抄这一步不会做，也不报错。在更新 #415 里。 |
| 改地图名 | `CHANGEMAPDESC 新名字 1` | 能用 | 同左 | 改的是自己站的这张图。1 是重启后还在，0 是临时。后面再写地图编号，就改那一张。名字写 * 恢复原名。 |
| 地图特效 | `MAPEFFECT 330 330 1` | 认得，意思不一样 | 同左 | 参数比 GOM 多，亮度最多写 4，不然天黑时玩家会掉线。写之前看手册「脚本特效」。 |
| 个人定时器 | `SETONTIMER 1 60` | 能用 | 同左 | 每 60 秒跑一次 [@OnTimer1]，写在 00Default.txt。停是 SETOFFTIMER 1。下线就没了，上线要重新开。 |
| 地图经验倍数 | `MAPKILLMONEXPRATE 3 200` | 能用 | 同左 | 200 是两倍。 |

## 动作：怪物和宝宝

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 刷怪 | `MONGENEX 3 330 330 白野猪 10 5` | 认得，意思不一样 | `MONGENEX 3 330 330 WhiteBoar 10 5` | 顺序和 GOM 一样，但怪名只认数据库里的内部名。底板的怪是英文名，写中文刷不出来，也不报错。 |
| 刷怪（三行写法） | `PARAM1 3` <br> `PARAM2 330` <br> `PARAM3 330` <br> `MONGEN 白野猪 5` | 认得，意思不一样 | `PARAM1 3` <br> `PARAM2 330` <br> `PARAM3 330` <br> `MONGEN WhiteBoar 5` | 怪名同上。范围不起作用，全刷在一格，建议改用 MONGENEX。 |
| 脚下刷怪 | `MOB 白野猪 1` | 要改写 | `MONGENEX <$MAP> <$X_COORD> <$Y_COORD> WhiteBoar 1 1` | 怪名同上。照抄这一步不会做，也不报错。 |
| 怪物攻城 | `MISSION 3 330 330` | 等合并 | — | 连着 MOBPLACE 一起用的那套。照抄这一步不会做，也不报错。在更新 #399 里。 |
| 清图上的怪 | `CLEARMAPMON 3` | 能用 | 同左 | MONCLEAR 也认。宝宝、守卫、沙城的门不会清。 |
| 召唤宝宝 | `RECALLMOB 神兽 7 1440` | 要改写 | `GIVEPET Shinsu 1 7` | 怪名、几只、等级。怪名写数据库里的英文名。没有叛变时间。照抄这一步不会做，也不报错。 |
| 杀掉宝宝 | `KILLSLAVE` | 要改写 | `CLEARPETS` | 下一刻才死，同一页里马上查数量还在。照抄这一步不会做，也不报错。 |
| 改宝宝等级 | `CHANGESLAVELEVEL + 1` | 要改写 | `CHANGESLAVELEVEL * + 1` | 中间多写宝宝名字，* 是全部。照抄日志会报错，这一步不做。 |
| 宝宝叫到身边 | `MOVESLAVE` | 要改写 | `MOVESLAVE * <$X_COORD> <$Y_COORD>` | 要写宝宝名字和坐标。照抄日志会报错，这一步不做。 |
| 再爆一次 | `MONITEMS 1` | 能用 | 同左 | 写在杀怪触发里。 |

## 动作：提示和窗口

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 全服公告 | `SENDMSG 0 你好` | 要改写 | `GLOBALMESSAGE "你好" Announcement` | SENDMSG 整行不认，照抄什么都不出来。文字用双引号包住。 |
| 全服聊天栏 | `SENDMSG 1 你好` | 要改写 | `GLOBALMESSAGE "你好" System` | 同上。照抄这一步不会做，也不报错。 |
| 给自己的提示 | `SENDMSG 5 你好` | 要改写 | `LOCALMESSAGE "你好" System` | 类型 5、6、7 都这样改。写 Hint 是另一种颜色。照抄这一步不会做，也不报错。 |
| 自定颜色的提示 | `SENDMSG 6 253 255 你好` | 要改写 | `LOCALMESSAGE "你好" Hint` | 聊天栏里定不了颜色。要颜色用 SENDCENTERMSG。照抄这一步不会做，也不报错。 |
| 屏幕中间大字 | `SENDCENTERMSG 253 0 你好 1 5` | 能用 | 同左 | 前景、背景、文字、范围、秒数。范围 0 自己 1 全服 2 行会 4 本图。文字里有空格要加双引号。 |
| 屏幕滚动字 | `SENDMOVEMSG 1 253 255 100 1 你好` | 认得，意思不一样 | 同左 | 第一个数 0 是全服，1 是自己。 |
| 倒计时提示 | `SENDDELAYMSG 倒计时%s秒 60 253 1 @页` | 能用 | 同左 | 小退就取消。 |
| 聊天框置顶 | `SENDTOPCHATBOARDMSG 1 253 255 60 你好` | 认得，意思不一样 | 同左 | 第一个数 0 是全服，1 是自己。 |
| 弹窗确认 | `MESSAGEBOX 确定吗 @是 @否` | 能用 | 同左 | 出现在 NPC 对话框里，不是单独的小窗。 |
| 关对话框 | `CLOSE` | 要改写 | `不用写` | 这一页没有 #SAY 就自己关。照抄这一步不会做，也不报错。 |
| 放声音 | `PLAYSOUND 1.wav` | 认得，意思不一样 | `PLAYSOUND 10001` | 照抄不报错，但只认声音编号，写文件名没声音。 |
| 放音乐 | `PLAYMUSIC 1.mp3` | 没有 | — | 照抄这一步不会做，也不报错。 |
| 打开网页 | `OPENWEBSITE http://example.com` | 要改写 | `OPENBROWSER http://example.com` | 照抄这一步不会做，也不报错。 |
| 大对话框 | `OPENMERCHANTBIGDLG 3 607 0 1 1 1 1` | 要改写 | `<Panel>、<Img> 排版标签` | 不用命令，在 #SAY 里用排版标签自己摆。看手册第二十二章。照抄这一步不会做，也不报错。 |
| 界面按钮 | `ADDBUTTON 1 1 100 100` | 要改写 | `SHOWMAINBUTTON 按钮名` | 按钮先在配置里写好。看手册第二十一章。照抄这一步不会做，也不报错。 |
| 掷骰子 | `PLAYDICE 1 @页` | 要改写 | `MOVR N$骰子 1 6` | 没有动画，直接出点数。照抄这一步不会做，也不报错。更新 #400 合并后照抄也行。 |
| 替玩家说话 | `ENABLESENDSAY 你好` | 没有 | — | 照抄这一步不会做，也不报错。 |
| 执行 GM 命令 | `GMEXECUTE @make 木剑` | 认得，意思不一样 | 同左 | 要点的人自己是管理员才行，普通玩家点了没反应。 |
| 发邮件 | `SENDMAIL 标题 内容 3 张三` | 能用 | 同左 | 3 是寄给后面写的人。0 或者不写是自己，1 是在线的人，2 是所有人。标题和内容有空格要加双引号。带东西的看手册「邮件命令」。 |

## 动作：行会沙城婚姻

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 建行会 | `ADDGUILD 天下` | 能用 | 同左 | 照样查等级、钱和沃玛号角。 |
| 加进行会 | `ADDGUILDMEMBER 天下 张三` | 要改写 | `ADDTOGUILD 天下` | 加的是点的这个人。照抄这一步不会做，也不报错。 |
| 踢出行会 | `DELGUILDMEMBER 张三` | 要改写 | `REMOVEFROMGUILD 天下` | 踢的是点的这个人。照抄这一步不会做，也不报错。 |
| 加入攻城列表 | `ADDTOCASTLEWARLIST *` | 认得，意思不一样 | `ADDATTACKSABUKALL` | 这里第一个词是城名，* 会当成城名。所有行会一起报名用 ADDATTACKSABUKALL。 |
| 求婚 | `MARRY REQUESTMARRY` | 等合并 | — | 玩家自己用 @结婚 那套命令。照抄这一步不会做，也不报错。在更新 #392 里。 |
| 离婚 | `UNMARRY REQUESTUNMARRY` | 等合并 | — | 照抄这一步不会做，也不报错。在更新 #392 里。 |
| 拜师 | `MASTER REQUESTMASTER` | 等合并 | — | 照抄这一步不会做，也不报错。在更新 #392 里。 |
| 出师 | `UNMASTER REQUESTUNMASTER` | 等合并 | — | 照抄这一步不会做，也不报错。在更新 #392 里。 |

## 动作：跳页和流程

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 跳页 | `GOTO @页` | 能用 | 同左 | 写在 00Default.txt 里，有几页都跳到同一页时，那一页会跑好几遍，改用 CALLEX。这一页剩下的行会先跑完才跳，后面的行要用到那一页结果的，也写 CALLEX。 |
| 停下 | `BREAK` | 认得，意思不一样 | 同左 | 这里只是后面几段不再跑，同一个 #ACT 里 BREAK 下面的行照样跑。BREAK 要写在这一段的最后一行。 |
| 过一会儿跳页 | `DELAYGOTO 5000 @页` | 认得，意思不一样 | `DELAYGOTO 5 @页` | GOM 写毫秒，这里写秒，照抄 5 秒会变成 83 分钟。要写毫秒用 DELAYCALL 5000 @页。写在 00Default.txt 里，有几页都跳到同一页时，那一页会跑好几遍，改用 CALLEX。 |
| 取消延时跳页 | `CLEARDELAYGOTO` | 能用 | 同左 |  |
| 循环跳页 | `LOOPGOTO @页 10` | 能用 | 同左 | 次数写 0 也会跑一次。 |
| 随机跳页 | `RANDOMGOTO 100 30:@甲 70:@乙` | 认得，意思不一样 | `RANDOMGOTO 100 30:@甲 100:@乙` | 这里是一个一个单独抽，不是合起来一百。照抄时五次里有一次哪一页也不去，前面扣了钱就白扣。最后一页写满 100，保证总有一页会跑。 |
| 调用一页 | `CALLEX @页` | 能用 | 同左 | 跑完那一页再回来接着往下。 |
| 调用别的文件 | `#CALL [\功能\a.txt] @页` | 要改写 | `CALLEX NPCs/功能/a.txt @页` | #CALL 写在脚本里，整个文件都载不进去。要么这样改，要么文件末尾 #INSERT [NPCs\功能\a.txt]。 |
| 设标记 | `SET [100] 1` | 能用 | 同左 |  |
| 清一段标记 | `RESET [100] 3` | 要改写 | `SET [100] 0` <br> `SET [101] 0` <br> `SET [102] 0` | 照抄整行被悄悄扔掉，标记没清。一个一个写。 |

## 动作：变量和算数

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 设变量 | `MOV N1 10` | 认得，意思不一样 | `MOV N$次数 10` | 照抄能存，但后面的 INC、DEC、EQUAL 都不认 N1，等于没用。换成 N$名字。 |
| 加 | `INC N1 10` | 要改写 | `INC N$次数 10` | 照抄整行被悄悄扔掉。 |
| 减 | `DEC N1 10` | 要改写 | `DEC N$次数 10` | 同上。照抄这一步不会做，也不报错。 |
| 乘 | `MUL N1 10` | 要改写 | `MUL N$次数 <$STR(N$次数)> 10` | 这里写三个：结果、数一、数二。照抄日志会报错，这一步不做。 |
| 除 | `DIV N1 10` | 要改写 | `DIV N$次数 <$STR(N$次数)> 10` | 同上，去掉小数。照抄日志会报错，这一步不做。 |
| 百分比 | `PERCENT N1 200` | 要改写 | `PERCENT N$次数 <$STR(N$次数)> 200` | 数一占数二的百分之几。照抄日志会报错，这一步不做。 |
| 随机数 | `MOVR N1 10` | 要改写 | `MOVR N$点 1 10` | 写从几到几。照抄日志会报错，这一步不做。 |
| 算式 | `FORMULATION (1+2)*3 N1` | 要改写 | `FORMULATION (1+2)*3 N$得数` | 照抄日志会报错，这一步不做。 |
| 文字接上 | `INC S1 你好` | 要改写 | `INC S$话 你好` | 照抄这一步不会做，也不报错。 |
| 定义变量 | `VAR INTEGER HUMAN 积分` | 能用 | 同左 | 可以不写，用到就有。 |
| 改自定义变量 | `CALCVAR HUMAN 积分 + 10` | 能用 | 同左 | 全服的写 GLOBAL。 |
| 存变量 | `SAVEVAR HUMAN 积分 ..\QuestDiary\数据.txt` | 要改写 | `不用写` | 变量改了自己会存。LOADVAR 也不用写。照抄这一步不会做，也不报错。 |
| 读别人的变量 | `GETHUMVAR 张三 N1 N2` | 要改写 | `GETHUMVAR 张三 N$积分 N$他的积分` | 张三不在线也能读自定义变量，读等级要在线。照抄日志会报错，这一步不做。 |
| 改别人的变量 | `SETHUMVAR 张三 N1 5` | 要改写 | `SETHUMVAR 张三 N$积分 5` | 照抄日志会报错，这一步不做。 |
| 变量排行 | `SORTVARTOLIST 积分 来源.txt 输出.txt 1 1` | 认得，意思不一样 | `SORTVAR N$积分 10 A9001 G9001` | 照抄能排文本，但变量在这里不存成文本。直接排变量更省事：前十名的名字放进 A9001 到 A9010，数放进 G9001 到 G9010。 |

## 动作：文字和文件

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 随机取一行 | `GETRANDOMLINETEXT ..\QuestDiary\文本.txt S1` | 要改写 | `GETRANDOMTEXT ..\QuestDiary\对照试.txt S1` | 结果只能放 S1 这类临时变量，写 S$名字、T1 都拿不到。照抄这一步不会做，也不报错。更新 #413 合并后照抄也行。 |
| 取第几行 | `GETLISTSTRING ..\QuestDiary\文本.txt 0 S1` | 要改写 | `GETLISTSTRING ..\QuestDiary\对照试.txt 0 S$一句` | 从 0 开始数。照抄日志会报错，这一步不做。 |
| 文本加一行 | `ADDTEXTLIST ..\QuestDiary\文本.txt 你好` | 能用 | 同左 | 删是 DELTEXTLIST。 |
| 读 ini | `READINIVALUE ..\QuestDiary\a.ini 段 键 S1` | 要改写 | `READCONFIGFILEITEM ..\QuestDiary\对照试.ini 段 键 S$值` | 名字不同，顺序一样。照抄这一步不会做，也不报错。 |
| 写 ini | `WRITEINIVALUE ..\QuestDiary\a.ini 段 键 值` | 要改写 | `WRITECONFIGFILEITEM ..\QuestDiary\a.ini 段 键 值` | 照抄这一步不会做，也不报错。 |
| 建文件 | `CREATEFILE ..\QuestDiary\a.txt` | 能用 | 同左 |  |
| 删文件 | `DELETEFILE ..\QuestDiary\a.txt` | 等合并 | — | 清空内容用 CLEARNAMELIST。照抄这一步不会做，也不报错。在更新 #415 里。 |
| 文字长度 | `TEXTLENGTH 你好 N1` | 认得，意思不一样 | `TEXTLENGTH 你好 N$长` | 照抄能取到数，但 N1 后面没法比大小。一个汉字算 2。 |
| 分割文字 | `TEXTSPLIT / a/b/c S1` | 要改写 | `STRSPLIT N$段数 a/b/c / T9001` | 先写放段数的变量，再写文字、分隔符。分开的字依次放进 T9001、T9002……照抄这一步不会做，也不报错。更新 #398 合并后照抄也行。 |
| 分割文字（老写法） | `EXTRACTSTRING : a:b S1 S2` | 要改写 | `STRSPLIT N$段数 a:b : T9001` | 同上。照抄这一步不会做，也不报错。更新 #398 合并后照抄也行。 |
| 替换文字 | `ANSIREPLACETEXT 你好吗 好 坏 S1` | 要改写 | `STRREPLACE S$话 你好吗 好 坏` | 结果变量写在最前面。照抄日志会报错，这一步不做。 |
| 相差几天 | `DAYSBETWEEN 2020-1-1 2019-1-1 N1` | 要改写 | `TIMEDIFF N$天 "2019-01-01" "2020-01-01" 天` | 早的写前面，写反了得到负数。照抄这一步不会做，也不报错。更新 #398 合并后照抄也行。 |
| 秒数换成时间 | `DECODESECTIME 3600 S1 S2` | 要改写 | `SECTOSTR S$时间 3600` | 照抄这一步不会做，也不报错。更新 #398 合并后照抄也行。 |
| 时间戳换日期 | `UNIXTOSTR 1669705167 S1 S2` | 等合并 | — | 直接显示现在的时间用 <$TIME(yyyy-MM-dd HH:mm)>。照抄这一步不会做，也不报错。在更新 #398 里。 |
| 背包里有几件 | `GETITEMSNUMBER 骨头 N1` | 要改写 | `GETITEMSNUMBER 骨头 N$有几个` | 照抄日志会报错，这一步不做。 |
| 地图人数取到变量 | `GETMAPHUMCOUNT 3 N1` | 要改写 | `GETMAPHUMCOUNT 3 0 N$人数` | 中间多一个 0。怪物数 GETMAPMONCOUNT 3 1 N$怪数，1 是不算宝宝。照抄日志会报错，这一步不做。 |
| 对面名字 | `GETPOSENAME S1` | 认得，意思不一样 | `GETPOSENAME S$对面` | 照抄能显示，但 S1 后面没法比较。前面没人时是空的。 |
| 自动挂机 | `STARTAUTOPLAYGAME` | 没有 | — | 玩家自己在内挂里开。照抄这一步不会做，也不报错。 |
| 离线挂机 | `OFFLINEPLAY 100` | 没有 | — | 引擎没有离线挂机。照抄这一步不会做，也不报错。 |

## 触发：上线下线

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 上线 | `[@Login]` | 要改写 | `[@_Login]` | 中间要加下划线，照抄 [@Login] 不会跑。触发页都放 Envir\NPCs\00Default.txt，就是 GOM 的 QFunction-0.txt。 |
| 小退 | `[@PlayReconnection]` | 能用 | 同左 | 里面只改变量、写文本，不要传送、给东西。 |
| 大退 | `[@PlayOffLine]` | 能用 | 同左 | 小退大退都要跑的写 [@_Logout]。 |
| 小退前 | `[@SoftClose]` | 能用 | 同左 | 里面写 DIABLESOFTCLOSE 就不让退。 |
| 开服 | `[@Startup]` | 能用 | 同左 | GOM 写在 QManage.txt，这里写在 00Default.txt。里面没有玩家，只能公告、刷怪、改全服变量。 |
| 每天第一次上线 | `[@NewDay]` | 要改写 | `[@_Daily]` | 过了零点以后第一次上线才跑，人一直在线跨零点不跑。发每天一次的东西，按日期变量查更稳。照抄这一页不会跑，也不报错。 |
| 定时器到点 | `[@OnTimer1]` | 能用 | 同左 | 和 SETONTIMER 1 秒数 配着用。 |
| 玩家打命令 | `[@UserCmd1]` | 要改写 | `[@_CustomCommand(回城)]` | 括号里直接写命令名，玩家打 @回城。不用 UserCmd.txt。照抄这一页不会跑，也不报错。 |
| 机器人定时 | `#AutoRun NPC MIN 5 @页` | 能用 | 同左 | 写在 Envir\Robot_def\RobotManage.txt。第一行写 ;!RobotSchedulesEnabled=True，所有 #AutoRun 都要放在第一个 [@页] 前面。 |

## 触发：打怪和死亡

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 杀怪 | `[@KillMon]` | 要改写 | `[@_KillMob]` | 只管一种怪写 [@_KillMob(白野猪)]。照抄这一页不会跑，也不报错。 |
| 组队杀怪 | `[@GroupKillMon]` | 能用 | 同左 |  |
| 杀人 | `[@KillPlay]` | 能用 | 同左 | 给杀人的一方跑。`<$KILLEDNAME>` 是被杀的人。 |
| 死亡 | `[@PlayDie]` | 能用 | 同左 | 也能写 [@_Die]。 |
| 复活 | `[@Revival]` | 能用 | 同左 |  |
| 得经验 | `[@GetExp]` | 能用 | 同左 | 给经验前跑。CHANGEGETEXP 能改这次给多少，写 150% 就是一倍半。 |
| 升级 | `[@LevelUp]` | 要改写 | `[@_LevelUp]` | [@PlayLevelUp] 也认。[@LevelUp] 不认，照抄不会跑。 |
| 打出伤害前 | `[@AttackDamage]` | 要改写 | `[@_AttackDamage]` | 名字前面加下划线。用 SETDAMAGE、DAMAGERATE 改伤害。照抄这一页不会跑，也不报错。 |
| 挨打掉血前 | `[@StruckDamage]` | 要改写 | `[@_StruckDamage]` | 同上。照抄这一页不会跑，也不报错。 |
| 攻击 | `[@Attack]` | 要改写 | `[@_Attack]` | 默认关着，在 Configs\ScriptVars.ini 的 [Triggers] 里打开。每刀都跑，别写重活。照抄这一页不会跑，也不报错。更新 #409 合并后照抄也行。 |
| 用技能 | `[@MagSelfFunc22]` | 要改写 | `[@_Magic(烈火剑法)]` | 括号里写技能名。默认关着，开关同上。照抄这一页不会跑，也不报错。更新 #393 合并后照抄也行。 |
| 对人用技能 | `[@MagTagFunc22]` | 要改写 | `[@_BeginMagic(烈火剑法)]` | 施法前跑，能拦下来。现在分不出打的是人还是怪。照抄这一页不会跑，也不报错。更新 #393 合并后照抄也行。 |
| 人死时要掉东西 | `[@HumDropUseItem]` | 要改写 | `[@_DieDropItem]` | 每件掉出前跑一次，写 CANCELTRIGGER 就不掉。整个不掉写在 [@_DieDrop]。照抄这一页不会跑，也不报错。 |
| 暴击 | `[@BlastHit]` | 能用 | 同左 |  |
| 宝宝升级 | `[@SlaveLevelUp]` | 能用 | 同左 | 宝宝打怪自己升级才跑，用命令改等级不跑。 |
| 宝宝死了 | `[@SlaveDied]` | 能用 | 同左 |  |
| 宝宝叛变 | `[@MobTreachery]` | 能用 | 同左 |  |

## 触发：物品装备

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 双击物品 | `[@StdModeFunc8]` | 要改写 | `[@_UseItem(8)]` | 物品类型设成 Script，Shape 填括号里的数。用完引擎自己扣一个，脚本里别再 TAKE。照抄这一页不会跑，也不报错。 |
| 用物品前 | `[@BeforeEatItem]` | 能用 | 同左 | 写 STOP 就不让用，东西不少。也能写 [@_UseItemBefore(物品名)]，那一页里要写 CANCELTRIGGER，不认 STOP。 |
| 穿上 | `[@TakeOnEx]` | 要改写 | `[@_Equip]` | [@TakeOn1] 这种带位置号的也认，1 是武器。照抄这一页不会跑，也不报错。 |
| 脱下 | `[@TakeOffEx]` | 要改写 | `[@_Unequip]` | [@TakeOff1] 也认。照抄这一页不会跑，也不报错。 |
| 穿之前 | `[@BeginTakeOn]` | 要改写 | `[@_TakeOnBefore]` | 写 CANCELTRIGGER 不让穿。照抄这一页不会跑，也不报错。 |
| 脱之前 | `[@BeginTakeOff]` | 要改写 | `[@_TakeOffBefore]` | 写 CANCELTRIGGER 不让脱。照抄这一页不会跑，也不报错。 |
| 捡东西 | `[@PickUpItemEx]` | 能用 | 同左 | 也能写 [@_PickUp(物品名)]。[@PickUpItem] 这种不带后缀的不认。 |
| 丢东西前 | `[@HumDropBagItem]` | 能用 | 同左 | 写 STOPITEMDROP 不让丢。 |
| 装备坏了 | `[@ItemDamage1]` | 要改写 | `[@ItemDamage]` | 不分位置，用 `<$ITEMSLOT>` 看是哪个位置。照抄这一页不会跑，也不报错。更新 #393 合并后照抄也行。 |
| 强化成功 | `[@UpgradeOK1]` | 能用 | 同左 | 没成功是 [@UpgradeFail1]。 |
| 凑齐套装 | `[@GroupItemOn1]` | 能用 | 同左 | 拆散是 [@GroupItemOff1]。 |
| BUFF 没了 | `[@BuffClose1]` | 要改写 | `[@_BuffEnd(名称)]` | 只管 CustomBuffs.ini 里自己配的 BUFF。照抄这一页不会跑，也不报错。 |
| 存仓库 | `[@SaveStorageItem]` | 能用 | 同左 | 取出来是 [@TakeBackItem]。 |
| 商城买东西 | `[@BuyShopItem]` | 能用 | 同左 |  |

## 触发：地图社交沙城

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 进地图 | `[@EnterMap]` | 能用 | 同左 | 只管一张图写 [@_MapEnter(3)]。 |
| 走到某一格 | `MapQuest 地图事件` | 要改写 | `[@_MapCoord(3,331,330)]` | 不用 MapQuest.txt，页名里直接写地图和坐标。 |
| 走路跑步 | `[@Walk]` | 等合并 | — | 现在没有每走一步都跑的触发。合并后走一步跑 [@Walk]，跑一步跑 [@Run]。照抄这一页不会跑，也不报错。在更新 #417 里。 |
| 上马下马 | `[@OnHorse]` | 能用 | 同左 | `<$MOUNTED>` 是 1 就是上马，0 是下马。 |
| 建队伍 | `[@GroupCreate]` | 能用 | 同左 | 进人 [@GroupAddMember]，退队 [@GroupDelMember]。 |
| 加入行会 | `[@GuildAddMember]` | 能用 | 同左 | 退会 [@GuildDelMember]。 |
| 入会前 | `[@ConfirmGuildAddMember]` | 能用 | 同左 | 写 CANCELTRIGGER 不让进。 |
| 开始攻城 | `[@BeginCastle]` | 能用 | 同左 | 结束 [@EndCastle]。 |
| 占领沙城 | `[@GetCastle0]` | 能用 | 同左 | 不分城写 [@BattleCastle]。[@GetCastle] 不带数字的不认。 |
| 结婚 | `[@Marry]` | 没有 | — | 照抄这一页不会跑，也不报错。 |
| 武器升级成功 | `[@WeaponRefineSuccess]` | 等合并 | — | 照抄这一页不会跑，也不报错。在更新 #417 里。 |
| 传送前 | `[@ConfirmMove]` | 能用 | 同左 | 写 CANCELTRIGGER 不让传。夫妻传送是 [@ConfirmDearRecall]。用卷轴、点 NPC 传送时才跑，脚本里的 MOVE 不跑。 |
| 聊天 | `[@Triggerchat]` | 能用 | 同左 | `<$CHATMSG>` 是说的话，写 CANCELTRIGGER 不让发。 |
| 看别人装备 | `[@QueryUserState]` | 能用 | 同左 |  |
| 点 NPC | `[@ClickNPC]` | 认得，意思不一样 | 同左 | 引擎认这个名字，但现在点 NPC 不会跑，是引擎的毛病，已经记进单子。 |
| 交易成功 | `[@DealEnd]` | 能用 | 同左 | 成交前是 [@DealBefore]。 |

## 变量文字：人物

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 名字 | `<$USERNAME>` | 能用 | 同左 |  |
| 等级 | `<$LEVEL>` | 能用 | 同左 |  |
| 职业 | `<$JOB>` | 要改写 | `<$CLASS>` | `<$JOB>` 不认，会原样显示。显示的是英文 Warrior、Wizard、Taoist。照抄会原样显示出来。 |
| 性别 | `<$SEX>` | 没有 | — | 没有。用 CHECKGENDER 判断，分两页写字。照抄会原样显示出来。 |
| 当前血量 | `<$HP>` | 能用 | 同左 | 最大 `<$MAXHP>`，魔法 `<$MP>`、`<$MAXMP>`。 |
| 当前经验 | `<$EXP>` | 能用 | 同左 | 升级要 `<$MAXEXP>`。 |
| 攻击 | `<$DC>` | 能用 | 同左 | 显示的是「下限-上限」。只要上限写 `<$MAXDC>`。魔法 `<$MC>`、道术 `<$SC>`、防御 `<$AC>`、魔防 `<$MAC>` 一样。 |
| 转生次数 | `<$RENEWLEVEL>` | 要改写 | `<$RELEVEL>` | 照抄会原样显示出来。 |
| PK 值 | `<$PKPOINT>` | 能用 | 同左 |  |
| 幸运 | `<$LUCK>` | 能用 | 同左 |  |
| 账号 | `<$USERID>` | 等合并 | — | 照抄会原样显示出来。在更新 #393 里。 |
| 登录 IP | `<$IPADDR>` | 能用 | 同左 |  |
| 在线多久 | `<$ONLINEMIN>` | 要改写 | `<$LOGINLONG>` | 单位是秒，从这次上线算起。照抄会原样显示出来。 |
| 宝宝数量 | `<$SLAVECOUNT>` | 能用 | 同左 |  |
| 队伍人数 | `<$GROUPMEMBERCOUNT>` | 能用 | 同左 |  |
| 配偶名字 | `<$DEARNAME>` | 等合并 | — | 照抄会原样显示出来。在更新 #413 里。 |
| 师父名字 | `<$MASTERNAME>` | 没有 | — | 照抄会原样显示出来。 |
| 机器码 | `<$MACHINEID>` | 没有 | — | 照抄会原样显示出来。 |

## 变量文字：钱

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 金币 | `<$GOLDCOUNT>` | 要改写 | `<$GAMEGOLD>` | 照抄会原样显示出来。更新 #409 合并后照抄也行。 |
| 元宝 | `<$GAMEGOLD>` | 认得，意思不一样 | `<$CREDIT>` | 最容易看错的一条。`<$GAMEGOLD>` 在这里是金币，元宝是 `<$CREDIT>`。 |
| 泡点 | `<$GAMEPOINT>` | 能用 | 同左 | 金刚石 `<$GAMEDIAMOND>`、灵符 `<$GAMEGIRD>`、荣誉 `<$GAMEGLORY>`、声望 `<$CREDITPOINT>`。 |

## 变量文字：地图时间

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 地图编号 | `<$MAP>` | 能用 | 同左 |  |
| 地图名字 | `<$MAPNAME>` | 等合并 | — | 只有编号，名字要自己写。照抄会原样显示出来。在更新 #413 里。 |
| 坐标 | `<$X>` | 要改写 | `<$X_COORD>` | 纵坐标 `<$Y_COORD>`。`<$X>`、`<$Y>` 不认，会原样显示。照抄会原样显示出来。 |
| 现在时间 | `<$DATETIME>` | 要改写 | `<$TIME(yyyy-MM-dd-HH:mm)>` | 括号里写想要的样子，按北京时间。中间要空格就整段加双引号，不然会原样显示。照抄会原样显示出来。 |
| 年月日 | `<$YEAR>` | 能用 | 同左 | `<$MONTH>`、`<$DAY>`、`<$MINUTE>` 也认。 |
| 几点 | `<$HOUR>` | 要改写 | `<$TIME(HH)>` | `<$HOUR>`、`<$SECOND>`、`<$WEEK>` 都不认。秒写 `<$TIME(ss)>`。照抄会原样显示出来。 |
| 在线人数 | `<$USERCOUNT>` | 能用 | 同左 |  |
| 服务器名字 | `<$SERVERNAME>` | 能用 | 同左 |  |

## 变量文字：行会沙城

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 行会名 | `<$GUILDNAME>` | 认得，意思不一样 | 同左 | 名字后面会多带一个空格和「行会」两个字，拿来比较永远不相等。查是不是某行会的人用 CHECKOFGUILD。 |
| 封号 | `<$RANKNAME>` | 能用 | 同左 |  |
| 沙城名 | `<$CASTLENAME>` | 能用 | 同左 |  |
| 占沙行会 | `<$OWNERGUILD>` | 要改写 | `<$CONQUESTOWNER(1)>` | 括号里是城堡编号。照抄会原样显示出来。更新 #393 合并后照抄也行。 |
| 沙城城主 | `<$LORD>` | 等合并 | — | 照抄会原样显示出来。在更新 #393 里。 |
| 沙城金币 | `<$CASTLEGOLD>` | 能用 | 同左 |  |

## 变量文字：装备

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 武器 | `<$WEAPON>` | 能用 | 同左 | 头盔 `<$HELMET>`、项链 `<$NECKLACE>`、戒指 `<$RING_L>` `<$RING_R>`、腰带 `<$BELT>`、鞋 `<$BOOTS>` 一样。 |
| 衣服 | `<$DRESS>` | 要改写 | `<$ARMOUR>` | 照抄会原样显示出来。更新 #393 合并后照抄也行。 |
| 左手镯 | `<$ARMRING_L>` | 要改写 | `<$BRACELET_L>` | 右手镯 `<$BRACELET_R>`。照抄会原样显示出来。更新 #393 合并后照抄也行。 |

## 变量文字：触发里用的

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 杀的怪 | `<$KILLMONNAME>` | 能用 | 同左 | 在 [@_KillMob] 里也能写 `<$MONNAME>`，怪物等级 `<$MONLEVEL>`。 |
| 谁杀了我 | `<$KILLER>` | 能用 | 同左 |  |
| 按钮带的参数 | `<$SCRIPTPARAM1>` | 能用 | 同左 | 写 `<$PARAM1>` 也行。链接写 `<点我/@页,第一个,第二个>`，斜杠后面整段最多 30 个字符。 |
| 命令后面的字 | `<$PARAM(0)>` | 没有 | — | 命令只认名字，后面的字拿不到，照抄会原样显示出来。要让玩家填字，用 @@ 输入框。 |
| 改伤害里的伤害 | `<$DAMAGEVALUE>` | 要改写 | `<$DAMAGE>` | 用在 [@_AttackDamage] 里。照抄会原样显示出来。更新 #400 合并后照抄也行。 |

## 变量文字：自己存的

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 个人数字，下线就没 | `N1 P1 D1 M1` | 认得，意思不一样 | `N$名字` | N1 这些只能 MOV 和显示，加减、比大小都不认。N$名字 全都能用，下线、重启都还在，要每次清零就自己 MOV 0。 |
| 个人文字 | `S1` | 认得，意思不一样 | `S$名字` | 同上。 |
| 个人数字，一直存着 | `U1` | 能用 | 同左 | 一样。 |
| 个人文字，一直存着 | `T1` | 能用 | 同左 | 一样。 |
| 每天清零的 | `J1` | 认得，意思不一样 | `N$名字` | 没有自己清零的变量。存一个日期，和今天不一样就清。写法看样例 08。 |
| 全服数字 | `G1` | 能用 | 同左 | 一样，重启也在。要用现成名字写 GLOBAL 名字。 |
| 全服文字 | `A1` | 能用 | 同左 | 一样。 |
| 全服数字，重启就没 | `I1` | 认得，意思不一样 | `G1` | I1 只能 MOV 和显示。用 G 变量，在 [@Startup] 里清零。 |
| 显示变量 | `<$STR(U1)>` | 能用 | 同左 | 自定义变量写 `<$HUMAN(积分)>`、`<$GLOBAL(积分)>`。 |

## NPC 界面：对话框

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 换行 | `一句话\` | 要改写 | `一句话` | GOM 用 \ 换行，这里写几行就显示几行。行尾的 \ 要删掉，不然会原样显示出来。 |
| 按钮 | `<回收/@回收>` | 能用 | 同左 | 一样。 |
| 按钮带参数 | `<买木剑/@买(木剑,1)>` | 要改写 | `<买木剑/@买,木剑,1>` | 用逗号隔开，不用括号。目标页用 `<$PARAM1>`、`<$PARAM2>` 取。带括号的按钮两个写在一行，玩家点开就卡死，逗号的没事。 |
| 彩色字 | `<红字/FCOLOR=249>` | 要改写 | `{红字/Red}` | 用大括号，颜色写英文名：Red 红、Yellow 黄、Lime 绿、Cyan 青。按钮上不要再套颜色。 |
| 彩色字（另一种） | `{红字/FCOLOR=249}` | 要改写 | `{红字/Red}` | 同上。 |
| 自动换色 | `<字/AUTOCOLOR=249,250>` | 要改写 | `{字/Red}` | 只能一种颜色，不会变。 |
| 让玩家填字 | `<填名字/@@InputString1>` | 能用 | 同左 | 目标页写 [@InputString1]，填的字用 `<$STR(S1)>` 取。 |
| 让玩家填数 | `<填数量/@@InputInteger1>` | 要改写 | `<填数量/@@数量>` | 目标页写 [@@数量]，#ACT 里先 MOV U21 0，再 MOV U21 %INPUTSTR，后面判断和显示都用 <$STR(U21)>。填的不是整数时 U21 还是 0，用 LARGE、SMALL 卡住最小和最大。%INPUTSTR 写在 #IF 或 #SAY 里不起作用。 |
| 物品图片 | `<ITEM:屠龙:10:10>` | 要改写 | `<ItemShow\|…>` | 排版标签的写法不一样，看手册第二十二章。 |
| 图片 | `<IMG:100:1:10:10>` | 要改写 | `<Img\|…>` | 同上。 |
| 绝对位置的字 | `<TEXT:字:10:20>` | 要改写 | `<Text\|x=10\|y=20\|text=字>` |  |
| 放物品的框 | `OPENITEMBOXEX` | 要改写 | `OPENITEMBOX @放好了 提示文字` | 只有一格。多格看手册「多格物品框」。 |
| 关闭按钮 | `<关闭/@exit>` | 能用 | 同左 | 一样。 |

## NPC 界面：NPC 功能页

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 买 | `<买/@buy>` | 能用 | 同左 | 卖 @sell，修理 @repair，一样。 |
| 特殊修理 | `<特修/@s_repair>` | 要改写 | `<特修/@SREPAIR>` | 去掉下划线。 |
| 存仓库 | `<存/@storage>` | 能用 | 同左 | 取和存在同一个窗口，不用 @getback。 |
| 合成药 | `<合成/@makedrug>` | 要改写 | `<合成/@CRAFT>` | 配方在 M2 里配。 |
| 升级武器 | `<升级/@upgradenow>` | 要改写 | `<升级/@REFINE>` | 取回来是 @REFINECOLLECT，不是 @getbackupgnow。 |
| 卖什么 | `[goods]` | 要改写 | `[TRADE]` | GOM 三列是 物品 数量 刷新时间，这里只写物品名，后面能再写一个数量。没有刷新时间，卖不完。 |
| 收什么 | `+5` | 要改写 | `[TYPES]` | 在 [TYPES] 下面写类型号，一行一个。 |
| 价格比例 | `%100` | 没有 | — | 不写在脚本里，在 M2 的 NPC 信息里填，100 是原价。 |

## NPC 界面：脚本文件放哪

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| NPC 脚本 | `Market_Def\店名-3.txt` | 要改写 | `Envir\NPCs\店名.txt` | 文件名自己起，不带地图号。在 M2 的 NPC 信息里填上脚本名。 |
| 全局触发 | `Market_Def\QFunction-0.txt` | 要改写 | `Envir\NPCs\00Default.txt` |  |
| 开服和机器人 | `Robot_def\RobotManage.txt` | 能用 | 同左 | 位置一样。 |
| 公用脚本 | `#INCLUDE a.txt @页` | 要改写 | `#INCLUDE [NPCs\公用\a.txt] @页` | 路径从 Envir 开始写，要带中括号。引整个文件用 #INSERT [NPCs\公用\a.txt]。 |
| 注释 | `; 分号开头` | 能用 | 同左 | 一样，但要单独占一行。写在命令后面会被当成参数，有的命令会报错。 |
| 变量定义文件 | `Defines\setup.ini` | 没有 | — | 直接在脚本里写数。 |

## 不做：英雄充值飞剑

| 干什么 | GOM 写法 | 照抄 | 这里写 | 不同的地方 |
|---|---|---|---|---|
| 英雄和合击 | `H. 开头的命令、[@HeroLogin]、RECALLHERO` | 不做 | — | 雄哥引擎不做合击。搬版本时把这些行删掉。 |
| 充值 | `充值触发、充值平台接口` | 不做 | — | 现在先不做。元宝用 GIVECREDIT 手动发，或者在引擎控制台里加。 |
| 飞剑 | `飞剑、御剑相关命令` | 不做 | — | 不在这份速查里。 |

## 怎么验的

`Tools/Regression` 里的「GOM 写法对照」和「GOM 触发对照」两个场景，照着 `Fixtures/GomReference.txt` 一条条跑：这里的写法结果不对就算不过。老写法照抄会怎样也一起跑，以后引擎认了哪条，场景照样过，会把那几条列出来，照着改表。只在 Linux 上用没有画面的客户端跑过，没有在真的 GOM 引擎上对过；GOM 那边的意思按老说明书和多年通用的写法。
