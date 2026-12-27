# 老 GOM 命令第三批：走路跑步、武器升级和诅咒触发、关联物品

（待并入总手册和 CHM）

## 走路、跑步触发

写在 `00Default.txt` 里（老版本的 QFunction 一样认）。

```text
[@Walk]
#IF
CHECK [78] 1
#ACT
SET [78] 0
LOCALMESSAGE "你动了，挖宝中断" System

[@Run]
#IF
CHECK [78] 1
#ACT
SET [78] 0
LOCALMESSAGE "你跑动了，挖宝中断" System
```

- 走一步跑 `[@Walk]`，跑一步跑 `[@Run]`，骑马跑算 `[@Run]`。被挡住没走成的不算。
- 一个人一秒最多触发 4 次。走路人人都在走，这两页里只写判断和标记，别写读文件、刷怪这样的重活。
- 两页各写各的，别用 `GOTO` 从一页跳到另一页，跳过去的那页会跑两遍。
- 这两页里别给东西、别加经验：走一步给一次，来回走就能刷。
- 不写这两页，引擎不多做事。

## 武器升级触发

| 页面 | 什么时候跑 |
|---|---|
| `[@WeaponRefineSuccess]` | 验货成功，属性已经加上 |
| `[@WeaponRefineFail]` | 验货失败，武器还在 |
| `[@WeaponRefineBroke]` | 验货失败，武器碎了 |
| `[@GetBackupgWeapon]` | 从 NPC 那里取回升级的武器 |

页面里能用 `<$CURRTEMNAME>`（数据库名）、`<$G_CURRTEMNAME>`（显示的名字）、`<$CURITEMMAKEINDEX>`（唯一编号）、`<$CURRTEMSTDMODE>`。

```text
[@WeaponRefineSuccess]
#ACT
GLOBALMESSAGE "<$USERNAME> 的 <$CURRTEMNAME> 升级成功" System

[@WeaponRefineBroke]
#ACT
LOCALMESSAGE "<$CURRTEMNAME> 碎了，下次多放点材料" System
```

- `[@WeaponRefineBroke]` 和 `[@WeaponRefineFail]` 里别给钱、给材料。升级可以不放材料，拿最便宜的武器去碎，一次只花一千多金币，给多了就能刷。
- `[@GetBackupgWeapon]` 在取回的时候就跑，不管升没升成，过期退回来也跑，所以只放提示，别在这里加属性。

失败碎不碎，看 `Configs/RefineSystem.ini` 的 `FailureBreakWeapon`，默认不碎。

## 武器诅咒之前

杀了白名的人，武器有机会被诅咒，幸运减 1。诅咒之前先跑 `[@BeginWeaponUnlock]`，写 `STOPWEAPONUNLOCK 1` 这次就不诅咒。

```text
[@BeginWeaponUnlock]
#IF
CHECKLEVELEX > 45
#ACT
STOPWEAPONUNLOCK 1
LOCALMESSAGE "你的武器有灵气护着，没被诅咒" System
```

- 喝祝福油失败的诅咒不走这一页，和老 GOM 一样。
- 诅咒的机会在 `Configs/PKRules.ini` 的 `WeaponCurseRate`。

## 关联物品

关联一件物品之后，后面命令的位置写 `-1`，指的就是这一件。

```text
[@买剑]
#IF
CHECKGOLD > 50000
HASBAGSPACE >= 1
#ACT
TAKEGOLD 50000
GIVE 乌木剑 1
LINKGIVEITEM
CHANGEITEMADDVALUE -1 MaxDC + 2
SENDUPGRADEITEM

[@WeaponRefineSuccess]
#IF
RANDOM 10
#ACT
LINKGIVEITEM
CHANGEITEMADDVALUE -1 MaxDC + 1
SENDUPGRADEITEM
LOCALMESSAGE "运气好，多加了一点攻击" System
```

先扣钱、再给东西，扣不到就停。加属性的写在 `[@WeaponRefineSuccess]` 里，升成了才有。

| 命令 | 做什么 |
|---|---|
| `LINKGIVEITEM` | 关联刚用 `GIVE` 给的那件；一次给了几件，是最后一件；背包放不下寄到邮箱的也算。写在武器升级成功、取回武器的触发里，就是那件武器 |
| `LINKBAGITEM 唯一编号`、`LINKITEMBYMAKEINDEX 唯一编号` | 关联背包里的一件，穿在身上的不算 |
| `DELLINKITEM [数量]` | 删掉关联的那件。不写数量或写 0 是整件，叠着的物品可以只删几个 |
| `SENDUPGRADEITEM`、`UPDATEBOXITEM -1` | 把改过的样子发给客户端，改完要写 |
| `CHECKMAKEINDEXBYBODY 唯一编号` | 这个编号的装备正穿在身上才算对 |

- 唯一编号从这些地方来：`<$USEITEM0>`（身上衣服）、`<$USEITEM1>`（武器），位置和老 GOM 一样；触发里的 `<$CURITEMMAKEINDEX>`；双击物品的 `<$USEITEMMAKEINDEX>`。
- 没关联时，`-1` 还是物品框里那件。
- 关联只管这一次点击或者这一次触发，`GOTO` 过去还在；玩家再点一次、或者过了 `DELAYGOTO`，就要重新关联。这样不会改错东西。
- 编号不对、东西已经不在背包里，报错并停下，后面的命令不跑。
- 租来的、封印的物品和婚戒，`DELLINKITEM` 不删。
- 双击用的脚本物品，用完引擎自己会扣一个，脚本里不要再用 `DELLINKITEM` 删它。

```text
[@看武器]
#IF
CHECKMAKEINDEXBYBODY <$USEITEM1>
#ACT
LOCALMESSAGE "手上拿着武器，编号 <$USEITEM1>" System
#ELSEACT
LOCALMESSAGE "手上没有武器" System
```
