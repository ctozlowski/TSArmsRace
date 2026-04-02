using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TSAnimSpeed;

public static class DirectLoad
{
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSAnimSpeed] {msg}");

    public static void Init()
    {
        try
        {
            InitHarmonySupport();
            LoadConfig();
            PatchGame();
        }
        catch (FileNotFoundException ex)
        {
            LogAlways($"Interop not ready yet — restart to activate ({ex.FileName})");
        }
        catch (Exception ex)
        {
            LogAlways($"ERROR: {ex.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void InitHarmonySupport()
    {
        var asm = Assembly.Load("Il2CppInterop.HarmonySupport");
        var componentType = asm.GetType("Il2CppInterop.HarmonySupport.HarmonySupportComponent");
        var component = Activator.CreateInstance(componentType);
        componentType.GetMethod("Start").Invoke(component, null);
    }

    static void LoadConfig()
    {
        var pluginsDir = Environment.GetEnvironmentVariable("U6INJECT_MOD_DIR");
        if (string.IsNullOrEmpty(pluginsDir)) return;

        var cfgPath = Path.Combine(pluginsDir, "mods.cfg");
        if (!File.Exists(cfgPath)) return;

        foreach (var line in File.ReadAllLines(cfgPath))
        {
            if (line.StartsWith("#") || !line.Contains("=")) continue;
            var parts = line.Split('=', 2);
            var key = parts[0].Trim();
            var val = parts[1].Trim();

            if (key == "animation_speed" && float.TryParse(val,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var speed))
            {
                AnimSpeedPatch.SpeedMultiplier = Math.Max(0.1f, speed);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PatchGame()
    {
        var harmony = new Harmony("com.tsarmsrace.animspeed");

        // Patch Update — runs every frame on every AnimateObject.
        // We check and fix m_optionScalar and m_PauseAtAnimationDestination each frame.
        harmony.Patch(
            typeof(AnimateObject).GetMethod("Update",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            postfix: new HarmonyMethod(typeof(AnimSpeedPatch).GetMethod("UpdatePostfix")));

        LogAlways($"Animation speed: {AnimSpeedPatch.SpeedMultiplier}x");
    }
}

public static class AnimSpeedPatch
{
    public static float SpeedMultiplier = 5.0f;
    static float _baseScalar = -1f;
    static bool _logged = false;

    public static void UpdatePostfix(AnimateObject __instance)
    {
        try
        {
            if (SpeedMultiplier <= 0 || SpeedMultiplier == 1.0f) return;

            float current = __instance.m_optionScalar;

            // Capture the base scalar once (what the game sets it to)
            if (_baseScalar < 0 && current > 0)
            {
                _baseScalar = current;
                Console.Error.WriteLine($"[TSAnimSpeed] Base scalar: {_baseScalar}");
            }

            // Force scalar to base / multiplier every frame
            if (_baseScalar > 0)
            {
                float target = _baseScalar / SpeedMultiplier;
                __instance.m_optionScalar = target;

                if (!_logged)
                {
                    Console.Error.WriteLine($"[TSAnimSpeed] Scalar: {_baseScalar} -> {target} ({SpeedMultiplier}x)");
                    _logged = true;
                }
            }

            // Reduce pause
            float pause = __instance.m_PauseAtAnimationDestination;
            if (pause > 0.05f)
                __instance.m_PauseAtAnimationDestination = Math.Max(0.05f, pause / SpeedMultiplier);
        }
        catch { }
    }
}
