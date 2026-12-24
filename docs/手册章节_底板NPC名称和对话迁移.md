# 测试底板 NPC 名称和对话迁移

将底板复制到测试目录。NPC 改名计划由对照表生成，每条填写 Index、FileName、OriginalName、CurrentName。工具先核对模板编号、旧名及脚本路径，再改数据库名称。地图位置、脚本路径、商品编号与任务入口编号保留。

~~~~text
dotnet run --project Tools/DbLocalization/MigrateNpcNames -- 测试底板路径 NPC改名计划.json
node Tools/DbLocalization/MigrateNpcNames/materialize-text.cjs 测试底板路径 NPCDialog.txt 对话检查.json npc
~~~~

原句和译文用 Tab 分隔。工具逐行核对跳转、变量与颜色标记，再把已核对的中文写回 SAY 段和公告文字。检查报告列出没有找到译文或标记不一致的行。修改条件和动作时使用脚本手册对应的参数规则。

## 隔离底板中的三处控制行

如果原脚本同时有指向 @before1 的按钮、以及把右方括号写成尖括号的页面定义，可用 repair-script-controls.cjs 修复两处莫古对话。营地卫兵的旧页由 CHECK [526] 1 进入，工具把既有 SET 放回动作区，仅显示中文关闭选项。工具会核对原条件和页面数量。
