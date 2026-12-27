# NPC 公告和倒计时

在 NPC 的 #ACT 中调用下列命令。含空格的文字用双引号包住。颜色可填传奇调色板编号或 #RRGGBB。多行用反斜杠分隔。

| 命令 | 参数顺序 |
| --- | --- |
| SendCenterMsg | 前景色 背景色 文字 发送范围 秒数 [@页签] [对齐] [Y] [显示背景] |
| SendMoveMsg | 发送范围 前景色 背景色 Y 滚动次数 文字 |
| SendMoveCenterMsg | 前景色 背景色 文字 发送范围 秒数 位置 Y 背景参数 素材参数 消息编号 |
| SendVerticalMoveMsg | 文字 前景色 背景色 Y 滚动次数 发送范围 |
| SendTopChatBoardMsg | 发送范围 前景色 背景色 秒数 文字 [是否隐藏角色名] |
| SendDelayMsg | 文字 秒数 前景色 换图取消(0或1) @页签 |
| SendMoveHintMsg | 文字 前景色 背景色 [X偏移] [Y偏移] [屏幕坐标(1)或鼠标坐标(0)] |
| SendMultiLineMsg | 前景色 背景色 多行文字 发送范围 秒数 位置 Y 显示背景 背景透明度 消息编号 |
| ClearSendCenterMsg | [消息编号]。编号省略时清除当前角色的倒计时和延时跳转 |
| ClearDelayGoto 1 | 清除当前角色的公告倒计时 |

SendCenterMsg、SendMoveCenterMsg 和 SendMultiLineMsg 的发送范围支持 0 自己、1 所有玩家、2 行会、4 当前地图。SendCenterMsg 的 5 重置自己的倒计时。SendMoveMsg、SendVerticalMoveMsg 和 SendTopChatBoardMsg 使用 0 全服、1 自己。跨服和国家模式暂未接入。SendMoveCenterMsg 的素材参数保留位置，客户端使用文字滚动。

倒计时可在中心公告文字中放 %d，延时公告也接受 %s。到时只为发起角色执行同一 NPC 脚本中的指定页。小退后取消本次角色会话的倒计时。使用相同的非零消息编号可替换对应展示。旧客户端按普通提示收文字，倒计时跳页由服务端执行。

    [@预告]
    #ACT
    SendCenterMsg 251 0 "还剩 %d 秒" 0 5 @结束

    [@结束]
    #ACT
    LOCALMESSAGE "倒计时结束" Hint

### 可照抄的公告和确认页

下面第一行只给自己显示。第二行在当前地图从左向右移动，背景不透明度 156。第三行向全服按两行展示。第 115 号的清除只作用于执行命令的角色。

    [@演示]
    #ACT
    SendVerticalMoveMsg "出发请带药" #117700 #223344 121 3 1
    SendMoveCenterMsg #225588 #112233 "集合地点 比奇" 4 8 2 80 1|156 0 115
    SendMultiLineMsg #112233 #225588 "第一行\第二行" 1 9 3 90 1 96 116
    ClearSendCenterMsg 115
    MessageBox 继续报名吗 @同意 @放弃

    [@同意]
    #ACT
    SendTopChatBoardMsg 1 #112233 #117700 6 "已报名 %s" 0
    SendDelayMsg "还剩 %s 秒" 3 251 1 @到点

    [@放弃]
    #ACT
    ClearDelayGoto 1
    SendMoveHintMsg "取消提示" 251 1 -64 96 0

    [@到点]
    #ACT
    LOCALMESSAGE "倒计时结束" Hint

`MessageBox` 在 NPC 对话里给出确认和取消选项。这段示例只演示消息和跳转，不会写报名记录。`SendMoveMsg 0 251 0 120 2 全服滚动文字` 为全服滚动两次，`GLOBALMESSAGE "全服普通提示" Hint` 为普通提示。公告秒数 1 至 86400，滚动次数 1 至 20，浮字偏移 -4096 至 4096。显示跨页或结束时，应单独核对玩家是否仍符合活动条件。

### 延时调用和取消

`DELAYCALL 5000 @结束 [参数] [内部识别标记]` 从当前 NPC 安排五秒后的调用，时间单位是毫秒。第三个参数以 `<$PARAM1>` 传给目标页，带空格时使用双引号。最后写 1 时仅运行目标页脚本，省略或写 0 时照常处理引擎识别的特殊页。

`CLEARDELAYGOTO` 取消当前角色尚未执行的 DELAYGOTO 和 DELAYCALL。现有 `CLEARDELAYGOTO 1` 继续清除公告倒计时。角色退出后，待执行的页随该次会话结束。

### 个人定时器

- `SETONTIMER 2 30` 每 30 秒运行默认脚本的 `[@OnTimer2]`。编号 0 到 255，`SETOFFTIMER 2` 停止该项。
- `ETSETONTIMER 2 500` 每 500 毫秒运行发起脚本的 `[@ETOnTimer2]`。尾部加 `QF` 时改用默认功能脚本的同名页。编号 0 到 30，`ETSETOFFTIMER 2` 停止该项。
- 两套编号互相独立，同套同号以最后一次设置为准。回调只作用于当前角色，角色退出时清除。本机脚本页完整执行后才安排下一次，不补跑已过的间隔。
- 个人定时器只更新变量、发聊天提示时，玩家当前打开的 NPC、对话选项和商店保持原样。回调页用 `#SAY` 显示新对话时，玩家接着点新页的选项。需要保留原页时可使用 `LOCALMESSAGE` 发送提示。
- `DELAYCALL` 和 `DELAYGOTO` 仍按延迟调用处理。
