# TSArmsRace — Developer Guide

## What This Is

A modding framework for Twilight Struggle (Steam, macOS & Windows) running Unity 6 with IL2CPP. On macOS, the standard modding tool (UnityDoorstop 4.5.0) can't hook Unity 6 because UnityPlayer no longer statically links to GameAssembly — we wrote a custom injector (`u6inject`) to work around this. On Windows, stock UnityDoorstop IAT hooking works with Unity 6, so standard BepInEx handles injection.

## Architecture

### Injection chain (macOS)

1. **Steam** launches `run_bepinex_u6.sh` via launch options
2. **Launch script** sets env vars, creates symlinks, forces Rosetta (x86_64), deploys `libfunchook.dylib`, injects `libu6inject.dylib` via `DYLD_INSERT_LIBRARIES`
3. **u6inject** (`injector/u6inject.c`) uses `_dyld_register_func_for_add_image` to detect when `GameAssembly.dylib` loads, then inline-patches `il2cpp_init` with a trampoline
4. When `il2cpp_init` is called, u6inject bootstraps **CoreCLR** and invokes **BepInEx** (`Doorstop.Entrypoint.Start()`)
5. After BepInEx, u6inject reads `mods.cfg`, scans `BepInEx/plugins/` for `.dll` files, and calls `DirectLoad.Init()` on each enabled mod

### Injection chain (Windows)

1. **Steam** launches `TwilightStruggle.exe` normally (no special launch options)
2. **UnityDoorstop** (`winhttp.dll` proxy) hooks `il2cpp_init` via IAT patching on `UnityPlayer.dll`
3. Doorstop bootstraps **CoreCLR** and invokes **BepInEx** (`Doorstop.Entrypoint.Start()`)
4. BepInEx chainloader loads **TSModLoader** (`plugin-loader/`) — a BepInEx plugin that bridges to our DirectLoad convention
5. TSModLoader reads `mods.cfg`, scans `BepInEx/plugins/` for `.dll` files, and calls `DirectLoad.Init()` on each enabled mod

On Windows, Doorstop's IAT hooking works with Unity 6 (unlike macOS where PLT hooking fails). The BepInEx chainloader also works normally, so TSModLoader acts as the bridge between BepInEx's plugin system and our DirectLoad mod convention — keeping mods cross-platform.

### Why not stock BepInEx?

