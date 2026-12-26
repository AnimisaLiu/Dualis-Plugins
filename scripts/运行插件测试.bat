@echo off
setlocal DisableDelayedExpansion
chcp 65001 >nul 2>&1
:: Run group_control + yuyu_shop regression tests against sibling Dualis repo
for %%D in ("%~dp0..") do set "PLUGINS_ROOT=%%~fD"
if "%PLUGINS_ROOT:~-1%"=="\" set "PLUGINS_ROOT=%PLUGINS_ROOT:~0,-1%"
for %%D in ("%PLUGINS_ROOT%\..\Dualis") do set "DUALIS_ROOT=%%~fD"
if not "%~1"=="" set "DUALIS_ROOT=%~f1"

if not exist "%DUALIS_ROOT%\DS-Dream.csproj" (
    echo [FAIL] 未找到 Dualis 主仓库：%DUALIS_ROOT%\DS-Dream.csproj
    echo        用法：%~nx0 [Dualis主仓库目录]
    exit /b 1
)

set "OUT_DIR=%TEMP%\Dualis-Plugins-test-%RANDOM%"
echo [编译] 正在联合 Dualis 主程序编译插件回归测试……
dotnet build "%PLUGINS_ROOT%\tests\VerifyUpdate.csproj" -c Release -p:DualisRepo="%DUALIS_ROOT%" -o "%OUT_DIR%" --nologo --verbosity minimal
if errorlevel 1 (
    rmdir /s /q "%OUT_DIR%" >nul 2>&1
    exit /b 1
)

echo [运行] 执行 group_control 与 yuyu_shop 回归测试……
dotnet "%OUT_DIR%\verify_update.dll"
set "RC=%ERRORLEVEL%"
rmdir /s /q "%OUT_DIR%" >nul 2>&1
if "%RC%"=="0" (
    echo [通过] 全部插件回归测试通过！
) else (
    echo [失败] 插件测试退出码 %RC%
)
exit /b %RC%