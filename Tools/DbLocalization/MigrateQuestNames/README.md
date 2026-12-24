# 底板任务名和文本迁移

从带原任务名的隔离底板生成计划。计划包含 Index、FileName、OriginalName、CurrentName、OriginalGroup、CurrentGroup，必须覆盖数据库全部任务，并与原任务编号、脚本路径、名称和分组一致。

~~~powershell
dotnet run --project Tools/DbLocalization/MigrateQuestNames -c Release -- $Board $Plan
node Tools/DbLocalization/MigrateQuestNames/materialize-text.cjs $Board "$Board/Localization/Chinese/QuestText.txt" $Report
~~~

脚本只改四个玩家可见的任务说明区。任务编号、NPC 绑定、收集物、击杀目标、交付物、经验和奖励保持原值。中文词库允许在同一连续段落内移动颜色标记。脚本核对整段色标、页链接和单行占位符，并将待处理的行写入报告的 held 字段。用隔离服接取和交付任务后再发布。
