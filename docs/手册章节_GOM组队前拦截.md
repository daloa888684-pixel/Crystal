# GOM 组队前拦截

将 `[@StartGroup]` 或 `[@_StartGroup]` 写在 `Envir/NPCs/00Default.txt`。首位队员接受邀请后、建立队伍之前，在发起角色身上同步执行。可用 `<$LEADERNAME>` 读发起者，`<$MEMBERNAME>` 读接受邀请的角色。

在该页面执行 `CreateGroupFail` 或 `CANCELTRIGGER` 可取消这次建队。两人仍无队，需要重新发出邀请。成功建队后，`GroupCreate` 和其他加入事件照常触发。向已存在的队伍添加其他队员沿用原流程。

~~~text
[@StartGroup]
#IF
LEVEL < 20
#ACT
CreateGroupFail
LOCALMESSAGE "达到 20 级后可以创建队伍。" System
~~~

[GameOfMir 组队触发说明](https://gomwxf.com/help/gamrofmir1108/topics/%E6%B8%B8%E6%88%8F%E5%BC%95%E6%93%8E%E5%8F%8D%E5%A4%96%E6%8C%82%E7%B3%BB%E7%BB%9F/%E7%89%B9%E6%AE%8A%E8%A7%A6%E5%8F%91%E5%8A%9F%E8%83%BD/%E7%BB%84%E9%98%9F%E6%97%B6%E8%A7%A6%E5%8F%91%5B%21%5D.htm)
