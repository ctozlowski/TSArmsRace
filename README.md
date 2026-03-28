# TSArmsRace

A modding framework for [Twilight Struggle](https://store.steampowered.com/app/406290/Twilight_Struggle/) (Steam) on Unity 6 / IL2CPP.

Inspired by [TSEspionage](https://github.com/xelrach/TSEspionage), which modded the game when it shipped managed DLLs. Playdek escalated from modder-friendly .NET assemblies to IL2CPP — compiling all game code to native binaries. So we escalated right back.

### Included Mods

- **Extended Timers** — Adds 20, 30, and 60 minute timer options to game creation. The stock game starts at 45 minutes.

## Platform Support

| Platform | Status |
|----------|--------|
| **macOS** (Apple Silicon & Intel) | Supported (tested on M1 & M3) |
| **Windows** | Coming soon |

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

Replace `YOUR_USERNAME` with your macOS username. If you're not sure, open Terminal and run `whoami`.

### 4. Play

The **first launch** takes 1-2 minutes while support files are generated. The game may appear frozen — don't close it.

**You may need to launch the game twice** — the first run generates support files, the second run activates the mod.

After that, create a game and cycle through the timer options — you'll see **20 min**, **30 min**, **45 min**, **60 min**, and the rest.

## Uninstall

Clear the Steam launch options. The game runs vanilla without any mods.

To fully remove mod files, delete from the game folder: `libu6inject.dylib`, `run_bepinex_u6.sh`, `BepInEx/`, `dotnet/`.

## How It Works

Twilight Struggle uses **Unity 6 with IL2CPP**. The standard modding injector ([UnityDoorstop](https://github.com/NeighTools/UnityDoorstop)) can't hook Unity 6 on macOS because Unity changed how it loads the game runtime.

**u6inject** works around this by detecting when `GameAssembly.dylib` loads and patching `il2cpp_init` at runtime. It bootstraps [BepInEx](https://github.com/BepInEx/BepInEx) and loads mod plugins directly.

The timer mod replaces two static arrays (`PlayerTimers.s_playerTimerOptions` and `s_playerTimerText`) with expanded versions that include shorter timer values.

## Writing Your Own Mods

Add `.dll` files to `BepInEx/plugins/`. Each mod needs this entry point:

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

Explore game types with [ILSpy](https://github.com/icsharpcode/ILSpy):

```bash
dotnet tool install -g ilspycmd
ilspycmd -l c "BepInEx/interop/Assembly-CSharp.dll" | grep -i "SearchTerm"
ilspycmd -t "ClassName" "BepInEx/interop/Assembly-CSharp.dll"
```

## Building from Source

Requires Xcode Command Line Tools and .NET 6+ SDK (x64).

```bash
# Build injector
cd injector && make && cd ..

# Build plugin
cd plugin && dotnet build -c Release && cd ..

# Copy plugin to plugins directory
cp plugin/bin/Release/net6.0/TSTimerMod.dll BepInEx/plugins/

# Package a release zip (requires BepInEx extracted in this directory)
./build-release.sh
```

## Troubleshooting

| Problem | Solution |
|---------|----------|
| Game crashes on startup | Launch again — the launch script auto-fixes BepInEx config on each run |
| No timer changes | Check `~/Library/Logs/Playdek/TwilightStruggle/Player.log` for `[TSTimerMod]` messages |
| First run hangs for >5 min | Kill and relaunch — interop generation occasionally stalls |

## License

MIT
