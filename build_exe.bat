@echo off
setlocal
cd /d "%~dp0"

echo Building DD_LogViewer.exe...
if exist "%~dp0releases" rmdir /s /q "%~dp0releases"
dotnet publish DD_LogViewer.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o "%~dp0releases"
if errorlevel 1 (
    echo Build failed.
    if "%~1"=="" pause
    exit /b 1
)

echo Done: "%~dp0releases\DD_LogViewer.exe"
if "%~1"=="" pause
