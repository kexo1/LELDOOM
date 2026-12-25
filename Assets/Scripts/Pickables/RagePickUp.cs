using UnityEngine;

public class RagePickUp : PickupBase
{
    [SerializeField]
    private int weaponDamageMultiplier;

    [SerializeField]
    private float effectTime;

    [SerializeField]
    private Sprite piwoImage;

    [SerializeField]
    private GameObject piwoIndicator;

    private WeaponManager weaponManager;
    private AudioManager audioManager;
    private GameObject parent;

    private void Start()
    {
        weaponManager = SceneCache.WeaponManager;
        audioManager = SceneCache.AudioManager;
        parent = transform.parent ? transform.parent.gameObject : gameObject;
    }

    protected override bool TryConsume(Collider playerCollider)
    {
        PiwoBuffHUD hud = PiwoBuffHUD.EnsureInitialized(piwoIndicator);
        Weapon weapon = weaponManager ? weaponManager.heldWeapon : null;

        if (hud)
        {
            if (hud.IsBuffActive(PiwoBuffType.Rage))
            {
                // Refresh timer without double-stacking damage
                hud.ActivateOrRefreshBuff(PiwoBuffType.Rage, piwoImage, effectTime, null);
            }
            else
            {
                int addedDamage = 0;
                if (weapon)
                {
                    addedDamage = weapon.damage * (weaponDamageMultiplier - 1);
                    weapon.damage += addedDamage;
                }

                Weapon capturedWeapon = weapon;
                int capturedAdded = addedDamage;
                hud.ActivateOrRefreshBuff(PiwoBuffType.Rage, piwoImage, effectTime, () =>
                {
                    if (capturedWeapon)
                        capturedWeapon.damage -= capturedAdded;
                });
            }
        }

        if (audioManager)
            audioManager.PlaySFX(audioManager.healthPickupSound);

        Destroy(parent);
        return true;
    }
}
