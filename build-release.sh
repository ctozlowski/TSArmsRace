#!/bin/sh
# Build a release zip containing everything a user needs.
# Prerequisites: BepInEx extracted in this directory, Xcode CLI tools, .NET 6+ SDK
set -e

RELEASE_DIR="release-staging"
ZIP_NAME="TSArmsRace-macos.zip"

echo "=== Building injector ==="
cd injector && make clean && make && cd ..

echo "=== Building plugins ==="
cd plugin-timer && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
cd plugin-gamelog && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
cd plugin-fullmap && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
cd plugin-lobbyfilter && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
cd plugin-animspeed && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
cd plugin-friendsort && /usr/local/share/dotnet/x64/dotnet build -c Release && cd ..
echo "=== Staging release ==="
rm -rf "$RELEASE_DIR"
mkdir -p "$RELEASE_DIR/BepInEx/plugins"
mkdir -p "$RELEASE_DIR/BepInEx/core"
mkdir -p "$RELEASE_DIR/BepInEx/patchers"

# Our files
cp injector/libu6inject.dylib "$RELEASE_DIR/"
cp run_bepinex_u6.sh "$RELEASE_DIR/"
chmod +x "$RELEASE_DIR/run_bepinex_u6.sh"
cp plugin-timer/bin/Release/net6.0/TSTimerMod.dll "$RELEASE_DIR/BepInEx/plugins/"
cp plugin-gamelog/bin/Release/net6.0/TSGameLog.dll "$RELEASE_DIR/BepInEx/plugins/"
cp plugin-fullmap/bin/Release/net6.0/TSFullMap.dll "$RELEASE_DIR/BepInEx/plugins/"
cp plugin-lobbyfilter/bin/Release/net6.0/TSLobbyFilter.dll "$RELEASE_DIR/BepInEx/plugins/"
cp plugin-animspeed/bin/Release/net6.0/TSAnimSpeed.dll "$RELEASE_DIR/BepInEx/plugins/"
cp plugin-friendsort/bin/Release/net6.0/TSFriendSort.dll "$RELEASE_DIR/BepInEx/plugins/"
cp BepInEx/plugins/mods.cfg "$RELEASE_DIR/BepInEx/plugins/"

# BepInEx runtime (from extracted BepInEx download)
if [ ! -d "BepInEx/core" ] || [ ! -d "dotnet" ]; then
    echo "ERROR: BepInEx not found. Download and extract BepInEx-Unity.IL2CPP-macos-x64 into this directory first." >&2
    exit 1
fi
cp -R BepInEx/core/ "$RELEASE_DIR/BepInEx/core/"
cp -R dotnet/ "$RELEASE_DIR/dotnet/"

echo "=== Creating zip ==="
rm -f "$ZIP_NAME"
cd "$RELEASE_DIR"
zip -r "../$ZIP_NAME" . -x '*.DS_Store'
cd ..

echo "=== Cleaning up ==="
rm -rf "$RELEASE_DIR"

SIZE=$(du -h "$ZIP_NAME" | cut -f1)
echo ""
echo "Release built: $ZIP_NAME ($SIZE)"
echo "Upload this to GitHub releases."
