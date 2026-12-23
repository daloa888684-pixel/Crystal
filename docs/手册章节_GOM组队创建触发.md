# GOM 组队创建触发

在 Envir/NPCs/00Default.txt 写 [@GroupCreate] 或 [@_GroupCreate]。首位队员接受邀请并组队成功后，队长执行该页。给已存在的队伍继续加人用原有 AddGroupMember 事件。已经有 CreateGroup 页面时，沿用原页面。

<$MEMBERNAME> 是首位队员的角色名。兼容写法 <$STR(S0)> 与 <$STR(S$0)> 在建队回调期间读到同一个名字，回调结束后继续使用角色原来的脚本变量。

~~~text
[@GroupCreate]
#ACT
LOCALMESSAGE "<$STR(S0)> 加入了队伍" Hint
~~~
