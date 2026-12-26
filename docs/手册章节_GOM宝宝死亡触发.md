# GOM 宝宝死亡触发

在 `Envir/NPCs/00Default.txt` 加入 `[@SlaveDie]`，也可以使用 `[@_SlaveDie]`。宝宝实际死亡时，在在线主人身上运行一次。已有雄哥原生 `[@_SlaveDied]` 或 `[@SlaveDied]` 时，执行原生页面。`KILLCALLMOB` 直接消失模式不会产生死亡回调。

## 撤回和正常死亡

`KILLCALLMOB 名称 [数量] [静默]` 只影响当前角色的宝宝。名称写 `*` 匹配全部名称。数量省略或填 0 表示全部，正数按召唤顺序处理指定数量。静默省略或填 0 按死亡处理，填 1 直接撤回。数量为负数、超出整数范围或静默值不是 0、1 时，整条命令不生效。

~~~text
[@撤回一只]
#ACT
KILLCALLMOB * 1 1

[@全部正常死亡]
#ACT
KILLCALLMOB * 0 0
~~~

收服野怪释放原刷新点名额，仍计入地图和全服存活数。静默撤回、实际死亡或离场时只扣一次。已移除的对象不会在下一轮怪物调度中再次处理。脚本要检查撤回后的数量，可以用 `<$SLAVECOUNT>` 读取存活数量。

## 死亡回调示例

回调中的 `<$CURRRSLAVENAME>` 为宝宝显示名。也可用 `<$SLAVENAME>`、`<$SLAVECODE>`、`<$SLAVELEVEL>` 读取显示名、怪物库内部名和宝宝成长等级。

~~~text
[@SlaveDie]
#ACT
LOCALMESSAGE "宝宝 <$CURRRSLAVENAME> 已死亡" System
~~~