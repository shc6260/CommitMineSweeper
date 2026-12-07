@echo off
setlocal

set "WORKING_COPY_PATH=%~1"
set "APP_EXE=%~2"
set "SVN_EXE=%~3"

if "%WORKING_COPY_PATH%"=="" set "WORKING_COPY_PATH=C:\dev"
if "%APP_EXE%"=="" set "APP_EXE=%~dp0CommitMineSweeper\bin\Debug\CommitMineSweeper.exe"
if "%SVN_EXE%"=="" set "SVN_EXE=C:\Program Files\TortoiseSVN\bin\svn.exe"

echo CommitMineSweeper hook setup
echo.
echo Working copy : %WORKING_COPY_PATH%
echo App exe      : %APP_EXE%
echo svn.exe      : %SVN_EXE%
echo.

if not exist "%WORKING_COPY_PATH%" (
    echo [ERROR] Working copy path does not exist.
    exit /b 1
)

if not exist "%APP_EXE%" (
    echo [ERROR] CommitMineSweeper.exe does not exist.
    echo Build the project first or pass the exe path as the second argument.
    exit /b 1
)

if not exist "%SVN_EXE%" (
    echo [ERROR] svn.exe does not exist.
    echo Install TortoiseSVN command line client tools or pass svn.exe path as the third argument.
    exit /b 1
)

setx SVN_EXE_PATH "%SVN_EXE%" >nul
if errorlevel 1 (
    echo [ERROR] Failed to set SVN_EXE_PATH.
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$hook = 'pre_commit_hook' + [Environment]::NewLine + $env:WORKING_COPY_PATH + [Environment]::NewLine + $env:APP_EXE + [Environment]::NewLine + 'true' + [Environment]::NewLine + 'show' + [Environment]::NewLine + 'ask'; New-Item -Path 'HKCU:\Software\TortoiseSVN' -Force | Out-Null; Set-ItemProperty -Path 'HKCU:\Software\TortoiseSVN' -Name 'hooks' -Value $hook"
if errorlevel 1 (
    echo [ERROR] Failed to register TortoiseSVN hook.
    exit /b 1
)

echo.
echo [OK] SVN_EXE_PATH and TortoiseSVN Pre-Commit Hook were registered.
echo Restart TortoiseSVN commit dialog before testing.
exit /b 0
