# 底板汉化工具

服务端启动时会读 `Server.MirForms\Localization\Chinese\` 下的对照表，把玩家看到的名字和文字换成中文：

| 文件 | 内容 | 左边写什么 |
|---|---|---|
| Items.txt | 物品名 | 物品内部名（去掉尾部数字，如 `SpiritBlade`），也可写完整名 |
| Monsters.txt | 怪物名 | 怪物内部名（去掉数字，如 `Zombie`），也可写完整名 |
| Maps.txt | 地图名 | 地图文件名（如 `0`、`D502`），也可写英文标题 |
| Magics.txt | 技能名 | 技能英文名 |
| NPCs.txt | NPC 名 | NPC 内部名（如 `Merchant_Kim`） |
| Quests.txt | 任务名 | 任务英文名 |
| ToolTips.txt | 物品说明 | 英文说明原文（换行写成 `\n`） |
| NPCDialog.txt | NPC 对话、脚本喊话 | 脚本里 #SAY 下的整行原文，以及 LOCALMESSAGE / GLOBALMESSAGE 引号里的文字（Tab 写成 `\t`） |
| QuestText.txt | 任务描述 | 任务文件描述段的整行原文 |

每行格式：`英文<Tab>中文`，`#` 开头是注释。数据库和 Envir 脚本都不用改：脚本、爆率、商店、GM 命令仍然认英文内部名，
所以换新版底板（比如 Jev 更新）也不会坏，没翻译到的条目会显示原英文。设置里的语言（Setup.ini 的 Language）是 Chinese 时才生效。

翻译对话时注意：对话按整行对照，所以一句英文跨两行时中文也要分两行；`<查看/@BuySell>` 里 `@` 后面的跳转名、`<$USERNAME>` 这类变量、`{地图/Yellow}` 里的颜色名都要原样保留。

## 换新版底板后补翻译

1. 导出新数据库的名字：`dotnet run --project DbDump -- <Server.MirDB 路径> dump`
2. 找出缺的条目：`python check_missing.py dump <Envir 目录> <Localization\Chinese 目录>`
3. 打开生成的 `待翻译.txt`，在每行 Tab 后面填中文，复制到对应的对照表，重启服务端。

`bootstrap\` 里是第一次生成对照表用的脚本：参考官方中文底板 cjlaaa（按编号、图片对齐）自动取译名，再加手工补充（`manual.py`）。
