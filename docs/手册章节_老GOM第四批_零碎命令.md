# 老 GOM 命令第四批：脱装备、拦穿戴、背包格子和零碎判断

（待并入总手册和 CHM）

## 穿脱装备之前和之后

写在 `00Default.txt` 里。

| 页面 | 什么时候跑 |
|---|---|
| `[@BeginTakeOn]` | 穿之前。里面写 `STOPTAKEON 1` 就不让穿 |
| `[@BeginTakeOff]` | 脱之前，换装备时被换下来的那件也算。里面写 `STOPTAKEOFF 1` 就不让脱 |
| `[@TakeOnEx]`、`[@TakeOffEx]` | 穿好、脱好以后，不管哪个位置 |

页面里能用 `<$CURRTAKETEMPOS>`（位置，编号和老 GOM 一样，1 是武器）、`<$CURRTEMNAME>`（物品名）、`<$CURRTEMMAKEINDEX>`（唯一编号）。

```text
[@BeginTakeOff]
#IF
CHECK [80] 1
CHECKCALC <$CURRTAKETEMPOS> = 1
#ACT
STOPTAKEOFF 1
LOCALMESSAGE "正在比武，武器不能脱" System
```

别在 `[@TakeOnEx]` 里给东西、加经验，脱了再穿就能一直领。穿一件加一点属性的，用套装或者 BUFF。

## 人物命令

| 写法 | 做什么 |
|---|---|
| `AUTOTAKEOFFITEM 1` | 把 1 号位置（武器）脱到背包。背包满了、被诅咒、触发里不让脱，就停下，后面不跑；本来没穿不算错 |
| `ADDSKILL 雷电术 [级]` | 学会技能，级数 0 到 3，不写是 0。已经会的不动 |
| `CHANGEBAGCOUNT + 1` | 加背包格子，下线还在。引擎一次加 4 格，第一次加 8 格，最多 86 格；到顶了会停下。`=` 是加到多少，不能减 |
| `SETSTORAGEOPEN 2 1` | 给当前账号永久开启仓库第二页 |
| `SETSTORAGEOPEN 3 1` | 给当前账号永久开启第三页，须先永久开启第二页。支持第三页的客户端会显示新页签 |
| `CLEARPASSWORD` | 清掉仓库密码 |
| `ADDGUILDMEMBER 行会 人名` | 把在线的人加进行会。不在线、有行会了、行会满了就停下 |
| `HIGHLEVELKILLMONFIXEXP 720` | 720 秒内，等级比怪高也拿满经验。写 0 或者 1（`OFF`、`ON`）是引擎原来的关和开。后面老 GOM 的“保存”引擎没有，下线就没了 |
| `GETUPGRADECOUNT 1 N1` | 武器升了几星，放进 N1。位置写 `all` 是全身加起来，`-1` 是物品框里那件 |
| `MOV S1` | 只写变量，不写值，就是清空 |
| `REFRESHBAG`、`LOADFILETOMEMORY 文件 0` | 收下不报错。引擎背包有变化当场就发，文本文件本来就在内存里读 |

`CHANGEBAGCOUNT` 和 `SETSTORAGEOPEN` 写在 NPC 的页里或者双击物品的页里。写在 `[@BeginTakeOn]`、`[@BeginTakeOff]` 这类“之前”的页里会报错停下。

加背包格子要先查有没有到顶，再扣钱，不然到顶了钱白扣：

```text
[@开格子]
#IF
CHECKCALC <$BAGMAXCOUNT> >= 86
#ACT
LOCALMESSAGE "背包已经最大了" System
BREAK
#IF
CHECKGOLD >= 1000000
#ACT
TAKEGOLD 1000000
CHANGEBAGCOUNT + 1
LOCALMESSAGE "现在有 <$BAGMAXCOUNT> 格" System
#ELSEACT
LOCALMESSAGE "要 100 万金币" System
```

## 判断

| 写法 | 成立的时候 |
|---|---|
| `GENDER man`、`GENDER woman` | 男、女 |
| `CHECKHUM 3 300` | 3 号地图上有 300 人或者更多 |
| `CHECKDURAEVA 黑铁矿石 10` | 背包里这种矿的平均纯度有 10。一块没有就不成立 |
| `CHECKMAGIC 雷电术` | 会这个技能 |
| `CHECKTRANPOINT 雷电术 > 100` | 这个技能这一级已经练了多少点 |
| `LASTKILLBYHUM` | 最近一次是死在玩家手里。宝宝杀的不算。配 `[@PlayDie]` 用，凶手名字是 `<$LASTKILLER>` |
