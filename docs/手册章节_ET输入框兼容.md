# ET NPC 文本输入框

用 `ETOPENINPUTBOX @@InputString22` 从当前 NPC 页打开普通文本输入框。确认后执行同一脚本的 `[@InputString22]`，用 `<$STR(S22)>` 或 `%INPUTSTR` 读取输入。编号可写一到两位，回调标签中的数字写法须一致。输入框会随切换页面、重新打开 NPC 或 60 秒无提交而失效。每次确认用掉当前输入请求。接受空值和最多 128 个 UTF-16 字符。输入里的界面分隔符会转成全角，控制字符会转为空格。脚本可按业务追加名称或格式检查。

```text
[@Main]
#SAY
<输入店名/@询问店名> <直接点击输入/@@InputString1>

[@询问店名]
#ACT
ETOPENINPUTBOX @@InputString22

[@InputString22]
#ACT
LOCALMESSAGE "填写内容是：<$STR(S22)>" System

[@InputString1]
#ACT
LOCALMESSAGE "填写内容是：<$STR(S1)>" System
```

旧脚本有 `[@@Manual]` 一类双 `@` 的原版页面时，继续使用其原版输入处理。ET 单页回调标签使用一个 `@`。没有对应回调页时不会弹出输入。普通工具 `[INPUTTEXT]` 和 `[BUTTON submit=1]` 仍按 NPC 排版手册的现有规则提交。
