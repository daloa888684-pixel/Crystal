@echo off
chcp 65001 >nul
cd /d "%~dp0"
dotnet publish App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "..\..\Build\Server Tools\ArrivalCheck"
if errorlevel 1 (echo 编译失败，把上面的内容发给 Claude) else (echo 编译好了：Build\Server Tools\ArrivalCheck\到货清点.exe)
pause
