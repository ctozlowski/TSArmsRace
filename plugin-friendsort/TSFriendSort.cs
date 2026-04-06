using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TSFriendSort;

public static class DirectLoad
{
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSFriendSort] {msg}");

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
            var val = parts[1].Trim().ToLower();

            if (key == "friends_sort")
                FriendSortPatch.SortBy = val;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PatchGame()
    {
        var harmony = new Harmony("com.tsarmsrace.friendsort");

        harmony.Patch(
            typeof(UIC_FriendsList).GetMethod("BuildFriendList",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            postfix: new HarmonyMethod(typeof(FriendSortPatch).GetMethod("BuildFriendListPostfix")));

        LogAlways($"Friends list sort: {FriendSortPatch.SortBy}");
    }
}

public static class FriendSortPatch
{
    /// <summary>
    /// Sort order: "alpha" for alphabetical, "rating" for ELO (game default)
    /// </summary>
    public static string SortBy = "alpha";

    public static void BuildFriendListPostfix(UIC_FriendsList __instance)
    {
        try
        {
            if (SortBy == "rating") return; // default behavior, no change

            var slots = __instance.m_friendSlots;
            if (slots == null || slots.Count <= 1) return;

            // Collect slots with their sort key
            var sortable = new List<(int index, string name, UIP_FriendSlot slot)>();
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;

                var friendData = slot.m_FriendData;
                string name = friendData?.displayName ?? "";

                sortable.Add((i, name, slot));
            }

            // Sort alphabetically (case-insensitive)
            sortable.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));

            // Reorder the GameObjects by setting sibling index
            for (int i = 0; i < sortable.Count; i++)
            {
                sortable[i].slot.transform.SetSiblingIndex(i);
            }

            Console.Error.WriteLine($"[TSFriendSort] Sorted {sortable.Count} friends alphabetically");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TSFriendSort] Error: {ex.Message}");
        }
    }
}
