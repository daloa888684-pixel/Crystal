# 给隔离底板生成中文注释

先从数据库导出 NPC 编号、中文名、脚本路径、地图显示名、地图文件与坐标。以 JSON 数组保存，对应属性为 Index、Name、FileName、MapName、MapFile、X、Y。

~~~powershell
node Tools/DbLocalization/AnnotateBoard/annotate.cjs $Board $NpcManifest $Report
~~~

工具给 NPC、爆率和 Configs 下的 INI 添加中文说明。以严格 UTF-8 读取，保留 BOM、换行和原始配置内容。运行两次可以更新说明。只去掉以分号和「底板说明｜」开头的生成行，可以还原注释前的文本。

服务端在解析 NPC 内容时过滤这一专用注释前缀，包括从共用脚本展开的说明，保存原商品行号生成的商品编号。请在装有对应引擎候选的隔离底板里检验交易和其他脚本再部署。
