# 老 GOM 命令第三批：依次传送、临时传送点、收矿、沙城金库、绑定装备

（待并入总手册和 CHM）

## 依次传送

把几张地图加进来，人就一张一张走过去，每张停几秒，落点随机。

```text
[@巡游]
#ACT
BATCHDELAY 3
ADDBATCH D001
ADDBATCH D002
ADDBATCH 3
BATCHMOVE
```

- `BATCHDELAY` 是每张停几秒，1 到 3600。最多加 50 张。
- 死了、下线、有一张去不了（等级不够、组队要求不符），就到此为止。
- 还没走完又写一次 `BATCHMOVE`，按新的走。

## 临时传送点

`ADDMAPGATE 名字 地图 X Y 范围 到达地图 X Y 秒数`

```text
[@开门]
#ACT
ADDMAPGATE 密道 3 335 330 1 0 335 268 30
GETMAPGATE 密道 3 N1 N2 S1 N3 N4
LOCALMESSAGE "<$STR(N1)>,<$STR(N2)> 开了一条密道，30 秒后关" System

[@关门]
#ACT
DELMAPGATE 密道 3
```

- 坐标写 -1 就随机找一个地方。范围 0 是一格，1 是三乘三，最大 3。
- 秒数写 0 或不写，一直在，重启就没了。要重启后还在，用引擎的 `ADDMAPROUTE`。
- 同一张图上同名的再开一次，旧的先关掉。
- `GETMAPGATE` 依次取：入口 X、入口 Y、到达的地图、到达 X、到达 Y。没有这个传送点，坐标是 -1，地图是空的。
- 传送点本身没有图案，要提示玩家坐标，或者在旁边放个 NPC。

## 收矿石

纯度就是持久除以 1000。

```text
[@收黑铁]
#IF
CHECKMINE 黑铁矿 5 10
#ACT
TAKEMINE 黑铁矿 5 10
GIVEGOLD 20000
#ELSEACT
LOCALMESSAGE "要 5 块纯度 10 以上的黑铁矿" System
```

- 不写比较符就是“大于等于”，GOM 的 `?` 也是这个意思。还能写 `>` `<` `=`。
- `TAKEMINE` 先收纯度低的。不够数就一块不收，这一段后面的动作停下。

## 沙城金库

| 命令 | 意思 |
| --- | --- |
| `CHECKCASTLEGOLD ? 100000` | 金库里有没有 10 万（写在 `#IF` 下） |
| `TAKECASTLEGOLD 100000` | 从金库扣掉 10 万，不进谁的口袋。不够就一点不扣，后面的动作停下 |

自己站在哪座城的地方就算哪座城，都不在就算第一座。

`TAKECASTLEGOLD` 不看是谁在取。做成给人领钱的页，前面一定要先写 `ISCASTLEGUILD`（占城行会的人）或者 `ISCASTLEMASTER`（占城行会的会长），不然谁点谁领：

```text
[@领军费]
#IF
ISCASTLEMASTER
CHECKCASTLEGOLD ? 100000
#ACT
TAKECASTLEGOLD 100000
GIVEGOLD 100000
#ELSEACT
LOCALMESSAGE "城主才能领，金库里还要有 10 万" System
```

- 先收后给，`GIVEGOLD` 写在 `TAKECASTLEGOLD` 下面。攻城的时候金库锁着，收不到就停，不会白给。
- 有两座以上的城，改用 `TAKECONQUESTGOLD 城编号`。它自己会看是不是这座城的城主行会，钱进行会金库。

## 给绑定的装备

`GIVESTATEITEM 名字 扔 交易 存 修 卖 爆 丢弃消失 数量 新名字`：中间七个写 0 或 1，1 就是不让。

```text
[@领新手剑]
#ACT
GIVESTATEITEM 木剑 1 1 0 0 1 1 0 1 新手木剑
```

上面这把不能扔、不能交易、不能卖、死了不爆。新名字可以不写。背包放不下的[寄到邮箱](手册章节_背包满了寄邮箱.md)，后面的动作照走。

## 其他

| 写法 | 意思 |
| --- | --- |
| `GETITEMSTONECOUNT 1 * N1` | 1 号位置的装备镶了几颗宝石。`*` 换成宝石名就只数那种 |
| `GETSTONECOUNT * N1` | 全身一共几颗 |
| `CHECKITEMADDVALUE 武器 攻击上限 > 3` | 武器附加的攻击上限大于 3。`GETITEMADDVALUE 武器 攻击上限 U1`、`CHANGEITEMADDVALUE 武器 攻击上限 + 1` 一样，位置和属性写中文名。写数字不报错，但数字的意思和老 GOM 不一样，比如 1 号位置在这里是衣服 |
| `STARTPICKUP 5` | 开自动捡取 5 分钟，不写数字就一直开着。M2 里要先开自动捡取 |
| `STOPPICKUP` | 关掉 |
| `PICKUPITEMS X Y 范围 1 1` | 捡一次。后面两个数引擎不用，捡什么看 M2 的过滤设置 |
| `DELETEFILE ..\QuestDiary\数据.txt` | 删文件。只能删 QuestDiary 里的 txt |
| `[@ConfirmMasterRecall]` | 师徒传送前跑，里面写 `CONFIRMMOVE 1` 就传不成。没写这一页，照旧跑 `[@ConfirmDearRecall]` |
