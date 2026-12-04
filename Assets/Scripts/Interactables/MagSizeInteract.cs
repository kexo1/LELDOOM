using UnityEngine;

public class MagSizeInteract: MonoBehaviour, IInteractable
{
    [SerializeField] private WeaponSwitching weaponSwitch;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private GameObject abilities;
    [SerializeField] private GameObject weaponHolder;
    [SerializeField] private GameObject capybara;

    private Weapon CurrentWeapon => weaponSwitch != null ? weaponSwitch.heldWeapon : null;

    public string GetDescription() {
        Weapon weapon = CurrentWeapon;
        if (weapon == null) return string.Empty;
        return $"Add {GetValue(weapon)} max Magazine size to {weapon.gameObject.name}. (Current: {weapon.magSize})";
    }

    public void Interact() 
    {
        Weapon weapon = CurrentWeapon;
        if (weapon == null) return;

        weapon.magSize = weapon.magSize + GetValue(weapon);
        weapon.ammo = weapon.magSize;
        weapon._ammoText.text = $"{weapon.ammo} / {weapon.allAmmo}";
        audioManager.PlaySFX(audioManager.nextWave);
        abilities.SetActive(false);
        capybara.SetActive(false);
    }

    int GetValue(Weapon weapon)
    {
        if (weapon.gameObject.name == "AK-47" || weapon.gameObject.name == "Tommy Gun" || weapon.gameObject.name == "Glock")
            return 5;
        else if (weapon.gameObject.name == "Pump Action Shotgun" || weapon.gameObject.name == "Malorian")
            return 1;
        else
            return 10;
    }
}
