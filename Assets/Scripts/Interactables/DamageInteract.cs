using UnityEngine;

public class DamageInteract : MonoBehaviour, IInteractable
{
    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject abilities;

    [SerializeField]
    private GameObject capybara;

    public string GetDescription()
    {
        int currentBonusPct = Mathf.RoundToInt(
            WeaponUpgrades.DamageLevel * WeaponUpgrades.DamagePercentPerLevel * 100f
        );
        int perLevelPct = Mathf.RoundToInt(WeaponUpgrades.DamagePercentPerLevel * 100f);
        return $"+{perLevelPct}% Damage for ALL weapons (Shotgun +8%/pellet) [Current: +{currentBonusPct}%]";
    }

    public void Interact()
    {
        WeaponUpgrades.AddDamageLevel();
        if (audioManager)
            audioManager.PlaySFX(audioManager.nextWave);
        if (abilities)
            abilities.SetActive(false);
        if (capybara)
            capybara.SetActive(false);
    }
}
