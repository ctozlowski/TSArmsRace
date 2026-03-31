@echo off
setlocal
REM Build a release zip containing everything a Windows user needs.
REM Prerequisites: .NET 6+ SDK, BepInEx extracted in bepinex-win-staging\, interop DLLs in interop\
set "MOD_DIR=%~dp0"
set "RELEASE_DIR=%MOD_DIR%release-staging-win"
set "ZIP_NAME=TSArmsRace-windows.zip"

echo === Building plugins ===
cd /d "%MOD_DIR%plugin-loader"
dotnet build -c Release
if errorlevel 1 exit /b 1

cd /d "%MOD_DIR%plugin-timer"
dotnet build -c Release
if errorlevel 1 exit /b 1

cd /d "%MOD_DIR%plugin-gamelog"
dotnet build -c Release
if errorlevel 1 exit /b 1

cd /d "%MOD_DIR%"

echo === Verifying BepInEx staging ===
if not exist "bepinex-win-staging\winhttp.dll" (
    echo ERROR: bepinex-win-staging not found. Download BepInEx bleeding-edge build and extract here.
    exit /b 1
)

echo === Staging release ===
if exist "%RELEASE_DIR%" rmdir /S /Q "%RELEASE_DIR%"
mkdir "%RELEASE_DIR%\BepInEx\plugins"
mkdir "%RELEASE_DIR%\BepInEx\core"
mkdir "%RELEASE_DIR%\BepInEx\patchers"

REM Doorstop files
copy /Y "bepinex-win-staging\winhttp.dll" "%RELEASE_DIR%\"
copy /Y "bepinex-win-staging\doorstop_config.ini" "%RELEASE_DIR%\"

REM dotnet runtime
xcopy /E /I /Q /Y "bepinex-win-staging\dotnet" "%RELEASE_DIR%\dotnet"

REM BepInEx core
xcopy /E /I /Q /Y "bepinex-win-staging\BepInEx\core" "%RELEASE_DIR%\BepInEx\core"

REM Mod plugins
copy /Y "plugin-loader\bin\Release\net6.0\TSModLoader.dll" "%RELEASE_DIR%\BepInEx\plugins\"
copy /Y "plugin-timer\bin\Release\net6.0\TSTimerMod.dll" "%RELEASE_DIR%\BepInEx\plugins\"
copy /Y "plugin-gamelog\bin\Release\net6.0\TSGameLog.dll" "%RELEASE_DIR%\BepInEx\plugins\"
copy /Y "BepInEx\plugins\mods.cfg" "%RELEASE_DIR%\BepInEx\plugins\"

echo === Creating zip ===
cd /d "%RELEASE_DIR%"
if exist "..\%ZIP_NAME%" del "..\%ZIP_NAME%"
tar -a -cf "..\%ZIP_NAME%" *
cd /d "%MOD_DIR%"

echo === Cleaning up ===
rmdir /S /Q "%RELEASE_DIR%"

echo.
echo Release built: %ZIP_NAME%
echo Upload this to GitHub releases.
