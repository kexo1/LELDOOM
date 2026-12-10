using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.VFX;

public class Weapon : MonoBehaviour
{
    [Header("Weapon Data (ScriptableObject)")]
    [SerializeField] private WeaponData weaponData;

    [Header("References")]
    [SerializeField] private Recoil recoilScript;
    [SerializeField] private WeaponManager weaponManager;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private VisualEffect muzzleFlash;
    [FormerlySerializedAs("backround")]
    [SerializeField] private GameObject background;
    [SerializeField] private GameObject slide;
    [SerializeField] private GameObject magazine;
    [SerializeField] private GameObject smokePuff;
    [SerializeField] private GameObject hitParticle;

    [Header("Weapon Settings (Defaults if no WeaponData assigned)")]
    public int damage;
    [SerializeField] private float fireRate;
    [SerializeField] private float hitForce;
    public float reloadSpeed;
    public int magSize;
    public int allAmmo;
    public int ammo;
    public bool scoping;
    [SerializeField] private bool shootAnimation;
    [SerializeField] private Vector3 scopePos;

    [Header("Recoil")]
    public float recoilX;
    public float recoilY;
    public float recoilZ;
    public float aimRecoilX;
    public float aimRecoilY;
    public float aimRecoilZ;
    public float snapiness;
    public float returnSpeed;

    [Header("Kickbacks")]
    [SerializeField] private float kickbackForce;
    [SerializeField] private float resetSmooth;

    [Header("Animations")]
    [SerializeField] private Vector3 slideEndPosition;
    [SerializeField] private Vector3 magazineReloadPosition;
    [SerializeField] private float slideMoveTime;

    [Header("Audio")]
    [SerializeField] private AudioClip loopEndSound;
    [SerializeField] private AudioClip emptyMagSound;
    [SerializeField] private AudioClip[] shootSound;
    [SerializeField] private AudioClip[] reloadOutSound;
    [SerializeField] private AudioClip[] reloadInSound;
    [SerializeField] private AudioClip[] chokeSound;

    private bool initializedFromData;
    private bool holdingButton;
    private bool reloading;
    private bool switchedWeapon;

    public bool IsReloading => reloading;
    public string DisplayName => weaponData && !string.IsNullOrEmpty(weaponData.weaponName)
        ? weaponData.weaponName
        : gameObject.name;
    private float fireCooldown;
    private Coroutine shootAnimCoroutine;
    private WeaponReloadType reloadState;
    private bool useShotgunFalloff;

    private float moveUpDown;
    private float timeDown;
    private float ammoToReload;
    private Transform _playerCamera;
    public TMP_Text _ammoText;
    private readonly int excludedLayerMask = ~(1 << 9);

    private static int GroundLayer => _groundLayer != -1 ? _groundLayer : (_groundLayer = LayerMask.NameToLayer("WhatIsGround"));
    private static int EnemyLayer => _enemyLayer != -1 ? _enemyLayer : (_enemyLayer = LayerMask.NameToLayer("WhatIsEnemy"));
    private static int _groundLayer = -1;
    private static int _enemyLayer = -1;

    private void Awake()
    {
        ApplyWeaponDataIfAssigned();
    }

    private void ApplyWeaponDataIfAssigned()
    {
        if (initializedFromData) return;
        initializedFromData = true;

        if (!weaponData)
        {
            ResolveFallbackReloadType();
            return;
        }

        damage = weaponData.damage;
        fireRate = weaponData.fireRate;
        hitForce = weaponData.hitForce;
        reloadSpeed = weaponData.reloadSpeed;
        magSize = weaponData.magSize;
        ammo = weaponData.magSize;
        allAmmo = weaponData.startingReserveAmmo;
        shootAnimation = weaponData.shootAnimation;
        scopePos = weaponData.scopePos;

        recoilX = weaponData.recoilX;
        recoilY = weaponData.recoilY;
        recoilZ = weaponData.recoilZ;
        aimRecoilX = weaponData.aimRecoilX;
        aimRecoilY = weaponData.aimRecoilY;
        aimRecoilZ = weaponData.aimRecoilZ;
        snapiness = weaponData.snapiness;
        returnSpeed = weaponData.returnSpeed;

        kickbackForce = weaponData.kickbackForce;
        resetSmooth = weaponData.resetSmooth;
        slideEndPosition = weaponData.slideEndPosition;
        magazineReloadPosition = weaponData.magazineReloadPosition;
        slideMoveTime = weaponData.slideMoveTime;

        loopEndSound = weaponData.loopEndSound;
        emptyMagSound = weaponData.emptyMagSound;
        shootSound = weaponData.shootSound;
        reloadOutSound = weaponData.reloadOutSound;
        reloadInSound = weaponData.reloadInSound;
        chokeSound = weaponData.chokeSound;

        reloadState = weaponData.reloadType;
        useShotgunFalloff = weaponData.useShotgunDamageFalloff;
    }

