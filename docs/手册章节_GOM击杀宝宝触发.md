# GOM 击杀别人宝宝触发

在 `Envir/NPCs/00Default.txt` 新增 `[@KillSlave]` 或 `[@_KillSlave]`。人物或其英雄、受控宝宝造成另一位玩家宝宝的致命伤害时，触发归给造成伤害的一方。直接移除、无来源死亡及杀死自己的宝宝不会执行此页。已有 `KillOtherSlave` 页面仍走原入口。

`CheckKillSlaveName 名称` 在回调中可匹配宝宝显示名或怪物库内部名。`<$CURRRSLAVENAME>` 为宝宝显示名，`<$OWNERNAME>` 为对方角色名。离开该回调后，条件不会沿用上一次击杀结果。

~~~text
[@KillSlave]
#IF
CheckKillSlaveName 月灵
#ACT
LOCALMESSAGE "你击败了 <$OWNERNAME> 的 <$CURRRSLAVENAME>" System
~~~