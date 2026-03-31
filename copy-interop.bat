@echo off
setlocal
REM Copy interop DLLs from the game directory back to the repo for building mods.
REM Run this AFTER launching the game once with BepInEx to generate interop assemblies.

set "GAME_DIR=C:\Program Files (x86)\Steam\steamapps\common\Twilight Struggle"
set "MOD_DIR=%~dp0"

if not exist "%GAME_DIR%\BepInEx\interop\Assembly-CSharp.dll" (
    echo ERROR: Interop assemblies not found at %GAME_DIR%\BepInEx\interop\
    echo Launch the game once with BepInEx installed to generate them.
    exit /b 1
)

if not exist "%MOD_DIR%interop" mkdir "%MOD_DIR%interop"
xcopy /Y /Q "%GAME_DIR%\BepInEx\interop\*.dll" "%MOD_DIR%interop\" >nul

echo Copied interop DLLs to %MOD_DIR%interop\
echo You can now run build-win.bat to build all mods.
