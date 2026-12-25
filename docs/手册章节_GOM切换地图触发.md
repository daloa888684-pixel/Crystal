# GOM 切换地图触发

在 `Envir/NPCs/00Default.txt` 写 `[@EnterMap]` 或 `[@_EnterMap]`，可在人物从一张地图进入另一张地图后调用脚本。同图移动和首次进游戏不会执行这个页面。原有 `LeaveMap` 和地图专属 `[@_MapEnter(地图名)]` 仍按原方式使用。

`<$OLDMAP>` 与 `<$NEWMAP>` 是前后地图的内部文件名，`<$OLDX>`、`<$OLDY>` 是切图前的坐标。

~~~text
[@EnterMap]
#ACT
LOCALMESSAGE "已从 <$OLDMAP> 进入 <$NEWMAP>" System
~~~

## ET 传送控制

传送戒指发起传送时先执行 `[@BeginTeleport]`，可使用 `STOPTELEPORT` 取消。通过该页后，`[@ET传送控制]` 可用 `ETALLOWTAG 0` 拒绝或 `ETALLOWTAG 1` 放行。不写命令时允许继续，地图权限继续由原系统检查。

通用页适用于人物坐标传送、脚本 `MAPMOVE` 和 `INSTANCEMOVE`、回城卷、随机卷及点选 NPC 传送。普通走地图、管理员移人和系统强制搬运沿用现有规则。回调可以读取 `<$ETTELEPORTSOURCE>`、`<$OLDMAP>`、`<$NEWMAP>`、`<$NEWX>` 和 `<$NEWY>`。

`CHECKRECALL 角色名` 在在线角色当前地图标记「禁止记忆召回」时成立。角色离线、找不到角色或地图未设该标记时不成立。夫妻和师徒相关的实际传送规则沿用原逻辑。

ET 脚本可在同一 QFunction 文件使用 `[@ET离开地图]` 和 `[@ET地图变更]`。人物成功进入另一张地图后，下一帧依次执行这两页。两个页面均可读取上面的源地图、目标地图和源坐标。同图传送、首次登录以及目标地图无效时跳过。已有 GOM 页面按原顺序执行。