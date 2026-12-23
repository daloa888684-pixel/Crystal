# GOM 宝宝死亡触发

在 `Envir/NPCs/00Default.txt` 加入 `[@SlaveDie]`，也可以使用 `[@_SlaveDie]`。宝宝实际死亡时，在在线主人身上运行一次。已有雄哥原生 `[@_SlaveDied]` 或 `[@SlaveDied]` 时，执行原生页面。`KILLCALLMOB` 直接消失模式不会产生死亡回调。

回调中的 `<$CURRRSLAVENAME>` 为宝宝显示名。也可用 `<$SLAVENAME>`、`<$SLAVECODE>`、`<$SLAVELEVEL>` 读取显示名、怪物库内部名和宝宝成长等级。

~~~text
[@SlaveDie]
#ACT
LOCALMESSAGE "宝宝 <$CURRRSLAVENAME> 已死亡" System
~~~