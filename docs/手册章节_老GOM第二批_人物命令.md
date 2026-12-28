# 老 GOM 命令第二批：骰子、放装备窗口、一键特修、改伤害、属性点

（待并入总手册和 CHM）

## 骰子

`PLAYDICE 个数 @页面`：掷 1 到 10 个骰子，动画放完跳到这一页。

- 普通对话只写动作、不写 `#SAY` 时，客户端先收起旧对话，再播放骰子动画。
- 放入或取回物品、执行触发页时，有文字就先显示文字，再播放骰子。没有文字也会掷，动画放完回到本次脚本指定的结果页。
- 点数在 `D0` 到 `D9`，总点数是 `<$ROLLRESULT>`。
- `PLAYDICE` 前面写好了 `D0`（`MOV`、`MOVR` 这些），就演你写的点数；没写，由引擎掷 1 到 6。写一次只管一次，下次要重新写。
- 客户端一次只能演一个骰子。掷几个时演第一个，每个的点数写在聊天栏。
- 结果页玩家自己点不开，真的掷了才能进一次。前面的动作没做成、骰子没掷，也进不去。
- 押金要在 `PLAYDICE` **前面**收，不要放在输了的那一支里收，玩家可以关掉窗口不看结果。

```text
[@掷骰子]
#IF
CHECKGOLD >= 1000
#ACT
TAKEGOLD 1000
PLAYDICE 1 @骰子结果
#ELSEACT
LOCALMESSAGE "金币不够" System

[@骰子结果]
#IF
CHECKCALC <$ROLLRESULT> > 3
#ACT
GIVEGOLD 1900
LOCALMESSAGE "掷了 <$ROLLRESULT> 点，你赢了" System
#ELSEACT
LOCALMESSAGE "掷了 <$ROLLRESULT> 点，下次再来" System
```

## 放装备窗口

| 命令 | 意思 |
| --- | --- |
| `OPENUPGRADEDLG 请放入要升级的装备` | 打开窗口。玩家放进东西就跑 `[@UPGRADEDLGITEM]` 这一页 |
| `RECLAIMITEM` | 把窗口里的东西退回去 |
| `TAKEDLGITEM` | 收走窗口里的东西。没收到（窗口是空的，或者婚戒这种不能收的），这一段后面的动作停下 |
| `<$DLGITEM.NAME>` `<$DLGITEM.STDMODE>` `<$DLGITEM.DURA>` `<$DLGITEM.DURAMAX>` | 窗口里那件的名字、GOM 物品类型号、持久、最大持久 |

东西一直在玩家背包里，窗口只是选中它，关掉窗口不会丢。放一次就会跑一次页面，收钱、给属性以前要先查够不够。

先看清楚是什么，再收，再给：

```text
[@UPGRADEDLGITEM]
#IF
CHKSTR <$DLGITEM.NAME> = 屠龙
CHECKGOLD >= 100000
#ACT
TAKEDLGITEM
TAKEGOLD 100000
GIVEITEM 开天 1
#ELSEACT
RECLAIMITEM
LOCALMESSAGE "要放屠龙，还要 10 万金币" System
```

## 一键特修

| 命令 | 写在哪 | 意思 |
| --- | --- | --- |
| `REPAIRALL` | `#IF` 下 | 特修身上全部装备，**扣钱**，价钱和 NPC 特修一样 |
| `ACTREPAIRALL` | `#ACT` 下 | 特修身上全部装备，不扣钱 |

- `REPAIRALL` 钱不够、或者坏的那几件都不能特修，就不成立，一分钱不扣。没有坏的算成立，也不扣钱。
- `REPAIRALL` 判断的时候就会扣钱，所以**写在最后一条判断**，不然后面的条件不满足，钱已经花了。前面加 `NOT` 也一样会扣钱修好。
- 不能修理、不能特修的装备跳过。
- 在归城堡管的 NPC 那里修，价钱里带城堡税，税进金库。金库或当天入账到了上限（`Configs/CastleFinance.ini`），多出来的税不收，玩家也少付这一份，和商店买东西一样。

```text
[@全部特修]
#IF
REPAIRALL
#ACT
LOCALMESSAGE "身上的装备都修好了" System
#ELSEACT
LOCALMESSAGE "没有修，看看上面的提示" System
```

## 改伤害

`CHANGEDAMAGEVALUE 类型 符号 数`，只能写在系统脚本的 `[@_AttackDamage]`（自己打别人）和 `[@_StruckDamage]`（自己挨打）里，写在别的页面会报错，后面的动作停下。

| 写法 | 意思 |
| --- | --- |
| `CHANGEDAMAGEVALUE 0 + 50` | 多 50 点。`-` 是少，`=` 是改成 |
| `CHANGEDAMAGEVALUE 1 + 20` | 多 20%。`-` 是少 20%，`=` 是改成原来的 20% |
| `<$DAMAGEVALUE>` | 这一下现在的伤害 |

GOM 的 `[@AttackDamage]`、`[@StruckDamage]` 对应这里带下划线的两页，“GOM 版本导入”会自动改名。

## 属性点

| 命令 | 意思 |
| --- | --- |
| `BONUSPOINT + 5` | 给 5 个属性点。`-` 是收回，不够就一点不收，这一段后面的动作停下。`=` 是改成 |
| `CHECKBONUSPOINT > 0` | 还有没有没用掉的点（写在 `#IF` 下） |
| `USEBONUSPOINT 1 + 5` | 用掉 5 点加到 1 号属性。`-` 是退回，点数也退 |
| `RESTBONUSPOINT` | 加过的全部退掉，点数退回来 |
| `<$BONUSPOINT>`、`<$BONUSPOINT1>` 到 `<$BONUSPOINT14>` | 没用掉的点；每一项已经加了多少 |

属性的编号：1 攻击、2 魔法、3 道术、4 防御、5 魔防、6 生命、7 魔法值、8 准确、9 躲避、10 防御下限、11 防御上限、12 魔御下限、13 魔御上限、14 吸收伤害（百分比）。1 点就是 1 点属性。每项最多 100 万，第 14 项最多 90。

先扣点再加属性。点不够就一点也不加，这一段后面的动作也停下。点数和属性都跟着人物存，不改存档格式。

```text
[@加点]
#SAY
还有 <$BONUSPOINT> 点
<攻击 <$BONUSPOINT1>/@加攻击>
<生命 <$BONUSPOINT6>/@加生命>
<全部重来/@重置>

[@加攻击]
#ACT
USEBONUSPOINT 1 + 1
GOTO @加点

[@加生命]
#ACT
USEBONUSPOINT 6 + 1
GOTO @加点

[@重置]
#ACT
RESTBONUSPOINT
GOTO @加点
```

很多老版本拿 `USEBONUSPOINT` 当“永久加属性”用，从来不给点数。那种版本把 `Configs\BonusPoint.ini` 里的 `扣点=1` 改成 `扣点=0`，重启服务端，就不管点数直接加。
