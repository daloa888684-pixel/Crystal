# 老 GOM 命令第三批：攻击、挨打触发和当前对象

（待并入总手册和 CHM）

## 触发页面

写在 `00Default.txt` 里。打中了、对方真的掉了血才触发，没打中不触发。

| 页面 | 什么时候跑 | 在谁身上跑 |
| --- | --- | --- |
| `[@Attack]` | 普通攻击、剑法打中 | 打人的玩家 |
| `[@MagicAttack]` | 魔法打中 | 打人的玩家 |
| `[@Struck]` | 被普通攻击、剑法打中 | 挨打的玩家 |
| `[@MagicStruck]` | 被魔法打中 | 挨打的玩家 |
| `[@SlaveAttack]` `[@SlaveMagicAttack]` | 自己的宝宝打中 | 宝宝的主人 |
| `[@SlaveStruck]` `[@SlaveMagicStruck]` | 自己的宝宝挨打 | 宝宝的主人 |
| `[@SlaveLevel]` | 自己的宝宝升级 | 宝宝的主人 |
| `[@Magic技能号]` | 放这个技能**之前** | 放技能的玩家 |

- 算物理还是算魔法，看这一下按哪种防御算：按魔防算的走 Magic 开头的页面。
- 群攻打中几个就跑几次。每个人一秒最多跑 20 次，多出来的不跑。想改去 `Configs\CombatTrigger.ini` 的 `每人每秒最多`，写 1 到 200，改完重启。
- 页面里自己造成的伤害当场不会再触发，不会一直套下去。
- 这些页面跑得很勤，里面别写读文件、刷怪、全服公告。
- 引擎原来的 `[@_Attack]` 还在：它是一挥刀就跑，打没打中都跑，默认关着。

`[@Magic技能号]` 里写 `MAGICDISABLED`，这个技能就放不出去，不扣魔法。技能号是 GOM 的编号，引擎不认识的编号在 `Configs\GomIds.txt` 里对照。

```text
[@Magic33]
#IF
CHECKMAPNAME 3
#ACT
MAGICDISABLED
LOCALMESSAGE "这张地图不能用冰咆哮" System
```

## 当前对象

触发页面里，“当前对象”就是对方。

| 写法 | 意思 |
| --- | --- |
| `<$CURRRTARGETNAME>` | 对方的名字，怪物也行 |
| `<$CURRRUSEMAGICID>` | 这一下用的技能号，普通攻击是 0 |
| `<$CURRRSLAVENAME>` | 宝宝那几页里，宝宝的名字 |
| `<$C.变量名>` | 对方身上的变量，比如 `<$C.USERNAME>` `<$C.HP>` `<$C.LEVEL>` `<$C.PKPOINT>`。对方是怪物时，只有名字、等级、血量、地图、坐标有内容 |
| `<$CSTR(S1)>` | 对方的 S1 变量。U、T、N 这些都行 |
| `MOV <$CSTR(U1)> 10` | 改对方的变量，`INC`、`DEC` 也行。对方是怪物就不做事 |
| `CHECKCURRTARGETRACE = 0` | 对方是人（0）、英雄（1）还是怪物（2） |
| `CHECKHITMONNAME 白野猪` | 正在打的是不是白野猪 |
| `SETCURRTARGET 人物名` | 不在触发页面里时，指定一个在线的人当“当前对象”。不写名字、找不到人就是清空 |

`[@KillPlay]`、`[@PlayDie]`、`[@_AttackDamage]`、`[@_StruckDamage]`、`[@MagTagFunc技能号]`、`[@MagTagFuncEx技能号]` 里也能用这些写法。

```text
[@Attack]
#IF
CHECKCURRTARGETRACE = 0
#ACT
LOCALMESSAGE "你打中了 <$C.USERNAME>，他还剩 <$C.HP> 点血" System
BREAK
#IF
CHECKHITMONNAME 白野猪
RANDOM 10
#ACT
M.HUMANHP - 100
LOCALMESSAGE "暴击，多打 100 点" System
```

## 切割

`M.DELMONHP 值 方式 嘲讽 目标 基数 数字 模式`：直接扣当前对象的血，不看防御。后面的都可以不写，不写就是 0。

| 参数 | 写什么 |
| --- | --- |
| 方式 | 0 = 现在血量的百分之几，1 = 就扣这么多，2 = 最大血量的百分之几，3 = 最大血量的千分之几，4 = 最大血量的万分之几 |
| 嘲讽 | 1 = 只切被嘲讽着的怪 |
| 目标 | 0 = 都切，1 = 只切人，2 = 只切英雄，3 = 只切怪物 |
| 基数 | 方式 0 和 2 用。写 1000 就是千分之几，不写或不到 100 按 100 |
| 数字 | 1 = 飘出扣血数字 |
| 模式 | 1 = 把人切死不算你杀的，没有 PK 值 |

`DELMONHPEX 值 方式 嘲讽 0 X Y 范围 目标 基数 数字` 切一圈，范围最大 20。第四个写 1 就以当前对象为中心，不看 X、Y。

- 切死的怪照常给经验、爆东西，算在你头上。
- 打不了的不切：安全区里的人、同组的人、别人的攻击模式不让打的。
- 设过伤害上限的怪，切割也受上限管。

```text
[@Attack]
#IF
RANDOM 20
#ACT
M.DELMONHP 5 2 0 3 0 1
```

## 怪物标识

每只怪有 0 到 9 号十个标识，值是 0 到 255。怪死了、服务器重启就没了。

| 命令 | 意思 |
| --- | --- |
| `M.SETMONADDBYTE 1 100 60` | 给正在打的怪标 1 号 = 100，60 秒后没有。不写秒数一直有 |
| `M.GETMONADDBYTE 1 N1` | 取出来放进 N1，没标过是 0 |
| `M.CHECKMONADDBYTE 1 = 100` | 判断 |
| `SETRANGEMONADDBYTE 地图 X Y 范围 怪物名 1 100 60` | 给一圈怪标上，怪物名写 `*` 是全部 |

## 杀怪

| 写法 | 意思 |
| --- | --- |
| `<$KILLMONNAMEEX>` `<$KILLMONXEX>` `<$KILLMONYEX>` | 刚杀的怪的名字和坐标，宝宝杀的也算。引擎的 `<$KILLMONNAME>` 本来就包括宝宝 |
| `CHECKKILLSLAVE` | 写在 `[@_KillMob]` 里：这只是宝宝打死的 |

另外，`MOV <$STR(S1)> 值`、`INC <$STR(U1)> 5` 这种带壳的写法也认了，和 `MOV S1 值` 一样。
