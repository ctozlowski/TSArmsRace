using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace TSModLoader;

/// <summary>
/// BepInEx plugin that loads DirectLoad mods on Windows.
/// On macOS, u6inject handles this natively. On Windows, standard BepInEx
/// chainloader works, so this plugin bridges the gap by scanning for
/// DLLs with a DirectLoad.Init() entry point — the same convention
/// used by u6inject.
/// </summary>
[BepInPlugin("com.tsarmsrace.modloader", "TSModLoader", "1.0.0")]
public class TSModLoader : BasePlugin
{
    public override void Load()
    {
        var pluginDir = Path.Combine(Paths.BepInExRootPath, "plugins");

        // Set U6INJECT_MOD_DIR so mods can find mods.cfg the same way as on macOS
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("U6INJECT_MOD_DIR")))
            Environment.SetEnvironmentVariable("U6INJECT_MOD_DIR", pluginDir);
        var cfgPath = Path.Combine(pluginDir, "mods.cfg");

        // Read disabled mods from config
        var disabled = new System.Collections.Generic.HashSet<string>(
            StringComparer.OrdinalIgnoreCase);
        if (File.Exists(cfgPath))
        {
            foreach (var rawLine in File.ReadAllLines(cfgPath))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var eq = line.IndexOf('=');
                if (eq < 0) continue;
                var key = line.Substring(0, eq).Trim();
                var val = line.Substring(eq + 1).Trim();
                if (val.Equals("false", StringComparison.OrdinalIgnoreCase))
                    disabled.Add(key);
            }
        }

        // Scan plugin DLLs for DirectLoad.Init()
        if (!Directory.Exists(pluginDir)) return;

        foreach (var dll in Directory.GetFiles(pluginDir, "*.dll"))
        {
            var asmName = Path.GetFileNameWithoutExtension(dll);

            // Don't try to load ourselves
            if (asmName.Equals("TSModLoader", StringComparison.OrdinalIgnoreCase))
                continue;

            if (disabled.Contains(asmName))
            {
                Log.LogInfo($"Skipping disabled mod: {asmName}");
                continue;
            }

            try
            {
                var asm = Assembly.LoadFrom(dll);
                var typeName = $"{asmName}.DirectLoad";
                var type = asm.GetType(typeName);
                if (type == null) continue;

                var method = type.GetMethod("Init",
                    BindingFlags.Public | BindingFlags.Static);
                if (method == null) continue;

                Log.LogInfo($"Loading mod: {asmName}");
                method.Invoke(null, null);
                Log.LogInfo($"Mod {asmName} loaded successfully");
            }
            catch (Exception ex)
            {
                Log.LogError($"Failed to load mod {asmName}: {ex.Message}");
            }
        }
    }
}
