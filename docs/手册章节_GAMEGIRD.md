# GOM 灵符命令 GAMEGIRD

脚本可用 `CHECKGAMEGIRD > 10` 检查灵符，或用 `GAMEGIRD + 10`、`GAMEGIRD - 10`、`GAMEGIRD = 10` 修改灵符余额。复用雄哥原有 `GAMETOKEN` 的第三货币槽、余额和上限，无需迁移账户。

显示变量 `<$GAMEGIRD>` 默认读同一槽。已有版本若把某货币的显示名取为 GAMEGIRD，原同名显示变量继续读取该自定义货币，明确读取灵符可用 `<$GAMETOKEN>`。

灵符和金刚石使用独立余额，金刚石的脚本命令为 `GAMEDIAMOND`。在 M2「自定义货币」可分别设置余额上限和「脚本发放（默认值待调）」。`Configs/Currencies.ini` 中 `[Currency3]` 与 `[Currency4]` 的 `ScriptCredit` 默认开启。关闭后该币种的脚本指令仍可扣减，增加余额的操作会被拒绝。

这两个货币槽沿用原有记录。彩票继续按固定奖级处理，未配置两种货币的自动转换或累积奖池。

GOM 旧写法参见 [GameOfMir 更新记录](https://gomwxf.com/help/gamrofmir1108/topics/UpDate.htm) 中的灵符命令。

