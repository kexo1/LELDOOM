using UnityEngine;

public class ReloadSpeedInteract : MonoBehaviour, IInteractable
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
        return $"-{GetReloadValue(weapon)} seconds Reload time on {weapon.gameObject.name}. (Current: {weapon.reloadSpeed})";
    }

    public void Interact()
    {
        Weapon weapon = CurrentWeapon;
        if (!weapon) return;

        float newReloadSpeed = Mathf.Round((weapon.reloadSpeed - GetReloadValue(weapon)) * 100f) / 100f;
        if (newReloadSpeed >= GetMinReloadValue(weapon) - 0.001f)
        {
            weapon.reloadSpeed = newReloadSpeed;
            if (audioManager) audioManager.PlaySFX(audioManager.nextWave);
            if (abilities) abilities.SetActive(false);
            if (capybara) capybara.SetActive(false);
        }
    }

    private static float GetReloadValue(Weapon weapon)
    {
        return weapon.gameObject.name == "Pump Action Shotgun" ? 0.05f : 0.2f;
    }

    private static float GetMinReloadValue(Weapon weapon)
    {
        return weapon.gameObject.name == "Pump Action Shotgun" ? 0.1f : 0.3f;
    }
}
