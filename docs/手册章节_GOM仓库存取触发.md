# GOM 仓库存取物品触发

将 `[@SaveStorageItem]`、`[@TakeStorageItem]` 写入 `Envir/NPCs/00Default.txt`，也可以在页面名中加下划线。通过仓库 NPC 成功存入或取回物品后，通知操作本人。仓位占用、物品禁止存仓、未打开可操作的仓库等失败情形不产生回调。已有 `StoreItem`、`TakeBackItem` 对应阶段优先。

| 参数 | 当前仓库中的含义 |
| --- | --- |
| `CURRTEMNAME`、`G_CURRTEMNAME` | 物品库内部名、实例的改名。没有改名时后者为当前显示名。两个回调中的对话与消息均可使用 `<$G_CURRTEMNAME>`，回调结束后不保留上次物品的数据。 |
| `CURRTEMMAKEINDEX`、`CURRTEMINDEX` | 物品实例编号、物品库编号。 |
| `CURRTEMSHAPE`、`CURRTEMLOOKS` | 物品库的外形编号和图标编号。图标号从 20000 起减去 20000，返回盛大原图号。`CURITEMLOOKS` 同样换算。 |
| `CURRTEMDURA`、`CURRTEMDURAMAX` | 当前及最大持久，沿用雄哥引擎存档中的计量。 |
| `FROMSLOT`、`TOSLOT` | 来源与目标格号，从 0 开始。 |
| `ITEMTYPE`、`ITEMCOLORARGB` | 雄哥物品库类型编号、实例颜色的 ARGB 整数。 |

动态创建的仓库 NPC 首次出现时同步玩家的可见记录，避免点击后重复下发同一个 NPC。客户端缺少该外形图库时仍能处理对话；补齐对应 NPC 图库后恢复外观。

原 GOM 的 StdMode、AniCount 和调色板数值采用旧数据库定义。迁移使用 `CURRTEMSTDMODE`、`CURRTEMANICOUNT` 或 `CURRTEMCOLOR` 作判断的脚本前，需要对应字段对照。

~~~text
[@SaveStorageItem]
#ACT
LOCALMESSAGE "已存入 <$G_CURRTEMNAME>，实例 <$CURRTEMMAKEINDEX>" System
~~~
