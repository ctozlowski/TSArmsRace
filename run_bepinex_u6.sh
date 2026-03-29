#!/bin/sh
# BepInEx launcher for Unity 6 IL2CPP on macOS
# Uses u6inject (inline hook on il2cpp_init) instead of doorstop
#
# Usage: Set as Steam launch option:
#   "<game_dir>/run_bepinex_u6.sh" %command%
#
# Dev mode (verbose logging): add --dev before %command%
#   "<game_dir>/run_bepinex_u6.sh" --dev %command%

set -e

# --- Remove macOS quarantine from downloaded files ---
xattr -cr "$0" 2>/dev/null || true
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
xattr -cr "${SCRIPT_DIR}/libu6inject.dylib" 2>/dev/null || true
xattr -cr "${SCRIPT_DIR}/BepInEx/core" 2>/dev/null || true
xattr -cr "${SCRIPT_DIR}/dotnet" 2>/dev/null || true

# --- Dev mode flag ---
DEV_MODE=0
if [ "$1" = "--dev" ]; then
    DEV_MODE=1
    shift
fi

# --- Resolve paths ---
a="/$0"; a=${a%/*}; a=${a#/}; a=${a:-.}
BASEDIR=$(cd "$a" || exit; pwd -P)

GAME_APP="TwilightStruggle.app"
APP_PATH="${BASEDIR}/${GAME_APP}"
MACOS_DIR="${APP_PATH}/Contents/MacOS"
INNER_EXE=$(defaults read "${APP_PATH}/Contents/Info" CFBundleExecutable)
EXE_PATH="${MACOS_DIR}/${INNER_EXE}"
FRAMEWORKS_DIR="${APP_PATH}/Contents/Frameworks"
DATA_DIR="${APP_PATH}/Contents/Resources/Data"

INJECTOR="${BASEDIR}/libu6inject.dylib"
TARGET_ASSEMBLY="${BASEDIR}/BepInEx/core/BepInEx.Unity.IL2CPP.dll"
CORECLR_PATH="${BASEDIR}/dotnet/libcoreclr.dylib"
CORLIB_DIR="${BASEDIR}/dotnet"

# --- Verify required files ---
for f in "$EXE_PATH" "$INJECTOR" "$TARGET_ASSEMBLY" "$CORECLR_PATH"; do
    if [ ! -f "$f" ]; then
        echo "ERROR: Missing file: $f" 1>&2
        exit 1
    fi
done

# --- First-run setup: create symlinks BepInEx needs ---
# BepInEx detects "Linux" under Rosetta and expects Linux file layout.
# These symlinks bridge macOS .app bundle layout to what BepInEx expects.

# Data directory (BepInEx looks for {ProcessName}_Data next to exe)
ln -sfn "$DATA_DIR" "${MACOS_DIR}/${INNER_EXE}_Data"
ln -sfn "$DATA_DIR" "${MACOS_DIR}/Data"
ln -sfn "$DATA_DIR" "${BASEDIR}/${INNER_EXE}_Data"
ln -sfn "$DATA_DIR" "${BASEDIR}/Data"

# GameAssembly (BepInEx/Cpp2IL look for .so/.dll/.dylib depending on detected platform)
# macOS has GameAssembly.dylib in Contents/Frameworks/ — symlink everywhere BepInEx might look
GA_REAL="${FRAMEWORKS_DIR}/GameAssembly.dylib"
# Inside .app bundle (Linux detection path)
ln -sfn "$GA_REAL" "${MACOS_DIR}/GameAssembly.so"
ln -sfn "$GA_REAL" "${MACOS_DIR}/GameAssembly.dll"
ln -sfn "$GA_REAL" "${MACOS_DIR}/GameAssembly.dylib"
ln -sfn "$GA_REAL" "${MACOS_DIR}/libil2cpp.so"
# At game root (macOS detection path)
ln -sfn "$GA_REAL" "${BASEDIR}/GameAssembly.dylib"
ln -sfn "$GA_REAL" "${BASEDIR}/GameAssembly.so"
ln -sfn "$GA_REAL" "${BASEDIR}/GameAssembly.dll"
ln -sfn "$GA_REAL" "${BASEDIR}/libil2cpp.so"

# Deploy libfunchook where .NET NativeLibrary can find it
if [ -f "${BASEDIR}/BepInEx/core/libfunchook.dylib" ]; then
    cp -f "${BASEDIR}/BepInEx/core/libfunchook.dylib" "${FRAMEWORKS_DIR}/libfunchook.dylib" 2>/dev/null
    cp -f "${BASEDIR}/BepInEx/core/libfunchook.dylib" "${FRAMEWORKS_DIR}/libfunchook" 2>/dev/null
    cp -f "${BASEDIR}/BepInEx/core/libfunchook.dylib" "${MACOS_DIR}/libfunchook.dylib" 2>/dev/null
    cp -f "${BASEDIR}/BepInEx/core/libfunchook.dylib" "${MACOS_DIR}/libfunchook" 2>/dev/null
fi

# Ensure plugin and interop directories exist
mkdir -p "${BASEDIR}/BepInEx/plugins"
mkdir -p "${BASEDIR}/BepInEx/interop"
mkdir -p "${BASEDIR}/BepInEx/config"
mkdir -p "${BASEDIR}/BepInEx/cache"
mkdir -p "${BASEDIR}/BepInEx/patchers"

# --- BepInEx config: always enforce required settings ---
# BepInEx overwrites config on first run, so we patch every launch.
BEPINEX_CFG="${BASEDIR}/BepInEx/config/BepInEx.cfg"
if [ -f "$BEPINEX_CFG" ]; then
    sed -i '' 's/DetourProviderType = Default/DetourProviderType = Funchook/' "$BEPINEX_CFG" 2>/dev/null || true
    sed -i '' 's/DetourProviderType = Dobby/DetourProviderType = Funchook/' "$BEPINEX_CFG" 2>/dev/null || true
    sed -i '' 's/ScanMethodRefs = true/ScanMethodRefs = false/' "$BEPINEX_CFG" 2>/dev/null || true
else
    mkdir -p "${BASEDIR}/BepInEx/config"
    cat > "$BEPINEX_CFG" << 'CFGEOF'
[Detours]
DetourProviderType = Funchook

[IL2CPP]
ScanMethodRefs = false
CFGEOF
fi

# --- Environment variables ---
export DOORSTOP_CLR_RUNTIME_CORECLR_PATH="$CORECLR_PATH"
export DOORSTOP_CLR_CORLIB_DIR="$CORLIB_DIR"
export DOORSTOP_TARGET_ASSEMBLY="$TARGET_ASSEMBLY"
export U6INJECT_MOD_DIR="${BASEDIR}/BepInEx/plugins"
export U6INJECT_INTEROP_DIR="${BASEDIR}/BepInEx/interop"
export DYLD_INSERT_LIBRARIES="$INJECTOR"

# Dev mode: verbose logging
if [ "$DEV_MODE" = "1" ]; then
    export U6INJECT_VERBOSE=1
    echo "[TSArmsRace] Dev mode enabled"
fi
export LD_LIBRARY_PATH="${FRAMEWORKS_DIR}:${LD_LIBRARY_PATH}"
export DYLD_LIBRARY_PATH="${FRAMEWORKS_DIR}:${DYLD_LIBRARY_PATH}"
export DYLD_FALLBACK_LIBRARY_PATH="${FRAMEWORKS_DIR}:${DYLD_FALLBACK_LIBRARY_PATH}"

# --- Launch ---
cpu_type="$(sysctl -n machdep.cpu.brand_string)"
case "${cpu_type}" in
    Apple*)
        # CoreCLR from BepInEx is x86_64 only — force Rosetta
        exec arch -x86_64 \
            -e DYLD_INSERT_LIBRARIES="$INJECTOR" \
            -e DOORSTOP_CLR_RUNTIME_CORECLR_PATH="$CORECLR_PATH" \
            -e DOORSTOP_CLR_CORLIB_DIR="$CORLIB_DIR" \
            -e DOORSTOP_TARGET_ASSEMBLY="$TARGET_ASSEMBLY" \
            -e LD_LIBRARY_PATH="$LD_LIBRARY_PATH" \
            -e DYLD_LIBRARY_PATH="$DYLD_LIBRARY_PATH" \
            -e DYLD_FALLBACK_LIBRARY_PATH="$DYLD_FALLBACK_LIBRARY_PATH" \
            -e U6INJECT_MOD_DIR="$U6INJECT_MOD_DIR" \
            -e U6INJECT_INTEROP_DIR="$U6INJECT_INTEROP_DIR" \
            ${U6INJECT_VERBOSE:+-e U6INJECT_VERBOSE=1} \
            "$EXE_PATH" "$@"
    ;;
    *)
        exec "$EXE_PATH" "$@"
    ;;
esac
