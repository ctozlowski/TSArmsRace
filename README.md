# TSArmsRace

A modding framework for [Twilight Struggle](https://store.steampowered.com/app/406290/Twilight_Struggle/) (Steam) on Unity 6 / IL2CPP.

Inspired by [TSEspionage](https://github.com/xelrach/TSEspionage), which modded the game when it shipped managed DLLs. Playdek escalated from modder-friendly .NET assemblies to IL2CPP — compiling all game code to native binaries. So we escalated right back.

### Included Mods

- **Extended Timers** — Adds 20, 30, and 60 minute timer options to game creation. The stock game starts at 45 minutes.
- **Game Log Writer** — Writes game logs to `~/Desktop/Twilight Struggle/{gameID}.txt` after each action.
- **Full Map View** — Lets you zoom out further to see the entire map at once. Also reduces scroll sensitivity for finer zoom control.
- **Lobby Filter** — Hides games from offline players in Find Games. Optionally block specific players.
- **Animation Speed** — Configurable animation speed multiplier. Default 5x on top of the in-game speed setting.

## Platform Support

| Platform | Status |
|----------|--------|
| **macOS** (Apple Silicon & Intel) | Supported (tested on M1 & M3) |
| **Windows** (x64) | Supported |

## Install (Windows)

### 1. Download

Download `TSArmsRace-windows.zip` from the [latest release](../../releases/latest).

### 2. Extract into game folder

In Steam, right-click **Twilight Struggle** → **Manage** → **Browse Local Files**. Extract the zip contents into that folder. You should see `winhttp.dll`, `doorstop_config.ini`, `BepInEx/`, and `dotnet/` alongside `TwilightStruggle.exe`.

### 3. Play

Launch Twilight Struggle from Steam normally — no special launch options needed on Windows.

The **first launch** takes 1-2 minutes while support files are generated. The game may appear frozen — don't close it.

**You may need to launch the game twice** — the first run generates support files, the second run activates mods.

### 4. Configure mods

Edit `BepInEx\plugins\mods.cfg` to enable or disable individual mods:

```
TSTimerMod=true
TSGameLog=true
```

Set a mod to `false` and relaunch to disable it.

### 5. Disable the BepInEx console (optional)

If a console window opens alongside the game, edit `BepInEx\config\BepInEx.cfg` and set `Enabled = false` under `[Logging.Console]`.

## Install (macOS)

### 1. Download

Download `TSArmsRace-macos.zip` from the [latest release](../../releases/latest).

### 2. Extract into game folder

In Steam, right-click **Twilight Struggle** → **Manage** → **Browse Local Files**. This opens the game folder (the `Library` folder is hidden by default in Finder, so this is the easiest way to find it).

Extract the zip contents into that folder. You should see `libu6inject.dylib`, `run_bepinex_u6.sh`, `BepInEx/`, and `dotnet/` alongside `TwilightStruggle.app`.

### 3. Set Steam launch option

Right-click **Twilight Struggle** in Steam → **Properties** → **General** → **Launch Options**:

```
"/Users/YOUR_USERNAME/Library/Application Support/Steam/steamapps/common/Twilight Struggle/run_bepinex_u6.sh" %command%
```

Replace `YOUR_USERNAME` with your macOS username (run `whoami` in Terminal if unsure).

### 4. Play

The **first launch** takes 1-2 minutes while support files are generated. The game may appear frozen — don't close it.

**You may need to launch the game twice** — the first run generates support files, the second run activates mods.

### 5. Configure mods

Edit `BepInEx/plugins/mods.cfg` to enable or disable individual mods:

```
TSTimerMod=true
TSGameLog=true
TSFullMap=true
TSLobbyFilter=true
TSAnimSpeed=true

# Animation speed multiplier (1 = normal, 5 = 5x speed)
animation_speed=5

# Lobby Filter settings
lobby_hide_offline=true
lobby_blocked_players=PlayerOne, SomeGuy123
```

Set a mod to `false` and relaunch to disable it.

## Animation Speed

Speeds up card movements, influence placement, and pauses between actions. The multiplier is applied on top of whatever in-game speed setting you have (Slow/Medium/Fast). Set `animation_speed=1` to disable the effect, or higher values for faster animations.

## Lobby Filter

When enabled, the Find Games list hides:
- Games created by **offline players** (configurable via `lobby_hide_offline`)
- Games from **blocked players** (configurable via `lobby_blocked_players`)

Blocked players are comma-separated, exact match, case-sensitive.

## Game Logs

When enabled, game logs are written to `~/Desktop/Twilight Struggle/` with the game ID as the filename (e.g., `12345.txt`). Logs are overwritten each time the in-game log updates, so they always contain the complete game history.

## Uninstall

**Windows:** Delete from the game folder: `winhttp.dll`, `doorstop_config.ini`, `BepInEx/`, `dotnet/`.

**macOS:** Clear the Steam launch options, then delete: `libu6inject.dylib`, `run_bepinex_u6.sh`, `BepInEx/`, `dotnet/`.

## How It Works

Twilight Struggle uses **Unity 6 with IL2CPP**. The standard modding injector ([UnityDoorstop](https://github.com/NeighTools/UnityDoorstop)) can't hook Unity 6 on macOS because Unity changed how it loads the game runtime.

**u6inject** works around this by detecting when `GameAssembly.dylib` loads and patching `il2cpp_init` at runtime. It bootstraps [BepInEx](https://github.com/BepInEx/BepInEx) and loads mod plugins directly.

We also bundle [funchook](https://github.com/kubo/funchook) (GPL-2.0 with linking exception) as the native hooking library, enabling [Harmony](https://github.com/pardeike/Harmony) patches on IL2CPP game methods.

### Why not stock BepInEx?

- **UnityDoorstop** hooks `il2cpp_init` via PLT patching on UnityPlayer. Unity 6 doesn't import `il2cpp_init` via PLT anymore — it uses `dlopen`/`dlsym` at runtime.
- **BepInEx chainloader** needs a native hooking library (Dobby/Funchook) to hook `il2cpp_runtime_invoke`. Dobby crashes under Rosetta on universal binaries. We bundle Funchook to solve this.
- **Il2CppInterop's `InjectorHelpers`** crashes on macOS because `Process.Modules` only returns the main executable, not loaded dylibs. This is a [known issue](https://github.com/bepinex/il2cppinterop/issues/206).

## Writing Your Own Mods

Add `.dll` files to `BepInEx/plugins/` and add an entry to `mods.cfg`. Each mod needs this entry point:

```csharp
namespace YourModName;

public static class DirectLoad
{
    public static void Init()
    {
        // Access game types via IL2CPP interop assemblies in BepInEx/interop/
        // Console.Error.WriteLine() logs to Player.log
    }
}
```

### Harmony patches

Harmony works for patching IL2CPP game methods. Initialize Il2CppInterop's Harmony support first:

```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

[MethodImpl(MethodImplOptions.NoInlining)]
static void InitHarmonySupport()
{
    var asm = Assembly.Load("Il2CppInterop.HarmonySupport");
    var componentType = asm.GetType("Il2CppInterop.HarmonySupport.HarmonySupportComponent");
    var component = Activator.CreateInstance(componentType);
    componentType.GetMethod("Start").Invoke(component, null);
}
```

Then patch methods normally:

```csharp
var harmony = new Harmony("com.yourmod.id");
harmony.Patch(typeof(SomeGameClass).GetMethod("SomeMethod"),
    postfix: new HarmonyMethod(typeof(YourPatch).GetMethod("Postfix")));
```

### Exploring game types

```bash
dotnet tool install -g ilspycmd
ilspycmd -l c "BepInEx/interop/Assembly-CSharp.dll" | grep -i "SearchTerm"
ilspycmd -t "ClassName" "BepInEx/interop/Assembly-CSharp.dll"
```

### Important: handle missing interop gracefully

On first run, interop assemblies don't exist yet. Use `[MethodImpl(MethodImplOptions.NoInlining)]` on methods that reference game types so the `FileNotFoundException` is catchable:

```csharp
public static void Init()
{
    try { DoWork(); }
    catch (FileNotFoundException) { /* first run */ }
}

[MethodImpl(MethodImplOptions.NoInlining)]
static void DoWork() { /* reference game types here */ }
```

## Building from Source

### macOS

Requires Xcode Command Line Tools and .NET 6+ SDK (x64).

```bash
# Build injector
cd injector && make && cd ..

# Build plugins
cd plugin-timer && dotnet build -c Release && cd ..
cd plugin-gamelog && dotnet build -c Release && cd ..

# Copy plugins
cp plugin-timer/bin/Release/net6.0/TSTimerMod.dll BepInEx/plugins/
cp plugin-gamelog/bin/Release/net6.0/TSGameLog.dll BepInEx/plugins/

# Package a release zip (requires BepInEx extracted in this directory)
./build-release.sh
```

### Windows

Requires .NET 6+ SDK. Download [BepInEx Unity IL2CPP win-x64 bleeding-edge build 755+](https://builds.bepinex.dev/projects/bepinex_be) and extract to `bepinex-win-staging/`.

```batch
build-win.bat
deploy-win.bat
```

On first setup, interop DLLs must be generated by launching the game once with BepInEx installed, then run `copy-interop.bat` to copy them back for building mods.

## Troubleshooting

| Problem | Solution |
|---------|----------|
| Game crashes on startup | Launch again — the launch script auto-fixes BepInEx config on each run |
| No timer changes | Check `~/Library/Logs/Playdek/TwilightStruggle/Player.log` for `[TSTimerMod]` messages |
| Game logs not writing | Check Player.log for `[TSGameLog]` — ensure `TSGameLog=true` in `mods.cfg` |
| Game crashes when changing resolution | Known issue on macOS — change resolution before enabling mods, or restart the game after changing |
| Lobby filter not working | Ensure you're in Find Games (not the main lobby). Check Player.log for `[TSLobbyFilter]` messages |
| Double-click required | Known intermittent issue — Funchook's `il2cpp_runtime_invoke` hook can occasionally interfere with input. Restarting the game usually resolves it |
| First run hangs for >5 min | Kill and relaunch — interop generation occasionally stalls |

## Updating

Download the latest release zip and extract it into the game folder, overwriting existing files. Your `mods.cfg` won't be overwritten since it's only included in fresh installs — your settings are preserved.

If you have issues after updating, delete `BepInEx/cache/` and `BepInEx/interop/` to force regeneration on next launch.

## License

MIT (mod code and u6inject). Funchook is [GPL-2.0 with linking exception](https://github.com/kubo/funchook/blob/master/LICENSE).
