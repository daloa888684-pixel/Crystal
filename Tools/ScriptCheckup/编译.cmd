@echo off
chcp 65001 >nul
cd /d "%~dp0"
dotnet publish App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o "..\..\Build\Server Tools\ScriptCheckup"
if errorlevel 1 (echo 编译失败，把上面的内容发给 Claude) else (echo 编译好了：Build\Server Tools\ScriptCheckup\脚本体检.exe)
pause
