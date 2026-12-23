# CHECKGAMEGOLDEX 检查新游戏点

脚本条件 `CHECKGAMEGOLDEX 100` 检查余额是否至少为 100。也可写 `CHECKGAMEGOLDEX >= 100` 或 `CHECKGAMEGOLDEX = 100`。金额、变量与运算符沿用 `CHECKCURRENCY`。

在服务端配置目录创建 `GomCurrencyAliases.ini`，填写：

```ini
[Currency]
GameGoldExSlot=3
```

数字 `1–5` 对应 `Currencies.ini` 的 `Currency1–Currency5`。上面的 3 是示例，实际槽位按版本中的货币用途填写。槽编号固定，改变显示名不会影响读取。未创建文件、值为 0 或配置无效时，此条件返回不满足。当前服可通过有权限的 `@重载货币` 重新读取。

## 修改余额和显示变量

同一配置启用后，可用 `GAMEGOLDEX + 10` 发放、`GAMEGOLDEX - 10` 扣除、`GAMEGOLDEX = 10` 设置余额。金额可以用脚本变量。余额不足时不会扣款，上限沿用所绑定的货币槽。

`<$GAMEGOLDEX>` 取该槽余额，可用于 NPC 文本和消息。停用映射时不会修改余额。GOM 关键字语法见[新游戏点](https://gomwxf.com/help/gamrofmir1108/topics/%E6%B8%B8%E6%88%8F%E5%BC%95%E6%93%8E%E5%8F%8D%E5%A4%96%E6%8C%82%E7%B3%BB%E7%BB%9F/%E5%8A%9F%E8%83%BD%E6%93%8D%E4%BD%9C%E5%91%BD%E4%BB%A4/%E6%96%B0%E6%B8%B8%E6%88%8F%E7%82%B9%5B%21%5D.htm)。
