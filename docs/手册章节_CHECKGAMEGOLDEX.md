# CHECKGAMEGOLDEX 检查新游戏点

脚本条件 `CHECKGAMEGOLDEX 100` 检查余额是否至少为 100。也可写 `CHECKGAMEGOLDEX >= 100` 或 `CHECKGAMEGOLDEX = 100`。金额、变量与运算符沿用 `CHECKCURRENCY`。

在服务端配置目录创建 `GomCurrencyAliases.ini`，填写：

```ini
[Currency]
GameGoldExSlot=3
```

数字 `1–5` 对应 `Currencies.ini` 的 `Currency1–Currency5`。上面的 3 是示例，实际槽位按版本中的货币用途填写。槽编号固定，改变显示名不会影响读取。未创建文件、值为 0 或配置无效时，此条件返回不满足。当前服可通过有权限的 `@重载货币` 重新读取。

本命令只读取余额。修改余额继续用 `GIVECURRENCY`、`TAKECURRENCY` 或 `SETCURRENCY` 和明确的槽位。

