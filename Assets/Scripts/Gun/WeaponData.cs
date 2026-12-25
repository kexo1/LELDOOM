using UnityEngine;

public enum WeaponReloadType
{
    Rotate,
    MagazineDrop,
    PutDown,
}

[CreateAssetMenu(fileName = "NewWeaponData", menuName = "LELDOOM/Weapon Data")]
public class WeaponData : ScriptableObject
{
    [Header("Identity & Behavior")]
    public string weaponName;
    public WeaponReloadType reloadType = WeaponReloadType.MagazineDrop;
    public bool useShotgunDamageFalloff;

    [Header("Shotgun / Spread")]
    [Min(1)]
    public int pelletCount = 1;

    [Range(0f, 20f)]
    public float pelletSpreadAngle;
    public float falloffStartDistance = 8f;
    public float falloffEndDistance = 24f;

    [Header("Combat Stats")]
    public int damage = 10;
    public float fireRate = 6f;
    public float hitForce = 5f;
    public float reloadSpeed = 1.5f;
    public int magSize = 15;
    public int startingReserveAmmo = 60;

    [Header("Aiming & Kickback")]
    public bool shootAnimation;
    public Vector3 scopePos;
    public float kickbackForce = 0.05f;
    public float resetSmooth = 10f;

    [Header("Recoil")]
    public float recoilX;
    public float recoilY;
    public float recoilZ;
    public float aimRecoilX;
    public float aimRecoilY;
    public float aimRecoilZ;
    public float snapiness = 6f;
    public float returnSpeed = 2f;

    [Header("Animations")]
    public Vector3 slideEndPosition;
    public Vector3 magazineReloadPosition;
    public float slideMoveTime = 0.1f;

    [Header("Audio")]
    public AudioClip loopEndSound;
    public AudioClip emptyMagSound;
    public AudioClip[] shootSound;
    public AudioClip[] reloadOutSound;
    public AudioClip[] reloadInSound;
    public AudioClip[] chokeSound;
}
