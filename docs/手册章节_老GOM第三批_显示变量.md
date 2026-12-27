# 老 GOM 命令第三批：显示变量和取内容的命令

（待并入总手册和 CHM）

下面这些写在对话文字和命令里都行。没有列出来的，引擎原来就支持的照旧。

## 人物

| 写法 | 显示什么 |
| --- | --- |
| `<$USERALLNAME>` | 名字 |
| `<$DEARNAME>` `<$STNAME>` | 配偶、师徒的名字，没有就是空的 |
| `<$HIT>` `<$SPD>` `<$HITSPD>` | 准确、敏捷、攻击速度 |
| `<$REBORN>` | 转生次数 |
| `<$DIR>` | 脸朝哪边，0 是上，顺时针数到 7 |
| `<$BAGCOUNT>` `<$BAGMAXCOUNT>` | 背包里有几件、一共几格 |
| `<$TEAM0>` `<$TEAM1>` … | 队伍里第几个人的名字，0 是队长。没有这个人就是空的 |
| `<$REVIVALTIME>` `<$REVIVALTIMEEX>` | 复活戒指的间隔（300 秒）、还要等几秒 |
| `<$RECALLREMAININGTIME>` | `TIMERECALL` 还剩几秒拉回来 |
| `<$SUCKDAMAGE>` | 加在“吸伤”上的属性点 |

## 地图、时间、人数

| 写法 | 显示什么 |
| --- | --- |
| `<$MAPTITLE>` `<$MAPNAME>` | 地图的中文名 |
| `<$MAPWIDTH>` `<$MAPHEIGHT>` | 地图多宽、多高 |
| `<$X>` `<$Y>` | 自己的坐标 |
| `<$HOUR>` `<$SECOND>` | 现在几点、几秒（分钟用原来的 `<$MINUTE>`） |
| `<$TIME>` `<$DATETIME>` | `20:15:30`、`2026-12-27 20:15:30` |
| `<$TIMEUNIXS>` `<$TIMEUNIX>` `<$TIMEUNIX9>` | 时间戳：秒、毫秒、毫秒的后 9 位 |
| `<$STATSERVERTIME>` | 开服时间 |
| `<$REALLYCOUNT>` | 在线人数。引擎没有假人和离线挂机，`<$DUMMYCOUNT>` `<$OFFLINECOUNT>` 一直是 0 |

## 装备和物品

| 写法 | 显示什么 |
| --- | --- |
| `<$G_DRESS>` `<$G_WEAPON>` `<$G_HELMET>` `<$G_NECKLACE>` `<$G_ARMRING_L>` `<$G_RING_L>` … | 身上装备改过的名字，没穿就是空的 |
| `<$HORSE>` `<$SHIELD>` `<$HAT>` `<$DRUM>` | 坐骑、盾牌、斗笠、军鼓的名字。后三个要在“装备栏扩展”里开了同名的位置才有 |
| `<$USEITEM0>` 到 `<$USEITEM16>` | 这个位置那件装备的唯一编号，没穿是 0 |
| `<$UPGRADECOUNT>` | 全身一共多少星 |
| `<$UPGRADECOUNT1>` 到 `<$UPGRADECOUNT10>` | 这个位置那件多少星，位置和 GOM 一样 |
| `<$UPGRADECOUNT11>` 到 `<$UPGRADECOUNT20>` | 另一套编号：武器、盔甲、头盔、项链、左镯、右镯、左戒、右戒、腰带、靴子 |

**只在触发页面里有内容的：**

| 写法 | 在哪些页面 |
| --- | --- |
| `<$G_CURRTEMNAME>` `<$CURRTEMSTDMODE>` `<$CURRTEMSHAPE>` `<$CURRTEMLOOKS>` `<$CURRTEMDURAMAX>` `<$CURRTEMINDEX>` | 穿脱、捡、扔这些物品触发 |
| `<$CURRTAKETEMPOS>` | 穿脱触发：几号位置 |
| `<$USEITEMNAME>` `<$USEITEMMAKEINDEX>` | 双击物品跑的 `[@_UseItem(编号)]` |
| `<$GETEXP>` | `[@GetExp]`：这次得多少经验 |
| `<$KILLMONDBNAME>` `<$KILLMONNAME_MAXHP>` `<$MONKILLER>` | 杀怪触发：怪物名、它的血上限、谁杀的 |

