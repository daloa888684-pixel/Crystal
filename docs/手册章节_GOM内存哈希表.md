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
SENDMSG 6 木剑首爆状态：<$STR(T10)>
```
