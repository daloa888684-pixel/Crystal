# GOM 队伍成员触发

将触发页写在 `Envir/NPCs/00Default.txt`。名称有无下划线均可。

| 页面 | 运行时间与角色 |
| --- | --- |
| `[@GroupAddMember]` | 新成员接受邀请并进入队伍后，队长收到一次。第一个成员加入时也适用。已有的 `AddGroupMember` 页面优先执行。 |
| `[@GroupDelMember]` | 队长明确将另一名成员踢出队伍后，原队长收到一次。自愿离队、断线及队长自己离队沿用原有流程。 |

两个兼容页都可用 `<$MEMBERNAME>`、`<$STR(S0)>` 或 `<$STR(S$0)>` 读取成员名，用 `<$LEADERNAME>` 读取队长名。回调期间临时提供 S0，执行完毕后原有脚本变量保留。原有 `GroupCreate`、`KickGroupMember`、`LeaveGroup` 页面依照原来的角色执行。

~~~text
[@GroupDelMember]
#ACT
LOCALMESSAGE "离队成员 <$STR(S$0)>" System
~~~

[GameOfMir 组队触发说明](https://gomwxf.com/help/gamrofmir1108/topics/%E6%B8%B8%E6%88%8F%E5%BC%95%E6%93%8E%E5%8F%8D%E5%A4%96%E6%8C%82%E7%B3%BB%E7%BB%9F/%E7%89%B9%E6%AE%8A%E8%A7%A6%E5%8F%91%E5%8A%9F%E8%83%BD/%E7%BB%84%E9%98%9F%E6%97%B6%E8%A7%A6%E5%8F%91%5B%21%5D.htm)
