# GOM 切换地图触发

在 `Envir/NPCs/00Default.txt` 写 `[@EnterMap]` 或 `[@_EnterMap]`，可在人物从一张地图进入另一张地图后调用脚本。同图移动和首次进游戏不会执行这个页面。原有 `LeaveMap` 和地图专属 `[@_MapEnter(地图名)]` 仍按原方式使用。

`<$OLDMAP>` 与 `<$NEWMAP>` 是前后地图的内部文件名，`<$OLDX>`、`<$OLDY>` 是切图前的坐标。

~~~text
[@EnterMap]
#ACT
LOCALMESSAGE "已从 <$OLDMAP> 进入 <$NEWMAP>" System
~~~