    private void ResolveFallbackReloadType()
    {
        if (magazine)
        {
            reloadState = WeaponReloadType.MagazineDrop;
            useShotgunFalloff = false;
        }
        else if (gameObject.name == "Glock" || gameObject.name == "Malorian")
        {
            reloadState = WeaponReloadType.Rotate;
            useShotgunFalloff = false;
        }
        else if (gameObject.name == "Pump Action Shotgun")
        {
            reloadState = WeaponReloadType.PutDown;
            useShotgunFalloff = true;
        }
    }

    private void OnEnable()
    {
        ApplyWeaponDataIfAssigned();

        if (recoilScript) recoilScript.heldWeapon = this;
        if (weaponManager) weaponManager.heldWeapon = this;

        reloading = false;
        fireCooldown = 0f;
    }

    private void OnDisable()
    {
        reloading = false;
        scoping = false;
        holdingButton = false;
        fireCooldown = 0f;
        shootAnimCoroutine = null;

        if (magazine)
            magazine.transform.localPosition = Vector3.zero;

        if (slide)
            slide.transform.localPosition = Vector3.zero;

        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void Update()
    {
        if (Time.timeScale == 0f || (background && background.activeInHierarchy)) return;

        float dt = Time.deltaTime;
        float fireInterval = fireRate > 0f ? 1f / fireRate : 0.1f;

        // Exponential damping keeps ADS & kickback recovery identical at 60 FPS and 500 FPS
        float posDamp = 1f - Mathf.Exp(-resetSmooth * dt);
        transform.localPosition = Vector3.Lerp(transform.localPosition, scoping ? scopePos : Vector3.zero, posDamp);

        // Decrement fire timer, preserving sub-frame remainder while holding LMB
        if (fireCooldown > 0f)
            fireCooldown -= dt;

        MyInput(fireInterval);
    }

    private void MyInput(float fireInterval)
    {
        scoping = GameInput.ScopeHeld && !reloading;

        if (GameInput.ReloadReleased && !reloading && ammo < magSize && allAmmo != 0 && gameObject.activeSelf)
        {
            StartCoroutine(ReloadCooldown());
        }

        if (GameInput.FirePressed)
        {
            switchedWeapon = false;
            if (fireCooldown < 0f) fireCooldown = 0f;
        }

        bool fireHeld = GameInput.FireHeld;
        if (fireHeld && fireCooldown <= 0f && !reloading && !switchedWeapon)
        {
            if (ammo > 0)
            {
                Shoot();
                holdingButton = true;
                ammo--;
                if (_ammoText) _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);

                if (shootSound is { Length: > 0 } && audioManager)
                    audioManager.PlaySFX(shootSound[Random.Range(0, shootSound.Length)]);

                if (shootAnimation && slide)
                {
                    if (shootAnimCoroutine != null) StopCoroutine(shootAnimCoroutine);
                    shootAnimCoroutine = StartCoroutine(ShootAnimation());
                }
            }
            else if (audioManager && emptyMagSound)
            {
                audioManager.PlaySFX(emptyMagSound);
            }

            // Carry over up to one frame of sub-frame remainder so RPM is exact across all framerates
            fireCooldown = Mathf.Max(fireCooldown, -fireInterval * 0.5f) + fireInterval;
        }
        else if (!fireHeld)
        {
            if (fireCooldown < 0f) fireCooldown = 0f;

            if (!reloading && holdingButton && loopEndSound && audioManager)
            {
                holdingButton = false;
                audioManager.PlaySFX(loopEndSound);
            }
        }
        else if (!reloading && holdingButton && loopEndSound && ammo < 1 && audioManager)
        {
            holdingButton = false;
            audioManager.PlaySFX(loopEndSound);
        }
    }

