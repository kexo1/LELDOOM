using UnityEngine;

public class MagSizeInteract : MonoBehaviour, IInteractable
{
    [SerializeField]
    private WeaponSwitching weaponSwitch;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject abilities;

    [SerializeField]
    private GameObject capybara;

    private Weapon CurrentWeapon => weaponSwitch ? weaponSwitch.heldWeapon : null;

    public string GetDescription()
    {
        int currentBonusPct = Mathf.RoundToInt(
            WeaponUpgrades.MagSizeLevel * WeaponUpgrades.MagSizePercentPerLevel * 100f
        );
        int perLevelPct = Mathf.RoundToInt(WeaponUpgrades.MagSizePercentPerLevel * 100f);
        return $"+{perLevelPct}% Magazine Size for ALL weapons (min +1) [Current: +{currentBonusPct}%]";
    }

    public void Interact()
    {
        WeaponUpgrades.AddMagSizeLevel();

        // Top off the currently held weapon's magazine on pickup
        Weapon weapon = CurrentWeapon;
        if (weapon)
        {
            weapon.ammo = weapon.magSize;
            if (weapon._ammoText)
                weapon._ammoText.SetText("{0} / {1}", (float)weapon.ammo, (float)weapon.allAmmo);
        }

        if (audioManager)
            audioManager.PlaySFX(audioManager.nextWave);
        if (abilities)
            abilities.SetActive(false);
        if (capybara)
            capybara.SetActive(false);
    }
}
