@echo off
setlocal
REM Build TSArmsRace plugins for Windows
REM Requires: .NET 6+ SDK, BepInEx core DLLs in BepInEx\core\
REM Note: TSTimerMod and TSGameLog require interop DLLs in interop\ (generated on first game launch)
set "MOD_DIR=%~dp0"

echo === Building TSModLoader ===
cd /d "%MOD_DIR%plugin-loader"
dotnet build -c Release
if errorlevel 1 (
    echo FAILED: TSModLoader build failed
    exit /b 1
)

echo === Building TSTimerMod ===
cd /d "%MOD_DIR%plugin-timer"
dotnet build -c Release
if errorlevel 1 (
    echo WARNING: TSTimerMod build failed — interop DLLs may not be generated yet
    echo Run the game once with BepInEx to generate them, then copy from:
    echo   %GAME_DIR%\BepInEx\interop\  to  %MOD_DIR%interop\
)

echo === Building TSGameLog ===
cd /d "%MOD_DIR%plugin-gamelog"
dotnet build -c Release
if errorlevel 1 (
    echo WARNING: TSGameLog build failed — interop DLLs may not be generated yet
)

echo === Copying built plugins ===
cd /d "%MOD_DIR%"
if exist "plugin-loader\bin\Release\net6.0\TSModLoader.dll" (
    copy /Y "plugin-loader\bin\Release\net6.0\TSModLoader.dll" "BepInEx\plugins\TSModLoader.dll" >nul
    echo   TSModLoader.dll copied to BepInEx\plugins\
)
if exist "plugin-timer\bin\Release\net6.0\TSTimerMod.dll" (
    copy /Y "plugin-timer\bin\Release\net6.0\TSTimerMod.dll" "BepInEx\plugins\TSTimerMod.dll" >nul
    echo   TSTimerMod.dll copied to BepInEx\plugins\
)
if exist "plugin-gamelog\bin\Release\net6.0\TSGameLog.dll" (
    copy /Y "plugin-gamelog\bin\Release\net6.0\TSGameLog.dll" "BepInEx\plugins\TSGameLog.dll" >nul
    echo   TSGameLog.dll copied to BepInEx\plugins\
)

echo.
echo Build complete. Run deploy-win.bat to install to game directory.