    private void Shoot()
    {
        transform.localPosition += new Vector3(kickbackForce, 0f, 0f);
        if (recoilScript) recoilScript.RecoilFire();
        if (muzzleFlash) muzzleFlash.Play();

        if (!_playerCamera || !Physics.Raycast(_playerCamera.position, _playerCamera.forward, out var hitInfo, 500f, excludedLayerMask))
            return;

        Rigidbody hitRb = hitInfo.rigidbody;
        if (hitRb && !hitRb.isKinematic)
        {
            // Controlled VelocityChange + small upward hop & torque so props pop/tumble naturally without flying into orbit
            Vector3 knockDir = (_playerCamera.forward + Vector3.up * 0.28f).normalized;
            float deltaSpeed = Mathf.Clamp(hitForce * 0.32f, 1.8f, 5.2f);
            hitRb.AddForce(knockDir * deltaSpeed, ForceMode.VelocityChange);

            Vector3 lever = hitInfo.point - hitRb.worldCenterOfMass;
            Vector3 spinAxis = Vector3.Cross(lever, _playerCamera.forward);
            if (spinAxis.sqrMagnitude > 0.0001f)
                hitRb.AddTorque(spinAxis.normalized * (deltaSpeed * 1.4f), ForceMode.VelocityChange);
        }

        if (hitInfo.transform.gameObject.layer == GroundLayer)
            ObjectPoolManager.SpawnParticle(smokePuff, hitInfo.point, Quaternion.identity);

        if (hitInfo.transform.gameObject.layer == EnemyLayer)
            ObjectPoolManager.SpawnParticle(hitParticle, hitInfo.point, Quaternion.identity, -1f, damage);

        if (hitInfo.transform.TryGetComponent<Secret>(out var secret))
            secret.RunSecret();

        if (!hitInfo.transform.TryGetComponent<AttributesManager>(out var atm)) return;

        int dealtDamage = damage;
        if (useShotgunFalloff || reloadState == WeaponReloadType.PutDown)
        {
            if (hitInfo.distance >= 30f)
            {
                dealtDamage = 1;
            }
            else if (hitInfo.distance >= 8f)
            {
                float distanceNormalised = (hitInfo.distance - 8f) / 22f;
                dealtDamage = Mathf.RoundToInt(Mathf.Lerp(dealtDamage, 1f, distanceNormalised));
            }
        }

        atm.DealDamage(atm.gameObject, dealtDamage);
        if (audioManager) audioManager.PlaySFX(audioManager.enemyHit);
    }

    private IEnumerator ShootAnimation()
    {
        if (reloadState == WeaponReloadType.PutDown && chokeSound is { Length: > 0 } && audioManager)
            audioManager.PlaySFX(chokeSound[Random.Range(0, chokeSound.Length)]);

        float halfSlideTime = slideMoveTime * 0.5f;
        float elapsed = 0f;
        while (elapsed < halfSlideTime)
        {
            float t = elapsed / halfSlideTime;
            slide.transform.localPosition = Vector3.Lerp(Vector3.zero, slideEndPosition, t);
            elapsed += Time.deltaTime;
            yield return null;
        }

        slide.transform.localPosition = slideEndPosition;
        if (ammo == 0) yield break;

        elapsed = 0f;
        while (elapsed < halfSlideTime)
        {
            float t = elapsed / halfSlideTime;
            slide.transform.localPosition = Vector3.Lerp(slideEndPosition, Vector3.zero, t);
            elapsed += Time.deltaTime;
            yield return null;
        }
        slide.transform.localPosition = Vector3.zero;
    }

