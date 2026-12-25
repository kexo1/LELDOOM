using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Global weapon upgrade progression shared across all owned and newly unlocked weapons.
/// Scales proportionally by weapon class so multi-pellet shotguns and high-RPM guns stay balanced.
/// </summary>
[NoAutoStaticsCleanup]
public static class WeaponUpgrades
{
    public const float DamagePercentPerLevel = 0.12f; // +12% per level on single-shot/auto guns
    public const float ShotgunDamagePercentPerLevel = 0.08f; // +8% per pellet on multi-pellet shotguns
    public const float MagSizePercentPerLevel = 0.20f; // +20% per level (min +1 shell)
    public const float ReloadReductionPerLevel = 0.12f; // -12% reload time per level
    public const int MaxReloadLevels = 5; // Capped at -60% (0.40x base reload time)

    public static int DamageLevel { get; private set; }
    public static int MagSizeLevel { get; private set; }
    public static int ReloadSpeedLevel { get; private set; }

    public static event Action OnUpgradesChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        DamageLevel = 0;
        MagSizeLevel = 0;
        ReloadSpeedLevel = 0;
        OnUpgradesChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneReset()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        DamageLevel = 0;
        MagSizeLevel = 0;
        ReloadSpeedLevel = 0;
    }

    public static void AddDamageLevel()
    {
        DamageLevel++;
        OnUpgradesChanged?.Invoke();
    }

    public static void AddMagSizeLevel()
    {
        MagSizeLevel++;
        OnUpgradesChanged?.Invoke();
    }

    public static bool CanUpgradeReload() => ReloadSpeedLevel < MaxReloadLevels;

    public static bool AddReloadSpeedLevel()
    {
        if (!CanUpgradeReload())
            return false;
        ReloadSpeedLevel++;
        OnUpgradesChanged?.Invoke();
        return true;
    }

    public static void SetLevels(int damageLvl, int magLvl, int reloadLvl)
    {
        DamageLevel = Mathf.Max(0, damageLvl);
        MagSizeLevel = Mathf.Max(0, magLvl);
        ReloadSpeedLevel = Mathf.Clamp(reloadLvl, 0, MaxReloadLevels);
        OnUpgradesChanged?.Invoke();
    }

    public static int ComputeDamage(int baseDamage, bool isMultiPellet)
    {
        if (DamageLevel <= 0)
            return baseDamage;
        float perLevel = isMultiPellet ? ShotgunDamagePercentPerLevel : DamagePercentPerLevel;
        int bonus = Mathf.Max(DamageLevel, Mathf.RoundToInt(baseDamage * (perLevel * DamageLevel)));
        return baseDamage + bonus;
    }

    public static int ComputeMagSize(int baseMagSize)
    {
        if (MagSizeLevel <= 0)
            return baseMagSize;
        int bonus = Mathf.Max(MagSizeLevel, Mathf.FloorToInt(baseMagSize * (MagSizePercentPerLevel * MagSizeLevel)));
        return baseMagSize + bonus;
    }

    public static float ComputeReloadSpeed(float baseReloadSpeed, float minReloadSpeed)
    {
        if (ReloadSpeedLevel <= 0)
            return baseReloadSpeed;
        float mult = Mathf.Clamp(1f - ReloadReductionPerLevel * ReloadSpeedLevel, 0.40f, 1f);
        float scaled = Mathf.Round(baseReloadSpeed * mult * 100f) / 100f;
        return Mathf.Max(minReloadSpeed, scaled);
    }
}
