using UnityEngine;

public class ReloadSpeedInteract : MonoBehaviour, IInteractable
{
    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject abilities;

    [SerializeField]
    private GameObject capybara;

    public string GetDescription()
    {
        int currentPct = Mathf.RoundToInt(
            WeaponUpgrades.ReloadSpeedLevel * WeaponUpgrades.ReloadReductionPerLevel * 100f
        );
        if (!WeaponUpgrades.CanUpgradeReload())
            return $"Reload Speed MAXED (-{currentPct}%) for ALL weapons";

        int perLevelPct = Mathf.RoundToInt(WeaponUpgrades.ReloadReductionPerLevel * 100f);
        return $"-{perLevelPct}% Reload Time for ALL weapons [Current: -{currentPct}%]";
    }

    public void Interact()
    {
        if (!WeaponUpgrades.AddReloadSpeedLevel())
            return;

        if (audioManager)
            audioManager.PlaySFX(audioManager.nextWave);
        if (abilities)
            abilities.SetActive(false);
        if (capybara)
            capybara.SetActive(false);
    }
}