    private IEnumerator ReloadCooldown()
    {
        reloading = true;
        if (_ammoText) _ammoText.text = "Reloading";

        if (reloadOutSound is { Length: > 0 } && audioManager)
            audioManager.PlaySFX(reloadOutSound[Random.Range(0, reloadOutSound.Length)]);

        if (reloadState == WeaponReloadType.MagazineDrop)
        {
            StartCoroutine(DropMagazine());
            yield return CoroutineWait.Seconds(reloadSpeed);
        }
        else if (reloadState == WeaponReloadType.PutDown)
        {
            moveUpDown = reloadSpeed;
            ammoToReload = allAmmo < magSize - ammo ? allAmmo : magSize - ammo;
            timeDown = ammoToReload * reloadSpeed;

            float modifiedReloadSpeed = moveUpDown * 2f + timeDown;
            StartCoroutine(PutDown());
            yield return CoroutineWait.Seconds(modifiedReloadSpeed);
        }
        else if (reloadState == WeaponReloadType.Rotate)
        {
            StartCoroutine(RotationReload());
            yield return CoroutineWait.Seconds(reloadSpeed);
        }

        if (shootAnimation && slide) slide.transform.localPosition = Vector3.zero;

        if (allAmmo - (magSize - ammo) < 0)
        {
            ammo += allAmmo;
            allAmmo = 0;
        }
        else
        {
            allAmmo -= (magSize - ammo);
            ammo = magSize;
        }

        if (_ammoText) _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);
        reloading = false;

        if (reloadState != WeaponReloadType.PutDown && reloadInSound is { Length: > 0 } && audioManager)
            audioManager.PlaySFX(reloadInSound[Random.Range(0, reloadInSound.Length)]);
    }

    private IEnumerator DropMagazine()
    {
        float quarterReload = reloadSpeed * 0.25f;
        float magDownWait = reloadSpeed * 0.5f;
        float elapsed = 0f;

        while (elapsed < quarterReload)
        {
            float t = elapsed / quarterReload;
            magazine.transform.localPosition = Vector3.Lerp(Vector3.zero, magazineReloadPosition, t);
            elapsed += Time.deltaTime;
            yield return null;
        }

        magazine.transform.localPosition = magazineReloadPosition;
        yield return CoroutineWait.Seconds(magDownWait);

        elapsed = 0f;
        while (elapsed < quarterReload)
        {
            float t = elapsed / quarterReload;
            magazine.transform.localPosition = Vector3.Lerp(magazineReloadPosition, Vector3.zero, t);
            elapsed += Time.deltaTime;
            yield return null;
        }
        magazine.transform.localPosition = Vector3.zero;
    }

    private IEnumerator PutDown()
    {
        float elapsed = 0f;
        float shellSoundTime = 0f;

        while (elapsed < moveUpDown)
        {
            float t = elapsed / moveUpDown;
            transform.SetLocalPositionAndRotation(
                Vector3.Lerp(Vector3.zero, new Vector3(0f, -0.2f, 0f), t),
                Quaternion.Lerp(Quaternion.identity, Quaternion.Euler(0f, 0f, 30f), t));
            elapsed += Time.deltaTime;
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < timeDown)
        {
            if (elapsed >= shellSoundTime)
            {
                if (reloadInSound is { Length: > 0 } && audioManager)
                    audioManager.PlaySFX(reloadInSound[Random.Range(0, reloadInSound.Length)]);
                shellSoundTime += moveUpDown;
            }

            elapsed += Time.deltaTime;
            transform.SetLocalPositionAndRotation(new Vector3(0f, -0.2f, 0f), Quaternion.Euler(0f, 0f, 30f));
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < moveUpDown)
        {
            float t = elapsed / moveUpDown;
            transform.SetLocalPositionAndRotation(
                Vector3.Lerp(new Vector3(0f, -0.2f, 0f), Vector3.zero, t),
                Quaternion.Lerp(Quaternion.Euler(0f, 0f, 30f), Quaternion.identity, t));
            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private IEnumerator RotationReload()
    {
        float elapsed = 0f;
        while (elapsed < reloadSpeed)
        {
            float spinDelta = -(Mathf.Cos(Mathf.PI * (elapsed / reloadSpeed)) - 1f) * 0.5f;
            transform.localRotation = Quaternion.Euler(0f, 0f, spinDelta * 360f);
            elapsed += Time.deltaTime;
            yield return null;
        }
        transform.localRotation = Quaternion.identity;
    }

    public void Switch(Transform weaponHolder, Transform playerCamera, TMP_Text ammoText)
    {
        transform.parent = weaponHolder;
        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        _playerCamera = playerCamera;
        _ammoText = ammoText;
        if (_ammoText) _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);

        scoping = false;
        reloading = false;
        fireCooldown = 0f;
        switchedWeapon = true;
    }
}
