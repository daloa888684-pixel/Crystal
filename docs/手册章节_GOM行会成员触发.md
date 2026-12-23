# GOM 行会加入和退出触发

页面放在 `Envir/NPCs/00Default.txt`，名称可带下划线。

| 页面 | 用途 |
| --- | --- |
| `[@ConfirmGuildAddMember]` | 玩家接受行会邀请后、写入成员名单前，在申请者身上执行。 `<$Param1>` 是目标行会名，`<$Param2>` 是加入前的成员总数，`<$CURRRTARGETNAME>` 是申请者名称。 |
| `[@GuildAddMember]` | 成员加入后通知本人。`<$GUILDNAME>` 是行会名，`<$GUILDMEMBERCNT>` 包含刚加入的人。 |
| `[@GuildDelMember]` | 玩家退出或被移除时通知在线的当事人。`<$GUILDNAME>` 是离开的行会，`<$REMOVAL>` 为「退出」或「移除」。 |

入会前页面里，`ConfirmGuildAddMember 1` 拦截这次加入，`0` 清除此命令设置的拦截。原来的 `CANCELTRIGGER` 仍可以拦截。拦截后需要由行会重新发出邀请。原有 `JoinGuildBefore`、`JoinGuild`、`LeaveGuild` 各自优先，建会由 `CreateGuildBefore` 单独处理。

~~~text
[@ConfirmGuildAddMember]
#IF
LEVEL < 20
#ACT
ConfirmGuildAddMember 1
LOCALMESSAGE "达到 20 级后才能加入 <$Param1>" System
~~~