- **UnityDoorstop** hooks `dlsym` in UnityPlayer's PLT. Unity 6 doesn't import `il2cpp_init` via PLT anymore — it uses `dlopen`/`dlsym` at runtime. Doorstop scans the memory map and finds nothing.
- **DYLD_INTERPOSE** can't intercept `dlsym`/`dlopen` — they're dyld internals.
- **BepInEx chainloader** needs a native hooking library. Dobby crashes under Rosetta on universal binaries due to ARM pointer authentication (PAC). We bundle **Funchook** instead, which works under Rosetta.
- **Il2CppInterop InjectorHelpers** crashes on macOS because `Process.GetCurrentProcess().Modules` only returns the main executable, not loaded dylibs ([Il2CppInterop#206](https://github.com/bepinex/il2cppinterop/issues/206)). This prevents `ClassInjector.RegisterTypeInIl2Cpp` from working, so we can't inject custom MonoBehaviours. Mods use `DirectLoad.Init()` instead.

### Platform detection quirk

BepInEx under Rosetta sometimes detects "Linux 64-bit" (M1) and sometimes "macOS" (M3). The launch script creates symlinks at ALL locations BepInEx might look:
- `Contents/MacOS/` — for Linux detection (GameAssembly.so, TwilightStruggle_Data)
- Game root — for macOS detection (GameAssembly.dylib, TwilightStruggle_Data)

### Funchook

We bundle a universal (x86_64 + arm64) build of [funchook](https://github.com/kubo/funchook) in `BepInEx/core/libfunchook.dylib`. The launch script copies it to `Contents/Frameworks/` and `Contents/MacOS/` so .NET's `NativeLibrary` can find it. This enables:
- BepInEx chainloader (hooks `il2cpp_runtime_invoke`)
- Harmony patches on IL2CPP methods (used by the game log mod)

To rebuild funchook:
```bash
git clone --recursive https://github.com/kubo/funchook.git /tmp/funchook
# arm64
cd /tmp/funchook && mkdir build-arm64 && cd build-arm64
cmake -DCMAKE_BUILD_TYPE=Release -DFUNCHOOK_BUILD_SHARED=ON -DFUNCHOOK_BUILD_STATIC=OFF -DFUNCHOOK_BUILD_TESTS=OFF ..
make
# x86_64
cd /tmp/funchook && mkdir build-x64 && cd build-x64
cmake -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=x86_64 -DFUNCHOOK_CPU=x86 -DFUNCHOOK_BUILD_SHARED=ON -DFUNCHOOK_BUILD_STATIC=OFF -DFUNCHOOK_BUILD_TESTS=OFF ..
make
# Universal
lipo -create build-arm64/libfunchook.dylib build-x64/libfunchook.dylib -output libfunchook.dylib
codesign -s - libfunchook.dylib
```

### Mod config

`BepInEx/plugins/mods.cfg` controls which mods are loaded. Format:
```
ModName=true
OtherMod=false
```
Mods not listed default to enabled. u6inject reads this before scanning DLLs.

### Key paths (macOS)

- Game: `~/Library/Application Support/Steam/steamapps/common/Twilight Struggle/`
- Game data: `.app/Contents/Resources/Data/` (NOT next to exe like Windows)
- GameAssembly: `.app/Contents/Frameworks/GameAssembly.dylib` (NOT next to exe)
- Player.log: `~/Library/Logs/Playdek/TwilightStruggle/Player.log`
- BepInEx log: `<game_dir>/BepInEx/LogOutput.log`
- Preloader crash logs: `.app/Contents/MacOS/preloader_*.log`
- Interop assemblies: `<game_dir>/BepInEx/interop/` (generated on first run)
- Game logs: `~/Desktop/Twilight Struggle/{gameID}.txt`
- Mod config: `<game_dir>/BepInEx/plugins/mods.cfg`

### Key paths (Windows)

- Game: `C:\Program Files (x86)\Steam\steamapps\common\Twilight Struggle\`
- Game data: `TwilightStruggle_Data\` (next to exe)
- GameAssembly: `GameAssembly.dll` (next to exe)
- BepInEx log: `<game_dir>\BepInEx\LogOutput.log`
- BepInEx config: `<game_dir>\BepInEx\config\BepInEx.cfg`
- Interop assemblies: `<game_dir>\BepInEx\interop\` (generated on first run)
- Game logs: `Desktop\Twilight Struggle\{gameID}.txt`
- Mod config: `<game_dir>\BepInEx\plugins\mods.cfg`

## Writing Mods

Mods are `.dll` files in `BepInEx/plugins/`. They are NOT standard BepInEx plugins (chainloader is broken for plugin loading). Instead, each mod needs:

```csharp
namespace YourModName;
public static class DirectLoad
{
    public static void Init() { /* your code */ }
}
```

u6inject calls this directly. You have full access to IL2CPP game types via interop assemblies.

### Mod types

**Static field mods** (like TSTimerMod) — replace static arrays/values on game classes. Simple, no Harmony needed.

**Harmony patch mods** (like TSGameLog, TSAnimSpeed) — use Harmony to hook IL2CPP game methods. Note: Harmony patches on private methods or methods with struct parameters may silently fail under IL2CPP. Patching `Update` on a MonoBehaviour and modifying fields in the postfix is a reliable workaround.

Requires initializing Il2CppInterop's Harmony support first:

```csharp
var asm = Assembly.Load("Il2CppInterop.HarmonySupport");
var componentType = asm.GetType("Il2CppInterop.HarmonySupport.HarmonySupportComponent");
var component = Activator.CreateInstance(componentType);
componentType.GetMethod("Start").Invoke(component, null);
```

Then use Harmony normally. Note: the `HarmonySupportComponent` is internal, so reflection is required.

### Known limitations

- **No ClassInjector** — `ClassInjector.RegisterTypeInIl2Cpp` crashes on macOS because `InjectorHelpers` needs `Process.Modules` to list loaded dylibs (it doesn't on macOS). This means you cannot inject custom MonoBehaviours or other IL2CPP types.
- **No custom UI components** — without ClassInjector, you can't create new Unity UI components. Use IMGUI (`OnGUI`) by Harmony-patching an existing MonoBehaviour's `OnGUI` method, or modify existing UI elements.
- **Dobby crashes under Rosetta** — ARM pointer authentication invalidates detoured function pointers. Use Funchook instead (`DetourProviderType = Funchook` in BepInEx config).
- **xref scanning fails on Mach-O** — `ScanMethodRefs = false` is required in BepInEx config.

### Important: handle missing interop gracefully

On first run, interop assemblies don't exist yet. If your mod references game types (e.g. `PlayerTimers`), the JIT will throw `FileNotFoundException` before your code runs. Use `[MethodImpl(MethodImplOptions.NoInlining)]` on a separate method so the exception is catchable:

```csharp
public static void Init()
{
    try { DoWork(); }
    catch (FileNotFoundException) { /* first run, interop not generated yet */ }
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void DoWork() { /* reference game types here */ }
```

### Exploring game types

```bash
dotnet tool install -g ilspycmd
ilspycmd -l c "BepInEx/interop/Assembly-CSharp.dll" | grep -i "SearchTerm"
ilspycmd -t "ClassName" "BepInEx/interop/Assembly-CSharp.dll"
```

### Logging

- `Console.Error.WriteLine()` goes to Player.log
- Check `U6INJECT_VERBOSE` env var for dev-mode gating

## Building

### macOS

```bash
# Injector (requires Xcode CLI tools)
cd injector && make && cd ..

# Plugins (requires .NET 6+ SDK x64)
cd plugin-timer && dotnet build -c Release && cd ..
cd plugin-gamelog && dotnet build -c Release && cd ..
cp plugin-timer/bin/Release/net6.0/TSTimerMod.dll BepInEx/plugins/
cp plugin-gamelog/bin/Release/net6.0/TSGameLog.dll BepInEx/plugins/

# Deploy to game directory
./deploy.sh

# Package release zip (requires BepInEx extracted here)
./build-release.sh
```

### Windows

Requires .NET 6+ SDK. BepInEx core DLLs must be in `BepInEx/core/` and interop DLLs in `interop/` (generated on first game launch with BepInEx installed).

```bash
# Build all plugins (TSModLoader + mods)
build-win.bat

# Deploy to game directory
deploy-win.bat

# If interop DLLs are missing, install BepInEx first, launch game once, then:
copy-interop.bat
```

TSModLoader (`plugin-loader/`) is Windows-only — it's a BepInEx plugin that loads DirectLoad mods via chainloader. Not needed on macOS where u6inject handles mod loading natively.

## BepInEx Config Requirements

These are enforced by the launch script every run:
- `DetourProviderType = Funchook` — Dobby crashes under Rosetta
- `ScanMethodRefs = false` — xref scanning fails on Mach-O binaries

## Testing

Launch via Steam with launch option pointing to `run_bepinex_u6.sh`. Add `--dev` before `%command%` for verbose logging. Check Player.log for `[u6inject]`, `[TSTimerMod]`, and `[TSGameLog]` messages.

First launch generates interop assemblies (1-2 min). Second launch activates mods. Tested on M1 and M3 Apple Silicon.

## Future Work

- **Custom detour provider** — a `RosettaDetourProvider` using inline patching (like u6inject) could replace Dobby/Funchook for `InjectorHelpers.Setup()` hooks, potentially enabling `ClassInjector` on macOS. Prototype exists on `experiment/harmony-direct` branch. The blocker is that `InjectorHelpers.FindTargetMethod()` returns wrong addresses for `Class::GetFieldDefaultValue` under Rosetta, causing crashes when the detour is applied.
- **Windows support** — ✅ Done. Doorstop IAT hooking works on Windows with Unity 6. TSModLoader bridges BepInEx chainloader to DirectLoad mods. Requires BepInEx 6.0.0 bleeding-edge build 755+ (pre.2 has outdated Cpp2IL that doesn't support metadata v31).
- **IMGUI mod menu** — `TwilightStruggle.OnGUI` can be Harmony-patched to draw an in-game IMGUI menu. Works during gameplay but not on the main menu (TwilightStruggle MonoBehaviour only exists in-game).
