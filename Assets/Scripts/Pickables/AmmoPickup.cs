using UnityEngine;

public class AmmoPickup : MonoBehaviour
{
    public WeaponManager weaponManager;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private GameObject parent;
    private bool pickedUp;

    private void OnTriggerEnter(Collider other)
    {   
        if (pickedUp || !other.CompareTag("Player")) return;
        if (weaponManager == null || weaponManager.heldWeapon == null) return;
        pickedUp = true;

        weaponManager.heldWeapon.allAmmo += weaponManager.heldWeapon.magSize;
        weaponManager.heldWeapon._ammoText.text = weaponManager.heldWeapon.ammo + " / " + weaponManager.heldWeapon.allAmmo;
        
        if (audioManager != null)
            audioManager.PlaySFX(audioManager.ammoPickupSound);
        Destroy(parent != null ? parent : gameObject);
    }
}
