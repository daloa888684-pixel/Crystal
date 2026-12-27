# 登录、注册、修改密码与选择角色

## 从原有图库生成中文候选

在 Windows 的 PowerShell 7.2 或更新版本中从仓库根目录运行。使用 Microsoft YaHei UI 字体和 Windows 的 System.Drawing。将原库目录设为已完成第一批通用按钮汉化的只读备份，将工作目录设为项目内部独立目录。原库只需 `Title.Lib` 和 `Prguse.Lib`，不需要其他候选成品。先按项目要求核对备份、原路径、大小和 SHA-256。

```powershell
$ErrorActionPreference = 'Stop'
$original = Read-Host '两个原始 Lib 所在的目录'
$output = Read-Host '项目内保存候选的新目录'
& .\Tools\UI\Update-LoginCaptions.ps1 -SourceDirectory $original -OutputDirectory $output
& .\Tools\UI\Test-LoginCaptions.ps1 -SourceDirectory $original -OutputDirectory $output
```

生成脚本按基线 SHA-256 拒绝错版或已加工的输入，拒绝覆盖输出文件。两库均在内存重建成功后才用独占方式写出。写入异常时撤销本次新建的文件。原件和运行目录均不自动更新。重试可另选空目录。回滚测试时退出测试客户端，核对原库哈希并改回原始引用。

|图库|审核基线 SHA-256|槽位|改图|其余原字节保留|
|---|---|---:|---:|---:|
|Title.Lib|EDB8160BA117FC42FD41D4C8C3C910181D729453680C1A98BEEC24B74C6FD9E5|899|57|842|
|Prguse.Lib|584B67694A420A29C98F51B04CDF681ACF1ED071C15C57014FDFD59C762A3C96|2447|13|2434|

`LoginTitle.zh-CN.tsv` 和 `LoginPrguse.zh-CN.tsv` 按图号记录原文、译文、文字矩形和绘制样式。同一帧可有多行。`Update-HelpCaptions.ps1` 完成 Lib 读写，登录脚本经 `Renderer` 提供各类文字的绘制方式。

- 普通图保留每个像素原有的透明度。注册底图 63 的两个按钮文字也一起重做。实际界面上的交互按钮仍由原有 Title 200–205 覆盖。
- Title 20、30、40 和 Prguse 940–949 是独立透明字形。仅以中文字形和阴影重建轮廓透明度，底色透明。加载动画仍由原程序使用 940–948，949 单独做库内核验。
- 验证脚本比较各槽的压缩内容、帧表、图号、尺寸、偏移、阴影、遮罩、文字范围及透明度，并核 14 组普通、悬停、按下按钮。出现不一致时停止。不同系统的字库版本可能影响渲染，应对照同一台机器上的候选并实机确认。

## 扫描可见英文

```powershell
& .\Tools\UI\Find-VisibleEnglish.ps1 | Format-Table -AutoSize
& .\Tools\UI\Find-VisibleEnglish.ps1 -OutputCsv (Join-Path $output '英文候选.csv')
```

PowerShell 自带的 Roslyn 仅解析源码。扫描器读取客户端、服务端的中文资源和内置默认值，检查缺少的枚举中文键，查找消息、标签、提示、显示方法返回值、列表项，以及同一方法内传给显示控件的数组和局部变量。`Glossary.zh-CN.tsv` 的 `keep` 项作为常用缩写和键名保留。默认检查当前仓库，`SourceRoot` 可指定其他源码根目录。

结果是需要逐窗查看的候选，可能含设计器占位词、技术名和非显示数据。脚本不追踪任意跨方法调用，也无法检查图片、数据库、NPC 脚本或运行时组合文本。改名之前要核对协议、存档和程序逻辑对原值的引用。

## 实机复核

在同一隔离客户端切换原库和新库。配合对应版本的 `Client/Localization/Chinese.json` 和 `LoginScene.cs` 逐项比对。进入选角后核五职业卡片的选中及未选中图，首次进图前应看到“尚未登录”。下线返回时应看到“上次下线”和完整日期、时间。`LastAccess` 来自服务端 `LastLogoutDate`。

连接状态、注册和改密字段焦点提示、安全键盘、按钮三态、创建和删除确认、登录错误与进入地图都应在客户端实际查看。正常加载很快时可在隔离测试入口延迟就绪信号，拍摄原动画九帧后恢复就绪并确认进图。输入规则会先阻止部分格式错误。仅在隔离测试入口用已有的错误响应类型检查处理和渲染，和真实服务端往返结果分列。

保留玩家输入、实际版本串、键盘按键、原画中的 MIR II 签名及常用缩写。原库、成品库、截图和测试记录仅留在项目本地。
