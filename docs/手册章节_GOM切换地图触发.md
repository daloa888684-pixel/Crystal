# GOM 切换地图触发

在 `Envir/NPCs/00Default.txt` 写 `[@EnterMap]` 或 `[@_EnterMap]`，可在人物从一张地图进入另一张地图后调用脚本。同图移动和首次进游戏不会执行这个页面。原有 `LeaveMap` 和地图专属 `[@_MapEnter(地图名)]` 仍按原方式使用。

`<$OLDMAP>` 与 `<$NEWMAP>` 是前后地图的内部文件名，`<$OLDX>`、`<$OLDY>` 是切图前的坐标。

~~~text
[@EnterMap]
#ACT
LOCALMESSAGE "已从 <$OLDMAP> 进入 <$NEWMAP>" System
~~~

ET 脚本可在同一 QFunction 文件使用 `[@ET离开地图]` 和 `[@ET地图变更]`。人物成功进入另一张地图后，下一帧依次执行这两页。两个页面均可读取上面的源地图、目标地图和源坐标。同图传送、首次登录以及目标地图无效时跳过。已有 GOM 页面按原顺序执行。