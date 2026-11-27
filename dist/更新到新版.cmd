@echo off
setlocal
cd /d "%~dp0"

net session >nul 2>&1
if errorlevel 1 (
    echo Requesting administrator privileges...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

echo [1/5] Closing running instances...
taskkill /f /im UACPass.exe >nul 2>&1
taskkill /f /im UACPass.new.exe >nul 2>&1
taskkill /f /im UACPass.update.exe >nul 2>&1
timeout /t 2 /nobreak >nul

echo [2/5] Cleaning build leftovers...
del /f /q "*_UACPass.exe" >nul 2>&1
del /f /q "*_UACPass.update.exe" >nul 2>&1
del /f /q "UACPass.new.exe" >nul 2>&1

set SRC=
if exist "UACPass.update.exe" set SRC=UACPass.update.exe
if exist "UACPass.exe" goto :launch

if "%SRC%"=="" (
    echo ERROR: no update package found in this folder.
    pause
    exit /b 1
)

echo [3/5] Installing %SRC% ...
del /f /q "UACPass.exe" >nul 2>&1
ren "%SRC%" "UACPass.exe"

:launch
echo [4/5] Starting UACPass...
start "" "UACPass.exe"

echo.
echo [5/5] Done.
echo       The UI now runs as a normal user, so drag-and-drop works.
echo       First launch will ask once to build the elevation channel - click Yes.
echo.
timeout /t 6 /nobreak >nul
exit /b 0
