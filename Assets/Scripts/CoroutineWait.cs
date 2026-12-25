using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>
/// Shared cache of <see cref="WaitForSeconds"/> instances so coroutines never allocate
/// a new yield instruction per iteration. Durations are quantized to 10 ms, which keeps the
/// cache tiny even for randomized delays while being imperceptible to gameplay.
/// </summary>
[NoAutoStaticsCleanup]
public static class CoroutineWait
{
    private const float Quantum = 0.01f;

    private static readonly Dictionary<int, WaitForSeconds> Cache = new(32);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Cache.Clear();

    public static WaitForSeconds Seconds(float seconds)
    {
        int key = Mathf.Max(1, Mathf.RoundToInt(seconds / Quantum));

        if (!Cache.TryGetValue(key, out WaitForSeconds wait))
        {
            wait = new WaitForSeconds(key * Quantum);
            Cache[key] = wait;
        }

        return wait;
    }
}
