using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace TSTimerMod;

/// <summary>
/// Direct load entry point — called by u6inject after BepInEx bootstrap.
/// This bypasses the BepInEx chainloader (which needs Dobby, broken under Rosetta).
/// </summary>
public static class DirectLoad
{
    public static void Init()
    {
        Console.Error.WriteLine("[TSTimerMod] Init() called");

        try
        {
            var originalOptions = PlayerTimers.s_playerTimerOptions;
            var originalText = PlayerTimers.s_playerTimerText;

            if (originalOptions != null)
            {
                Console.Error.WriteLine($"[TSTimerMod] Current timer options ({originalOptions.Length}):");
                for (int i = 0; i < originalOptions.Length; i++)
                {
                    var label = (originalText != null && i < originalText.Length) ? originalText[i] : "?";
                    Console.Error.WriteLine($"[TSTimerMod]   [{i}] {originalOptions[i]}s = {label}");
                }
            }
            else
            {
                Console.Error.WriteLine("[TSTimerMod] WARNING: s_playerTimerOptions is null!");
            }

            // Read existing values
            var options = new List<int>();
            var labels = new List<string>();

            if (originalOptions != null)
                for (int i = 0; i < originalOptions.Length; i++)
                    options.Add(originalOptions[i]);

            if (originalText != null)
                for (int i = 0; i < originalText.Length; i++)
                    labels.Add(originalText[i]);

            // Add 20, 30, 60 minute options
            var newTimers = new (int seconds, string label)[]
            {
                (1200, "20 min"),
                (1800, "30 min"),
                (3600, "60 min"),
            };

            foreach (var (seconds, label) in newTimers)
            {
                if (!options.Contains(seconds))
                {
                    options.Add(seconds);
                    labels.Add(label);
                    Console.Error.WriteLine($"[TSTimerMod]   Adding: {seconds}s = {label}");
                }
            }

            // Sort all timers by duration
            var sorted = options.Select((s, i) => (seconds: s, label: labels[i]))
                                .OrderBy(t => t.seconds)
                                .ToList();
            options = sorted.Select(t => t.seconds).ToList();
            labels = sorted.Select(t => t.label).ToList();

            // Replace the static arrays
            PlayerTimers.s_playerTimerOptions = new Il2CppStructArray<int>(options.Count);
            for (int i = 0; i < options.Count; i++)
                PlayerTimers.s_playerTimerOptions[i] = options[i];

            PlayerTimers.s_playerTimerText = new Il2CppStringArray(labels.ToArray());

            Console.Error.WriteLine($"[TSTimerMod] Timer options updated: {options.Count} total");
            Console.Error.WriteLine("[TSTimerMod] Loaded successfully!");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TSTimerMod] ERROR: {ex}");
        }
    }
}
