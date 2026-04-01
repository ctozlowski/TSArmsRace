using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TSLobbyFilter;

public static class DirectLoad
{
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSLobbyFilter] {msg}");

    public static void Init()
    {
        try
        {
            InitHarmonySupport();
            FilterConfig.Load();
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
        var harmony = new Harmony("com.tsarmsrace.lobbyfilter");

        // Patch SetData on game slots — after each slot gets data, check if it should be hidden.
        // Only take __instance, not the struct param (Harmony IL2CPP chokes on struct params)
        // Patch BuildAvailableGameList on UI_OnlineFindGame — fires when "Find Games" populates
        harmony.Patch(
            typeof(UI_OnlineFindGame).GetMethod("BuildAvailableGameList",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            postfix: new HarmonyMethod(typeof(LobbyFilterPatch).GetMethod("BuildListPostfix")));

        LogAlways($"Lobby filter active (hide_offline={FilterConfig.HideOfflineCreatorGames}, {FilterConfig.BlockedPlayers.Count} blocked players)");
    }
}

/// <summary>
/// Config loaded from BepInEx/plugins/lobby_filter.cfg
/// </summary>
public static class FilterConfig
{
    public static bool HideOfflineCreatorGames = true;
    public static List<string> BlockedPlayers = new List<string>();

    public static void Load()
    {
        // Read from mods.cfg (same file as mod enable/disable)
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

            switch (key)
            {
                case "lobby_hide_offline":
                    HideOfflineCreatorGames = val.ToLower() == "true";
                    break;
                case "lobby_blocked_players":
                    BlockedPlayers.Clear();
                    foreach (var name in val.Split(','))
                    {
                        var trimmed = name.Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                            BlockedPlayers.Add(trimmed);
                    }
                    break;
            }
        }

        Console.Error.WriteLine($"[TSLobbyFilter] Config: hide_offline={HideOfflineCreatorGames}, blocked={BlockedPlayers.Count} players");
    }
}

/// <summary>
/// After each game slot gets its data, check if it should be hidden.
/// We only use __instance (not the struct param) to avoid Harmony IL2CPP issues.
/// </summary>
public static class LobbyFilterPatch
{
    public static void BuildListPostfix(UI_OnlineFindGame __instance)
    {
        try
        {
            var slots = __instance.m_gameSlots;
            if (slots == null) return;

            int hidden = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot == null || !slot.gameObject.activeSelf) continue;

                // Get player info
                var infoObjs = slot.m_playerInfoGameObjects;
                string playerName = "";
                bool isOffline = false;
                if (infoObjs != null && infoObjs.Count > 0)
                {
                    var info = infoObjs[0];
                    if (info != null)
                    {
                        playerName = info.m_playerText?.text ?? "";
                        isOffline = info.m_playerStatusOffline != null &&
                                    info.m_playerStatusOffline.activeSelf;
                    }
                }

                string reason = null;

                // Filter: hide offline creator games
                if (FilterConfig.HideOfflineCreatorGames && isOffline)
                    reason = $"offline ({playerName})";

                // Filter: blocked players
                if (reason == null && FilterConfig.BlockedPlayers.Count > 0)
                {
                    foreach (var blocked in FilterConfig.BlockedPlayers)
                    {
                        if (playerName == blocked)
                        {
                            reason = $"blocked ({playerName})";
                            break;
                        }
                    }
                }

                if (reason != null)
                {
                    slot.gameObject.SetActive(false);
                    hidden++;
                    Console.Error.WriteLine($"[TSLobbyFilter] Hidden game {slot.m_GameID}: {reason}");
                }
            }

            if (hidden > 0)
                Console.Error.WriteLine($"[TSLobbyFilter] Filtered {hidden} games");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TSLobbyFilter] Error: {ex.Message}");
        }
    }
}
