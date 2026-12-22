# 雄哥引擎第八版测试包架设说明

本包适用于 Windows x64 和已能正常运行的第七版。包内有服务端 EXE、客户端 EXE、中文资源和升级工具。原第七版的地图、脚本、设置、账号、角色、客户端 Data/Map/Sound 和已安装的 UI 素材继续使用。

本工具生成的国内测试包包含中文 JSON 和中文对照表。既有目录里额外安装的语言文件由原目录管理。

## 从第七版升级

1. 退出客户端并停止服务端。记下现有服务端和客户端目录。先核对包内 SHA256SUMS.txt。
2. 在本项目内备份本次会覆盖的两个 EXE、要替换的 Localization 文件，以及服务端 Envir\Drops\HiGreatGhoul.txt 和 HiGreatGhoul0.txt。保留带路径和 SHA-256 的备份清单。已有自定义汉化文件，可以先比对后合并。保留现有 log4net.config，缺失时使用包内版本。
3. 把包里的「服务端」和「客户端」EXE 与需要更新的 Localization 文件分别放回原第七版对应目录。保留其余文件。服务端原有的 Maps、Envir、Configs 和数据库，以及客户端的 Data、Map、Sound、DirectX、Mir2Config.ini 都继续使用。
4. 在解压目录内打开 PowerShell，修正掉落文件的两处旧格式。命令中的路径改成你的服务端目录。

       powershell -NoProfile -File .\Tools\Fix-GreatGhoulDrops.ps1 -ServerRoot 'D:\雄哥引擎\服务端'

5. 本机测试沿用 127.0.0.1:7000。客户端 Mir2Config.ini 保持 Network 的 UseConfig=True，Launcher 的 Enabled=False。启动服务端，等日志显示「网络已启动」，再启动客户端并登录原有账号。若在开服过程中已经打开客户端，服务端就绪后可退出客户端再开一次。现有快捷方式若仍指向原文件名，可以直接使用。
6. 进入角色后，小退会回到选角。M2 菜单下方有快捷编辑栏。客户端按 Alt+Enter 可切换全屏或窗口，切换结果写入 Mir2Config.ini。窗口大小由当前游戏分辨率决定。

## 运行库和故障定位

两个程序已包含 .NET 8。客户端启动时将内置 SlimDX 提取到缓存，发行包无单独的 SlimDX.dll。继续使用第七版已安装的 DirectX 旧版组件和 Visual C++ x64 运行库。采用网页功能时沿用 Windows 的 WebView2。需要把提取缓存放进项目时，可在启动前为程序的进程环境设置 DOTNET_BUNDLE_EXTRACT_BASE_DIR，例如 D:\雄哥引擎\work\单文件缓存。

干净程序目录可以打开窗口。完整开服仍需原地图和起始点，登录页仍需客户端素材。服务端提示缺地图或客户端粉屏时，检查启动工作目录是否为对应的第七版数据目录。

## 回退

退出两个第八版程序。按备份清单还原两个 EXE、调整过的语言文件和掉落文件，逐项核对 SHA-256，再启动原第七版。账号、数据库和素材继续使用原目录。

源码可按包内 SHA256SUMS.txt 记录的提交号查看。许可证和依赖说明见 Licenses 目录。

## 干净电脑和本地运行库

若机器尚未安装旧版 DirectX 或 Visual C++ 2010 x64 运行库，测试包可以在客户端 EXE 同目录提供对应的 x64 d3dx9_43.dll、msvcr100.dll、msvcp100.dll。请使用正版安装介质或来源可验证的随包文件。客户端会先从 EXE 所在目录加载这些文件，再初始化从单文件中提取的 SlimDX。验收时可在断网、无现代 .NET、无旧运行库的来宾内，直接启动客户端并检查双开能进图。

客户端会在 Direct3D 设备创建完成后再创建登录画面和启动绘制。测试双开时建议从同一客户端目录分别启动两个实例并用不同账号登录。

同一目录的客户端同时开关时，配置加载与保存依次完成。Mir2Config.ini 中 [Launcher] 的 Enabled=False 会继续跳过更新器。
