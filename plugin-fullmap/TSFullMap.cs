using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TSFullMap;

public static class DirectLoad
{
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSFullMap] {msg}");

    public static void Init()
    {
        try
        {
            InitHarmonySupport();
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

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PatchGame()
    {
        var harmony = new Harmony("com.tsarmsrace.fullmap");

        // Patch PinchZoomMap.Start to expand zoom limits
        harmony.Patch(
            typeof(PinchZoomMap).GetMethod("Start",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            postfix: new HarmonyMethod(typeof(ZoomPatch).GetMethod("StartPostfix")));

        // Patch TransformMap.CheckPosition to skip clamping when zoomed out
        harmony.Patch(
            typeof(TransformMap).GetMethod("CheckPosition",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            prefix: new HarmonyMethod(typeof(ZoomPatch).GetMethod("CheckPositionPrefix")));

        LogAlways("Full map zoom enabled");
    }
}

public static class ZoomPatch
{
    static float _originalMaxOrtho;
    static float _originalMaxFOV;
    static float ZoomMultiplier = 1.25f;

    public static void StartPostfix(PinchZoomMap __instance)
    {
        try
        {
            _originalMaxOrtho = __instance.maxOrthoSize;
            _originalMaxFOV = __instance.maxPerspectiveFOV;

            __instance.maxOrthoSize *= ZoomMultiplier;
            __instance.maxPerspectiveFOV *= ZoomMultiplier;
            __instance.orthoZoomSpeed_scrollwheel *= 0.25f;
            __instance.perspectiveZoomSpeed_scrollwheel *= 0.25f;

            // Set camera background to map ocean color (prevents pink when zoomed past edge)
            var cam = __instance.m_mapCamera;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.67f, 0.72f, 0.75f, 1f);
            }

            Console.Error.WriteLine($"[TSFullMap] Zoom: ortho {_originalMaxOrtho} -> {__instance.maxOrthoSize}, fov {_originalMaxFOV} -> {__instance.maxPerspectiveFOV}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TSFullMap] Error: {ex.Message}");
        }
    }

    /// <summary>
    /// Skip camera position clamping when zoomed out past the original max.
    /// This prevents the oscillation/flickering that happens when CheckPosition
    /// tries to snap the camera back into the original bounds every frame.
    /// </summary>
    public static bool CheckPositionPrefix(TransformMap __instance)
    {
        try
        {
            var cam = __instance.m_camera;
            if (cam == null) return true; // let original run

            if (cam.orthographic)
            {
                if (cam.orthographicSize > _originalMaxOrtho)
                    return false; // skip clamping when in extended zoom
            }
            else
            {
                if (cam.fieldOfView > _originalMaxFOV)
                    return false; // skip clamping when in extended zoom
            }
        }
        catch { }

        return true; // normal zoom — let original clamping run
    }
}
