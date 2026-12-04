using UnityEngine;

public class DamageInteract : MonoBehaviour, IInteractable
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
        return $"Add {GetValue(weapon)} damage to {weapon.gameObject.name}. (Current: {weapon.damage})";
    }

    public void Interact()
    {
        Weapon weapon = CurrentWeapon;
        if (!weapon) return;

        weapon.damage += GetValue(weapon);
        if (audioManager) audioManager.PlaySFX(audioManager.nextWave);
        if (abilities) abilities.SetActive(false);
        if (capybara) capybara.SetActive(false);
    }

    private static int GetValue(Weapon weapon)
    {
        return weapon.gameObject.name == "Pump Action Shotgun" ? 5 : 3;
    }
}
