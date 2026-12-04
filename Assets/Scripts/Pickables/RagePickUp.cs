using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class RagePickUp : MonoBehaviour
{
    [SerializeField] private int weaponDamageMultiplier;
    [SerializeField] private float effectTime;
    [SerializeField] Sprite piwoImage;
    [SerializeField] private GameObject piwoIndicator;
    private WeaponManager weaponManager;
    private AudioManager audioManager;
    private Image piwoIndicatorImage;
    private Renderer objectRenderer;
    private int addedDamage;
    private Weapon buffedWeapon;
    private GameObject parent;
    private bool isPickedUp = false;

    private void Start()
    {
        weaponManager = SceneCache.WeaponManager;
        audioManager = SceneCache.AudioManager;
        piwoIndicatorImage = piwoIndicator.GetComponent<Image>();
        objectRenderer = GetComponent<Renderer>();
        parent = transform.parent.gameObject;
    }

    private void OnTriggerEnter(Collider other)
    {   
        if (other.CompareTag("Player") && !isPickedUp)
        {   
            isPickedUp = true;
            PickUp();
        }
    }

    private void PickUp()
    {
        // Hide object and make it inactive
        objectRenderer.enabled = false;
        piwoIndicator.SetActive(true);
        piwoIndicatorImage.sprite = piwoImage;
        
        buffedWeapon = weaponManager.heldWeapon;
        if (buffedWeapon != null)
        {
            addedDamage = buffedWeapon.damage * (weaponDamageMultiplier - 1);
            buffedWeapon.damage += addedDamage;
        }

        audioManager.PlaySFX(audioManager.healthPickupSound);
        StartCoroutine(ResetDamageAndDestroy());
    }

    private IEnumerator ResetDamageAndDestroy()
    {
        yield return new WaitForSeconds(effectTime);

        // If player picked up another beer
        if (piwoImage.name == piwoIndicatorImage.sprite.name)
            piwoIndicator.SetActive(false);

        if (buffedWeapon != null)
            buffedWeapon.damage -= addedDamage;

        Destroy(parent);
    }
}

