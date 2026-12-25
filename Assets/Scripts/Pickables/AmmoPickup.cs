using UnityEngine;

public class AmmoPickup : PickupBase
{
    public WeaponManager weaponManager;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject parent;

    protected override bool TryConsume(Collider playerCollider)
    {
        if (!weaponManager || !weaponManager.heldWeapon)
            return false;

        weaponManager.heldWeapon.allAmmo += weaponManager.heldWeapon.magSize;
        if (weaponManager.heldWeapon._ammoText)
            weaponManager.heldWeapon._ammoText.SetText(
                "{0} / {1}",
                (float)weaponManager.heldWeapon.ammo,
                (float)weaponManager.heldWeapon.allAmmo
            );

        if (audioManager)
            audioManager.PlaySFX(audioManager.ammoPickupSound);

        Destroy(parent ? parent : gameObject);
        return true;
    }
}
