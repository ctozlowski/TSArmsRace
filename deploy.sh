#!/bin/sh
# Deploy BepInEx + u6inject to the Twilight Struggle game directory
# Copies runtime files (BASEDIR must resolve to game dir) and symlinks plugins/

GAME_DIR="$HOME/Library/Application Support/Steam/steamapps/common/Twilight Struggle"
MOD_DIR="$(cd "$(dirname "$0")" && pwd)"

echo "Deploying BepInEx + u6inject from ${MOD_DIR} to ${GAME_DIR}..."

# Clean up old doorstop files and symlinks
for item in libdoorstop.dylib run_bepinex.sh .doorstop_version BepInEx dotnet libu6inject.dylib run_bepinex_u6.sh; do
    target="${GAME_DIR}/${item}"
    if [ -L "$target" ]; then
        rm "$target"
        echo "  Removed old symlink: ${item}"
    fi
done

# Copy core runtime files
for item in dotnet injector/libu6inject.dylib run_bepinex_u6.sh; do
    basename=$(basename "$item")
    target="${GAME_DIR}/${basename}"
    # Always overwrite to pick up changes
    rm -rf "$target" 2>/dev/null
    cp -R "${MOD_DIR}/${item}" "$target"
    echo "  Copied ${basename}"
done

# Copy BepInEx core structure
mkdir -p "${GAME_DIR}/BepInEx/core"
mkdir -p "${GAME_DIR}/BepInEx/patchers"
rm -rf "${GAME_DIR}/BepInEx/core/"
cp -R "${MOD_DIR}/BepInEx/core/" "${GAME_DIR}/BepInEx/core/"
echo "  Copied BepInEx/core/"

# Symlink plugins directory — this is where our mod DLL goes
rm -rf "${GAME_DIR}/BepInEx/plugins" 2>/dev/null
ln -sfn "${MOD_DIR}/BepInEx/plugins" "${GAME_DIR}/BepInEx/plugins"
echo "  Linked BepInEx/plugins/ -> ${MOD_DIR}/BepInEx/plugins/"

# Make run script executable
chmod u+x "${GAME_DIR}/run_bepinex_u6.sh"

echo ""
echo "Done! To launch with BepInEx:"
echo "  1. Set Steam launch options for Twilight Struggle to:"
echo "     \"${GAME_DIR}/run_bepinex_u6.sh\" %command%"
echo "  2. Or run directly:"
echo "     cd \"${GAME_DIR}\" && ./run_bepinex_u6.sh"
