# 老 GOM 命令第三批：技能、骑马、自动加减元宝、按名字收东西

（待并入总手册和 CHM）

## 技能

| 命令 | 意思 |
| --- | --- |
| `CONVERTSKILL 雷电术 冰咆哮` | 把雷电术换成冰咆哮，等级、熟练度、快捷键都带过去。没学过雷电术、或者已经会冰咆哮，就不做事 |
| `CONVERTSKILL 雷电术 冰咆哮 0` | 换过来从 0 级开始，快捷键还是原来的 |
| `GETSKILLKEY 烈火剑法 N1` | 取快捷键：49 到 56 是 F1 到 F8，69 到 76 是 Ctrl+F1 到 Ctrl+F8，0 是没设 |
| `SETSKILLKEY 烈火剑法 76` | 设快捷键，写 0 是取消。这个键原来给了别的技能，那个技能的键就没了 |

技能名写中文名或引擎里的英文名都行。

## 骑马

| 写法 | 意思 |
| --- | --- |
| `CHECKONHORSE` | 是不是骑着马（写在 `#IF` 下） |
| `HORSERIDING 0` / `HORSERIDING 1` | 上马 / 下马。没有坐骑、没有马鞍、地图不让骑，就上不去 |
| `[@OnHorse]` `[@OffHorse]` | 上马、下马时跑的页面，写在 `00Default.txt` 里 |
| `HORSERIDINGBAN` | 写在 `[@OnHorse]` 里，不让骑，马上下来 |

没写 `[@OffHorse]` 时和以前一样：上马下马都跑 `[@OnHorse]`，用 `<$MOUNTED>` 分（1 是上马，0 是下马）。

```text
[@OnHorse]
#IF
CHECKMAPNAME 3
#ACT
HORSERIDINGBAN
LOCALMESSAGE "这张地图不能骑马" System

[@OffHorse]
#ACT
LOCALMESSAGE "下马了" System
```

## 自动加减元宝

先用 `PARAM1` 写每次多少、`PARAM2` 写几秒一次，再开始：

```text
[@开始泡点]
#ACT
PARAM1 1
PARAM2 10
AUTOADDGAMEGOLD START
LOCALMESSAGE "每 10 秒加 1 个元宝" System

[@不泡了]
#ACT
AUTOADDGAMEGOLD STOP
```

- `AUTOSUBGAMEGOLD START` 是自动扣。剩下的不够扣一次，就一点不扣，自己停下。
- 换地图不会停，下线就停。只想在某张地图里给，就在进出地图的触发页里开和停。
- 加和扣各算各的，重新 `START` 就换成新的数。

## 按名字找东西、收东西

`CHECKITEM` 和 `TAKE` 后面可以多写两个 0 或 1：第一个是“名字里有这几个字就算”，第二个是“按改过的名字找”。

```text
[@收玄铁]
#IF
CHECKITEM 玄铁 3 1 0
#ACT
TAKE 玄铁 3 1 0
GIVEGOLD 5000
#ELSEACT
LOCALMESSAGE "名字里带“玄铁”的东西不到 3 件" System
```

- 只找背包，不找身上。
- 不够数就一件不收，这一段后面的动作停下。租来的、封印的、婚戒不收。
- 模糊找的时候名字写长一点，写一个字容易把别的东西也收走。

## 其他

| 命令 | 意思 |
| --- | --- |
| `CHANGEITEMDURA 1 - 1000` | 改身上装备的持久，位置和 GOM 一样，`+` `-` `=` 都行。持久 1000 是显示的 1 点 |
| `CHANGEITEMDURA 1 - 1000 0 1` | 最后写 1，改的是最大持久 |
| `DAYTIME SUNSET` | 现在是不是傍晚。`SUNRAISE` 清晨、`DAY` 白天、`NIGHT` 晚上 |
| `PRINTUSETIME 1` … `PRINTUSETIME 2` | 夹在中间的脚本跑了多久，写进服务端日志 |
| `PRINTUSETIME 3` … `PRINTUSETIME 4 N1` | 同上，再把微秒数放进变量 |
| `LOCKRECALCABILITY 1` / `2` | GOM 用来防卡的。引擎用不着，写了不报错，也不做事 |
