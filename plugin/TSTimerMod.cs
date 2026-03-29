using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace TSTimerMod;

public static class DirectLoad
{
    static bool Verbose => Environment.GetEnvironmentVariable("U6INJECT_VERBOSE") != null;
    static void Log(string msg) { if (Verbose) Console.Error.WriteLine($"[TSTimerMod] {msg}"); }
    static void LogAlways(string msg) => Console.Error.WriteLine($"[TSTimerMod] {msg}");

    public static void Init()
    {
        try
        {
            // Call PatchTimers in a separate method so that if Assembly-CSharp
            // hasn't been generated yet (first run), the FileNotFoundException
            // is caught here rather than crashing the process.
            PatchTimers();
        }
        catch (System.IO.FileNotFoundException)
        {
            LogAlways("Interop assemblies not generated yet — restart the game to apply timer mod");
        }
        catch (Exception ex)
        {
            LogAlways($"ERROR: {ex}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PatchTimers()
    {
        var originalOptions = PlayerTimers.s_playerTimerOptions;
        var originalText = PlayerTimers.s_playerTimerText;

        if (originalOptions == null)
        {
            LogAlways("WARNING: s_playerTimerOptions is null — timer mod not applied");
            return;
        }

        if (Verbose)
        {
            Log($"Current timer options ({originalOptions.Length}):");
            for (int i = 0; i < originalOptions.Length; i++)
            {
                var label = (originalText != null && i < originalText.Length) ? originalText[i] : "?";
                Log($"  [{i}] {originalOptions[i]}s = {label}");
            }
        }

        var options = new List<int>();
        var labels = new List<string>();

        for (int i = 0; i < originalOptions.Length; i++)
            options.Add(originalOptions[i]);

        if (originalText != null)
            for (int i = 0; i < originalText.Length; i++)
                labels.Add(originalText[i]);

        var newTimers = new (int seconds, string label)[]
        {
            (1200, "20 Minutes"),
            (1800, "30 Minutes"),
            (3600, "60 Minutes"),
        };

        foreach (var (seconds, label) in newTimers)
        {
            if (!options.Contains(seconds))
            {
                options.Add(seconds);
                labels.Add(label);
                Log($"  Adding: {seconds}s = {label}");
            }
        }

        var sorted = options.Select((s, i) => (seconds: s, label: labels[i]))
                            .OrderBy(t => t.seconds)
                            .ToList();
        options = sorted.Select(t => t.seconds).ToList();
        labels = sorted.Select(t => t.label).ToList();

        PlayerTimers.s_playerTimerOptions = new Il2CppStructArray<int>(options.Count);
        for (int i = 0; i < options.Count; i++)
            PlayerTimers.s_playerTimerOptions[i] = options[i];

        PlayerTimers.s_playerTimerText = new Il2CppStringArray(labels.ToArray());

        LogAlways($"Extended timers loaded ({options.Count} options)");
    }
}
