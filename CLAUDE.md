# TSArmsRace — Developer Guide

## What This Is

A modding framework for Twilight Struggle (Steam, macOS) running Unity 6 with IL2CPP. The standard modding tool (UnityDoorstop 4.5.0) can't hook Unity 6 because UnityPlayer no longer statically links to GameAssembly. We wrote a custom injector to work around this.

## Architecture

### Injection chain

1. **Steam** launches `run_bepinex_u6.sh` via launch options
2. **Launch script** sets env vars, creates symlinks, forces Rosetta (x86_64), injects `libu6inject.dylib` via `DYLD_INSERT_LIBRARIES`
3. **u6inject** (`injector/u6inject.c`) uses `_dyld_register_func_for_add_image` to detect when `GameAssembly.dylib` loads, then inline-patches `il2cpp_init` with a trampoline
4. When `il2cpp_init` is called, u6inject bootstraps **CoreCLR** and invokes **BepInEx** (`Doorstop.Entrypoint.Start()`)
5. After BepInEx, u6inject scans `BepInEx/plugins/` for `.dll` files and calls `DirectLoad.Init()` on each

### Why not stock BepInEx?

- **UnityDoorstop** hooks `dlsym` in UnityPlayer's PLT. Unity 6 doesn't import `il2cpp_init` via PLT anymore — it uses `dlopen`/`dlsym` at runtime. Doorstop scans the memory map and finds nothing.
- **DYLD_INTERPOSE** can't intercept `dlsym`/`dlopen` — they're dyld internals.
- **BepInEx chainloader** needs Dobby (native hooking library) which crashes under Rosetta on universal binaries. We use `DetourProviderType = Funchook` but funchook isn't bundled, so the chainloader can't hook `il2cpp_runtime_invoke`. That's why we load plugins directly from u6inject instead of through the chainloader.

### Platform detection quirk

BepInEx under Rosetta sometimes detects "Linux 64-bit" (M1) and sometimes "macOS" (M3). The launch script creates symlinks at ALL locations BepInEx might look:
- `Contents/MacOS/` — for Linux detection (GameAssembly.so, TwilightStruggle_Data)
- Game root — for macOS detection (GameAssembly.dylib, TwilightStruggle_Data)

### Key paths

- Game: `~/Library/Application Support/Steam/steamapps/common/Twilight Struggle/`
- Game data: `.app/Contents/Resources/Data/` (NOT next to exe like Windows)
- GameAssembly: `.app/Contents/Frameworks/GameAssembly.dylib` (NOT next to exe)
- Player.log: `~/Library/Logs/Playdek/TwilightStruggle/Player.log`
- BepInEx log: `<game_dir>/BepInEx/LogOutput.log`
- Preloader crash logs: `.app/Contents/MacOS/preloader_*.log`
- Interop assemblies: `<game_dir>/BepInEx/interop/` (generated on first run)

## Writing Mods

Mods are `.dll` files in `BepInEx/plugins/`. They are NOT standard BepInEx plugins (chainloader is broken). Instead, each mod needs:

```csharp
namespace YourModName;
public static class DirectLoad
{
    public static void Init() { /* your code */ }
}
```

u6inject calls this directly. You have full access to IL2CPP game types via interop assemblies.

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

```bash
# Injector (requires Xcode CLI tools)
cd injector && make && cd ..

# Plugin (requires .NET 6+ SDK x64)
cd plugin && dotnet build -c Release && cd ..
cp plugin/bin/Release/net6.0/TSTimerMod.dll BepInEx/plugins/

# Deploy to game directory
./deploy.sh

# Package release zip (requires BepInEx extracted here)
./build-release.sh
```

## BepInEx Config Requirements

These are enforced by the launch script every run:
- `DetourProviderType = Funchook` — Dobby crashes under Rosetta
- `ScanMethodRefs = false` — xref scanning fails on Mach-O binaries

## Testing

Launch via Steam with launch option pointing to `run_bepinex_u6.sh`. Add `--dev` before `%command%` for verbose logging. Check Player.log for `[u6inject]` and `[TSTimerMod]` messages.

First launch generates interop assemblies (1-2 min). Second launch activates mods. Tested on M1 and M3 Apple Silicon.
