@echo off
setlocal
REM Deploy BepInEx + TSArmsRace to the Twilight Struggle game directory (Windows)

set "GAME_DIR=C:\Program Files (x86)\Steam\steamapps\common\Twilight Struggle"
set "MOD_DIR=%~dp0"

echo Deploying BepInEx + TSArmsRace from %MOD_DIR% to %GAME_DIR%...

REM --- Copy Doorstop (winhttp.dll proxy) ---
copy /Y "%MOD_DIR%bepinex-win-staging\winhttp.dll" "%GAME_DIR%\winhttp.dll" >nul
copy /Y "%MOD_DIR%bepinex-win-staging\doorstop_config.ini" "%GAME_DIR%\doorstop_config.ini" >nul
echo   Copied doorstop files

REM --- Copy dotnet runtime ---
if exist "%GAME_DIR%\dotnet" rmdir /S /Q "%GAME_DIR%\dotnet"
xcopy /E /I /Q /Y "%MOD_DIR%bepinex-win-staging\dotnet" "%GAME_DIR%\dotnet" >nul
echo   Copied dotnet runtime

REM --- Copy BepInEx core ---
if not exist "%GAME_DIR%\BepInEx\core" mkdir "%GAME_DIR%\BepInEx\core"
if not exist "%GAME_DIR%\BepInEx\patchers" mkdir "%GAME_DIR%\BepInEx\patchers"
if not exist "%GAME_DIR%\BepInEx\plugins" mkdir "%GAME_DIR%\BepInEx\plugins"
if not exist "%GAME_DIR%\BepInEx\config" mkdir "%GAME_DIR%\BepInEx\config"
if not exist "%GAME_DIR%\BepInEx\interop" mkdir "%GAME_DIR%\BepInEx\interop"
if not exist "%GAME_DIR%\BepInEx\cache" mkdir "%GAME_DIR%\BepInEx\cache"
xcopy /E /I /Q /Y "%MOD_DIR%bepinex-win-staging\BepInEx\core" "%GAME_DIR%\BepInEx\core" >nul
echo   Copied BepInEx core

REM --- Copy mod loader plugin ---
if exist "%MOD_DIR%plugin-loader\bin\Release\net6.0\TSModLoader.dll" (
    copy /Y "%MOD_DIR%plugin-loader\bin\Release\net6.0\TSModLoader.dll" "%GAME_DIR%\BepInEx\plugins\TSModLoader.dll" >nul
    echo   Copied TSModLoader.dll
) else (
    echo   WARNING: TSModLoader.dll not built yet — run build-win.bat first
)

REM --- Copy mod plugins (if built) ---
if exist "%MOD_DIR%plugin\bin\Release\net6.0\TSTimerMod.dll" (
    copy /Y "%MOD_DIR%plugin\bin\Release\net6.0\TSTimerMod.dll" "%GAME_DIR%\BepInEx\plugins\TSTimerMod.dll" >nul
    echo   Copied TSTimerMod.dll
)
if exist "%MOD_DIR%plugin-gamelog\bin\Release\net6.0\TSGameLog.dll" (
    copy /Y "%MOD_DIR%plugin-gamelog\bin\Release\net6.0\TSGameLog.dll" "%GAME_DIR%\BepInEx\plugins\TSGameLog.dll" >nul
    echo   Copied TSGameLog.dll
)

REM --- Copy mods config ---
copy /Y "%MOD_DIR%BepInEx\plugins\mods.cfg" "%GAME_DIR%\BepInEx\plugins\mods.cfg" >nul
echo   Copied mods.cfg

echo.
echo Done! Launch Twilight Struggle from Steam normally.
echo First launch will take 1-2 minutes to generate support files.
echo You may need to launch twice — first run generates interop, second activates mods.
echo.
echo Check logs at: %GAME_DIR%\BepInEx\LogOutput.log
