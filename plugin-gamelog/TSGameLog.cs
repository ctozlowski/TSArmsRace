using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TSGameLog;

public static class DirectLoad
{
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSGameLog] {msg}");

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
        var logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            "Twilight Struggle");
        Directory.CreateDirectory(logDir);
        GameLogPatch.LogDir = logDir;

        var harmony = new Harmony("com.tsarmsrace.gamelog");
        harmony.Patch(
            typeof(GameLog).GetMethod("UpdateGameLog",
                BindingFlags.Public | BindingFlags.Instance),
            postfix: new HarmonyMethod(typeof(GameLogPatch).GetMethod("Postfix")));

        LogAlways($"Game log writer active — {logDir}");
    }
}

public static class GameLogPatch
{
    public static string LogDir;

    public static void Postfix(GameLog __instance)
    {
        try { WriteLog(__instance); }
        catch (Exception ex) { Console.Error.WriteLine($"[TSGameLog] {ex.Message}"); }
    }

    static void WriteLog(GameLog gameLog)
    {
        var items = gameLog.m_logItemList;
        if (items == null || items.Count == 0) return;

        uint gameID = 0;
        try { gameID = TwilightLib.GetCurrentGameID(); } catch { }

        var logFile = Path.Combine(LogDir, $"{gameID}.txt");
        using var writer = new StreamWriter(logFile, append: false);

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null) continue;

            var parts = new List<string>();
            if (item.isTurnRoot)
                parts.Add($"=== Turn {item.turnNumber} ===");

            var n = item.m_LogItemName;
            if (n != null && !string.IsNullOrEmpty(n.text)) parts.Add(n.text);
            var d = item.m_LogItemDesc;
            if (d != null && !string.IsNullOrEmpty(d.text)) parts.Add(d.text);
            var t = item.m_LogItemDetail;
            if (t != null && !string.IsNullOrEmpty(t.text)) parts.Add(t.text);

            if (parts.Count > 0)
                writer.WriteLine(string.Join(": ", parts));

            var children = item.m_logItemChildren;
            if (children == null) continue;
            for (int j = 0; j < children.Count; j++)
            {
                var c = children[j];
                if (c == null) continue;
                var cp = new List<string>();
                var cn = c.m_LogItemName;
                if (cn != null && !string.IsNullOrEmpty(cn.text)) cp.Add(cn.text);
                var cd = c.m_LogItemDesc;
                if (cd != null && !string.IsNullOrEmpty(cd.text)) cp.Add(cd.text);
                var ct = c.m_LogItemDetail;
                if (ct != null && !string.IsNullOrEmpty(ct.text)) cp.Add(ct.text);
                if (cp.Count > 0)
                    writer.WriteLine("  " + string.Join(": ", cp));
            }
        }
    }
}
