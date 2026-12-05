using UnityEngine;

public class MagSizeInteract : MonoBehaviour, IInteractable
{
    [SerializeField] private WeaponSwitching weaponSwitch;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private GameObject abilities;
    [SerializeField] private GameObject weaponHolder;
    [SerializeField] private GameObject capybara;

    private Weapon CurrentWeapon => weaponSwitch ? weaponSwitch.heldWeapon : null;

    public string GetDescription()
    {
        Weapon weapon = CurrentWeapon;
        if (!weapon) return string.Empty;
        return $"Add {GetValue(weapon)} max Magazine size to {weapon.gameObject.name}. (Current: {weapon.magSize})";
    }

    public void Interact()
    {
        Weapon weapon = CurrentWeapon;
        if (!weapon) return;

        weapon.magSize += GetValue(weapon);
        weapon.ammo = weapon.magSize;
        if (weapon._ammoText) weapon._ammoText.SetText("{0} / {1}", (float)weapon.ammo, (float)weapon.allAmmo);
        if (audioManager) audioManager.PlaySFX(audioManager.nextWave);
        if (abilities) abilities.SetActive(false);
        if (capybara) capybara.SetActive(false);
    }

    private static int GetValue(Weapon weapon)
    {
        if (weapon.gameObject.name == "AK-47" || weapon.gameObject.name == "Tommy Gun" || weapon.gameObject.name == "Glock")
            return 5;
        if (weapon.gameObject.name == "Pump Action Shotgun" || weapon.gameObject.name == "Malorian")
            return 1;
        return 10;
    }
}
