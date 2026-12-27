# GOM 内存哈希表

同一个服务端进程里的脚本可共用一张内存键值表，玩家下线后数据仍可查询。服务端进程重新启动时表为空。需要沿用记录时，用已有文本命令写入记录，并在开服时导入。

| 命令 | 用途 |
| --- | --- |
| `GOMHashTableCreate 键 值` | 写入或覆盖同一个键，键不区分大小写。 |
| `GOMHashTableContainsKey 键` | 用在 `#IF`，键存在时成立。 |
| `GOMHashTableGet 键 变量` | 将文字写入指定变量，键不存在时写空。变量可写 `T10` 或 `<$STR(T10)>`。 |
| `GOMHashTableRemove 键` | 删掉指定键。 |
| `GOMHashTableClear` | 清空本服务端的表。 |
| `GOMHashTableLoad 文件 值 [分隔符]` | 将文件每个非空字段作为键，统一写入指定值。省略分隔符时按行读取。 |
| `GOMHashTableLoadEx 文件 前缀 值 [分隔符]` | 与普通导入相同，在各键前追加指定前缀。 |

导入总是按行读取。指定分隔符后，再把每一行拆成字段。首尾空白会去掉，连续分隔符产生的空字段会跳过，不给空字段加前缀。相同的键出现多次只写一份。

例如，把下面两行存入 `Envir/QuestDiary/武器.txt`。

```text
木剑|青铜剑
铁剑||木剑
```

在脚本的 `#ACT` 下写 `GOMHashTableLoadEx QuestDiary/武器.txt 首爆 武器 |`，可用 `GOMHashTableGet 首爆铁剑 T40` 读到「武器」。表中另有「首爆木剑」和「首爆青铜剑」两个键。普通导入也支持多字符分隔符，例如 `GOMHashTableLoad QuestDiary/双冒号.txt 已登记 ::`。

导入只读 `Envir` 内获准的文本路径，兼容 `..\QuestDiary\文件.txt`。键限 256 字，值限 2,048 字，总量限 100,000 条。如遇无效键或超过总量，本次导入不写入任何键。键和值含有空格时用双引号。

```text
[@Startup]
#ACT
GOMHashTableLoad ..\QuestDiary\首爆名单.txt 已记录

[@_查首爆]
#IF
GOMHashTableContainsKey 木剑
#ACT
GOMHashTableGet 木剑 <$STR(T10)>
LOCALMESSAGE "木剑首爆状态：<$STR(T10)>" Hint
```
