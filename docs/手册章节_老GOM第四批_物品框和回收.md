# 老 GOM 命令第四批：自定义 OK 框、一键回收

（待并入总手册和 CHM）

## 自定义 OK 框

对话里写 `<ITEMBOX:编号:…>`，玩家点到这一页就弹出引擎自己的物品框，有几个编号就有几格。标签本身不会显示给玩家看。

```text
[@Main]
#SAY
请放入要升级的武器<ITEMBOX:0:2:117:20:10:76:76:5,6:254#只能放武器^251#提示>\
再放一件材料<ITEMBOX:1:2:117:96:10:76:76:*>\
<开始升级/@开始升级>

[@ItemIntoBox0]
#ACT
LOCALMESSAGE "放进了 <$BOXITEM[0].NAME>" System

[@ItemIntoBox1]
#IF
NOT EQUAL <$BOXITEM[1].NAME> 祝福油
#ACT
UNALLOWITEMINTOBOX
LOCALMESSAGE "这一格只收祝福油" System

[@开始升级]
#IF
CHECKBOXITEMCOUNT 0
CHECKBOXITEMCOUNT 1
EQUAL <$BOXITEM[1].NAME> 祝福油
#ACT
SETUPGRADEITEM 0
#ELSEACT
LOCALMESSAGE "东西没放齐，或者不是祝福油" System
BREAK
#IF
CHECKITEMADDVALUE -1 MaxDC < 5
CHECKGOLD >= 100000
#ACT
TAKEGOLD 100000
DELBOXITEM 1 1
CHANGEITEMADDVALUE -1 MaxDC + 1
UPDATEBOXITEM 0
RETURNBOXITEM 0
LOCALMESSAGE "升好了" System
#ELSEACT
LOCALMESSAGE "已经加到 5 点，或者金币不够 10 万" System
```

一定要写上限，像上面的 `CHECKITEMADDVALUE -1 MaxDC < 5`。不写的话，只要有祝福油就能一直加。

动手收之前，格子里是什么、有没有，要在当场再查一遍，像上面 `[@开始升级]` 那样。别在 `[@ItemIntoBox编号]` 里记“已经放好”：关框、换页、东西被卖掉丢掉，都不跑 `[@ItemOutBox编号]`。

- 编号从 0 到 5，最多六格。老 GOM 能到 17，写大了会报错，那一格不开。
- 标签第八项是能放的 StdMode，逗号隔开，写 `*` 或者不写就什么都能放。坐标、大小、颜色不用管，格子摆在引擎自己的窗口里。
- 两格以上要新版客户端。老客户端会提示不支持。
- 东西一直在背包里，格子只是记着是哪一件。所以 `TAKE`、`CHECKITEM` 也能找到它，和老 GOM 不一样。
- 换到没有 `<ITEMBOX>` 的一页，框就关了。只有 `#ACT`、没写字的页不关。
- 换到另一页，还有框的，格子里的东西跟着过去，按新一页的标签再查一遍，不能放的退回背包。

| 写法 | 做什么 |
|---|---|
| `[@ItemIntoBox0]`、`[@ItemOutBox0]` | 玩家往 0 号格子放、从里面取的时候跑，写在这个 NPC 的脚本里 |
| `UNALLOWITEMINTOBOX` | 写在 `[@ItemIntoBox编号]` 里，把刚放的退回去 |
| `CHECKBOXITEMCOUNT 0 [数量]` | 0 号格子里有没有东西，够不够数 |
| `CHECKBAITEMCOUNTEX 物品名 [数量]` | 背包里有没有，已经放进格子的不算 |
| `BAGITEMINTOBOX 物品名 0` | 替玩家放进去，不跑放入触发。格子占着、背包里没有就停下 |
| `RETURNBOXITEM 0` | 退回去 |
| `DELBOXITEM 0 [数量]` | 收走。不写数量是整件；不够就停下，一个不收 |
| `SETUPGRADEITEM 0` | 后面的位置 `-1` 指 0 号格子这件 |
| `UPDATEBOXITEM 0` | 把改过的样子发给客户端，`-1` 不再指它 |
| `CLEARLINKITEM` | `-1` 不再指它 |
| `<$BOXITEM[0].NAME>` | 格子里物品的名字，还有 `STDMODE` `DURA` `DURAMAX` `MAKEINDEX` `IDX` `SHAPE` `NEEDLEVEL` 等，和 `GETITEMFIELDVALUE` 一样 |

先收材料再加属性，要写在同一段里：收不到就停下，后面不会白加。

## 比大小、比文字

| 写法 | 成立的时候 |
|---|---|
| `EQUAL <$BOXITEM[1].NAME> 祝福油` | 两边一样。都是数字按数字比，不然按文字比 |
| `LARGE <$LEVEL> 40`、`SMALL N1 5` | 左边大、左边小。两边要都是数字 |
| `EQUAL <$STR(S1)>` | 后面不写，就是问它是不是空的 |

左边写变量（`U1`、`N1`、`S1`、`S$名字`）或 `<$…>`，前面能加 `NOT`。左边写死一段字的会报错。

## 一键回收

```text
[@回收]
#ACT
TAKEBAGITEM 炼狱|魔杖|银蛇 46 0 5000 0 0 N1 0 * *
LOCALMESSAGE "回收了 <$STR(N1)> 件，不收极品" System

[@按编号回收]
#ACT
TAKEBAGITEMEX 201|205|300-320 46 0 1000 0 0 N1
LOCALMESSAGE "回收了 <$STR(N1)> 件" System

[@按颜色回收]
#ACT
TAKEBAGITEMCOLOR 250|251 46 0 1000 0 0 N1
LOCALMESSAGE "回收了 <$STR(N1)> 件" System
```

给多少要比商店里买来的价钱低，商店有卖的东西也别给经验和元宝，不然买了就回收，能一直刷。按编号、按颜色收的时候，把范围里的东西都对一遍。

后面几项三条命令都一样，依次是：最多收几件、每件给的元宝、金币、泡点、经验、收结果的变量、聚灵珠（写 0）、标识、颜色。

- 标识写 `3|1`，只收 3 号标识是 1 的；写 `0`、`*` 或者不写，不管标识。
- 颜色写 `250|251` 或 `200-254`，只收名字是这些颜色的；前面加 `*`，不收极品；只写 `*`，不收极品，不管颜色。名字没改过颜色的算 255。颜色只看脚本改过的名字颜色，不看装备好坏：最高级的装备没改过颜色也算 255，所以**别按 255 回收**，神装会一起收走。
- 编号是老 GOM 的物品编号，对照表在 `Configs/GomIds.txt`。
- 放在格子里的、租来的、封印的、婚戒，不收。引擎的回收总开关、能收的种类、禁收名单照样管，在 `Configs/RecycleSystem.ini`。
- 奖励会超过上限，或者这会儿不能给经验，一件都不收，后面的动作也停下。
- 名单里有引擎没有的物品，报一次错，跳过它，别的照收。

原来就有的写法不变：`TAKEBAGITEM` 写到第八项，或者第九项只写一个数字（0 到 3 的规则）。第九项写成变量时看变量里的内容：是数字就按引擎原来的规则，`3|1`、`*` 这种才当老 GOM 的标识；`TAKEBAGITEMEX` 第一项写名字。