`<$CONST(N0)>` 就是 `N0` 这两个字，不会当变量读。

## 命令

| 命令 | 说明 |
| --- | --- |
| `CHECKSCRIPTPARAM 20,麻痹戒指` | 点进来的按钮带的参数是不是这一组 |
| `EQUAL <$STR(S1)>` | 后面什么都不写，就是问它是不是空的 |
| `SETRANDOMNO` / `CHECKRANDOMNO` | 验证码，见下面 |
| `GETUSERNAME S10` | 自己的名字。GOM 只写编号 `10` 也行 |
| `GETOPPOSITEHUMNAME S1` | 面对面站着的那个人，没有就是空的 |
| `GETUSERITEMNAME 1 10` | 1 号位置的装备名放进 S10 |
| `GETITEMNAMEBYMAKEINDEX 唯一编号 S2 1` | 按唯一编号取名字，最后写 1 是改过的名字 |
| `GETITEMFIELDVALUE 1 Dura N1` | 取身上装备的内容。位置写 -1 就是放装备窗口里那件 |
| `GETDBMONSTERFIELDVALUE 白野猪 Appr N1` | 取怪物资料，GOM 的字段名 `Appr Race Lvl HP DC DCMAX Undead CoolEye Walk_Spd` 都认 |
| `GETRANDOMLINETEXT 文件 S0` | 从文件里随机取一行，空行和 `;` 开头的不算。不写变量就放进 S0；最后加个数字就取第几行 |
| `INCFILTLIST 0,1,2,3 N1 文件` | 文件里一行装备名、一行数字。身上这几个位置穿了哪件，就把它的数字加进 N1。也能写 `INCFILELIST` |
| `SETSTRINGBLANK S1 20 1` | 不够 20 个字宽就补空格，0 补前面，1 补后面，汉字算两个 |
| `CLEARDELAYGOTO 0` | 清掉还没跳的 `DELAYGOTO`。引擎不分组，写了组号会报错 |

`GETITEMFIELDVALUE` 的字段：`Name Name_G MakeIndex Dura DuraMax UpgradeCount Idx StdMode Shape Weight AniCount Looks Price Need NeedLevel AC AC2 MAC MAC2 DC DC2 MC MC2 SC SC2 HP MP`。

### 按钮带参数

```text
[@Main]
#SAY
<麻痹戒指/@买(20,麻痹戒指)>
<护身戒指/@买(20,护身戒指)>

[@买]
#OR
CHECKSCRIPTPARAM 20,麻痹戒指
CHECKSCRIPTPARAM 20,护身戒指
#ACT
LOCALMESSAGE "你要买 <$SCRIPTPARAM2>，价钱 <$SCRIPTPARAM1>" System
#ELSEACT
LOCALMESSAGE "没有这样东西" System
```

**带括号的按钮，一个占一行，同一行不要再写别的。** 两个写在一行，玩家一点开这个 NPC，客户端就会卡死；同一行前面有半角括号，比如 `价格(金币) <买/@买(1)>`，按钮会变成点不动的字。想放在一行，就改用逗号：`<麻痹戒指/@买,20,麻痹戒指> <护身戒指/@买,20,护身戒指>`，目标页照旧取。

按钮里的参数只能写死，`<买/@买(<$STR(U1)>)>` 这样写变量不行。

### 验证码

```text
[@Main]
#ACT
SETRANDOMNO
#SAY
请输入 <$RANDOMNO>：<点这里输入/@@CheckNo>

[@@CheckNo]
#IF
CHECKRANDOMNO
#ACT
LOCALMESSAGE "对了" System
#ELSEACT
LOCALMESSAGE "不对，重新来" System
```

一个数只能猜一次，对不对都作废，要再出一个。掉线也作废。同一页里写几段 `CHECKRANDOMNO`，答案都一样。
