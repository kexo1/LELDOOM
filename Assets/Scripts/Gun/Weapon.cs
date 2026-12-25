using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.VFX;

[NoAutoStaticsCleanup]
public class Weapon : MonoBehaviour
{
    [Header("Weapon Data (ScriptableObject)")]
    [SerializeField]
    private WeaponData weaponData;

    [Header("References")]
    [SerializeField]
    private Recoil recoilScript;

    [SerializeField]
    private WeaponManager weaponManager;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private VisualEffect muzzleFlash;

    [FormerlySerializedAs("backround")]
    [SerializeField]
    private GameObject background;

    [SerializeField]
    private GameObject slide;

    [SerializeField]
    private GameObject magazine;

    [SerializeField]
    private GameObject hitParticle;

    [Header("Weapon Settings (Defaults if no WeaponData assigned)")]
    public int damage;

    [SerializeField]
    private float fireRate;

    [SerializeField]
    private float hitForce;
    public float reloadSpeed;
    public int magSize;
    public int allAmmo;
    public int ammo;
    public bool scoping;

    [SerializeField]
    private bool shootAnimation;

    [SerializeField]
    private Vector3 scopePos;

    [Header("Shotgun / Spread")]
    public int pelletCount = 1;
    public float pelletSpreadAngle;
    public float falloffStartDistance = 8f;
    public float falloffEndDistance = 24f;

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
    [SerializeField]
    private float kickbackForce;

    [SerializeField]
    private float resetSmooth;

    [Header("Animations")]
    [SerializeField]
    private Animator weaponAnimator;

    [SerializeField]
    private Vector3 slideEndPosition;

    [SerializeField]
    private Vector3 magazineReloadPosition;

    [SerializeField]
    private float slideMoveTime;

    private static readonly int AnimShootHash = Animator.StringToHash("Shoot");
    private static readonly int AnimReloadHash = Animator.StringToHash("Reload");
    private static readonly int AnimReloadSpeedHash = Animator.StringToHash("ReloadSpeed");
    private bool HasUnityAnimator => weaponAnimator && weaponAnimator.runtimeAnimatorController;

    [Header("Audio")]
    [SerializeField]
    private AudioClip loopEndSound;

    [SerializeField]
    private AudioClip emptyMagSound;

    [SerializeField]
    private AudioClip[] shootSound;

    [SerializeField]
    private AudioClip[] reloadOutSound;

    [SerializeField]
    private AudioClip[] reloadInSound;

    [SerializeField]
    private AudioClip[] chokeSound;

    private bool initializedFromData;
    private bool holdingButton;
    private bool reloading;
    private bool switchedWeapon;
    private bool slideLockedBack;
    private float slideLockWaitTimer;
    private float slideReleaseTimer;
    private const float SlideReleaseDuration = 0.05f;

    private bool ShouldLockSlideBackWhenEmpty =>
        shootAnimation && slide && slideEndPosition.sqrMagnitude > 0.0001f && reloadState != WeaponReloadType.PutDown;

    public bool IsReloading => reloading;
    public float FireRate => fireRate;
    public static bool InfiniteAmmoCheat;
    public static bool NoRecoilCheat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetWeaponCheatStatics()
    {
        InfiniteAmmoCheat = false;
        NoRecoilCheat = false;
    }

    public void SetConsoleDamage(int newDamage)
    {
        damage = Mathf.Max(1, newDamage);
        baseDamage = damage;
    }

    public void SetConsoleFireRate(float newFireRate)
    {
        fireRate = Mathf.Clamp(newFireRate, 0.25f, 100f);
    }

    public void RefillAmmo(int addReserve)
    {
        ammo = magSize;
        allAmmo = Mathf.Max(0, allAmmo + addReserve);
        if (slideLockedBack)
        {
            slideLockedBack = false;
            slideLockWaitTimer = 0f;
            slideReleaseTimer = SlideReleaseDuration;
        }
        if (_ammoText && gameObject.activeInHierarchy && !reloading)
            _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);
    }

    public string DisplayName =>
        weaponData && !string.IsNullOrEmpty(weaponData.weaponName) ? weaponData.weaponName : gameObject.name;
    private float fireCooldown;
    private Coroutine shootAnimCoroutine;
    private WeaponReloadType reloadState;
    private bool useShotgunFalloff;
    private int baseDamage;
    private int baseMagSize;
    private float baseReloadSpeed;
    private readonly Dictionary<AttributesManager, int> pelletDamageByTarget = new(8);
    private readonly Dictionary<AttributesManager, Vector3> pelletHitPointByTarget = new(8);

    private float moveUpDown;
    private float timeDown;
    private float ammoToReload;
    private Transform _playerCamera;
    public TMP_Text _ammoText;

    // Exclude Ignore Raycast (2), WhatIsPlayer (3), CameraOverlay (7), Weapon (8), ExcludedProjectile (9)
    private readonly int excludedLayerMask = ~((1 << 2) | (1 << 3) | (1 << 7) | (1 << 8) | (1 << 9));

    private static int EnemyLayer =>
        _enemyLayer != -1 ? _enemyLayer : (_enemyLayer = LayerMask.NameToLayer("WhatIsEnemy"));
    private static int _enemyLayer = -1;

    private void Awake()
    {
        if (!weaponAnimator)
            weaponAnimator = GetComponent<Animator>();
        ApplyWeaponDataIfAssigned();
    }

    private void ApplyWeaponDataIfAssigned()
    {
        if (initializedFromData)
            return;
        initializedFromData = true;

        if (!weaponData)
        {
            ResolveFallbackReloadType();
            CacheBaseStats();
            ApplyGlobalUpgrades(false);
            return;
        }

        damage = weaponData.damage;
        fireRate = weaponData.fireRate;
        hitForce = weaponData.hitForce;
        reloadSpeed = weaponData.reloadSpeed;
        magSize = weaponData.magSize;
        ammo = weaponData.magSize;
        allAmmo = weaponData.startingReserveAmmo;
        pelletCount = Mathf.Max(1, weaponData.pelletCount);
        pelletSpreadAngle = Mathf.Max(0f, weaponData.pelletSpreadAngle);
        falloffStartDistance = weaponData.falloffStartDistance > 0f ? weaponData.falloffStartDistance : 8f;
        falloffEndDistance = weaponData.falloffEndDistance > falloffStartDistance ? weaponData.falloffEndDistance : 24f;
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

        CacheBaseStats();
        ApplyGlobalUpgrades(true);
    }

    private void CacheBaseStats()
    {
        baseDamage = Mathf.Max(1, damage);
        baseMagSize = Mathf.Max(1, magSize);
        baseReloadSpeed = Mathf.Max(0.1f, reloadSpeed);
    }

    public void ApplyGlobalUpgrades(bool grantExtraMagAmmo)
    {
        if (!initializedFromData)
            return;

        bool isMultiPellet = pelletCount > 1 || useShotgunFalloff;
        damage = WeaponUpgrades.ComputeDamage(baseDamage, isMultiPellet);

        int previousMag = magSize;
        magSize = WeaponUpgrades.ComputeMagSize(baseMagSize);
        if (grantExtraMagAmmo && magSize > previousMag)
        {
            ammo = Mathf.Min(magSize, ammo + (magSize - previousMag));
            if (ammo > 0 && slideLockedBack)
            {
                slideLockedBack = false;
                slideLockWaitTimer = 0f;
                slideReleaseTimer = SlideReleaseDuration;
            }
        }

        float minReload = reloadState == WeaponReloadType.PutDown ? 0.14f : 0.35f;
        reloadSpeed = WeaponUpgrades.ComputeReloadSpeed(baseReloadSpeed, minReload);

        if (_ammoText && gameObject.activeInHierarchy && !reloading)
            _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);
    }

    private void HandleGlobalUpgradesChanged()
    {
        ApplyGlobalUpgrades(true);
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
        ApplyGlobalUpgrades(true);
        WeaponUpgrades.OnUpgradesChanged -= HandleGlobalUpgradesChanged;
        WeaponUpgrades.OnUpgradesChanged += HandleGlobalUpgradesChanged;

        if (recoilScript)
            recoilScript.heldWeapon = this;
        if (weaponManager)
            weaponManager.heldWeapon = this;

        reloading = false;
        fireCooldown = 0f;
        slideReleaseTimer = 0f;

        // Keep slide realistically locked back when switching back to an empty pistol
        if (ShouldLockSlideBackWhenEmpty && ammo == 0 && !InfiniteAmmoCheat)
        {
            slideLockedBack = true;
            slideLockWaitTimer = 0f;
            slide.transform.localPosition = slideEndPosition;
        }
        else
        {
            slideLockedBack = false;
            slideLockWaitTimer = 0f;
        }
    }

    private void OnDisable()
    {
        WeaponUpgrades.OnUpgradesChanged -= HandleGlobalUpgradesChanged;
        reloading = false;
        scoping = false;
        holdingButton = false;
        fireCooldown = 0f;
        shootAnimCoroutine = null;
        slideLockedBack = false;
        slideLockWaitTimer = 0f;
        slideReleaseTimer = 0f;

        if (magazine)
            magazine.transform.localPosition = Vector3.zero;

        if (slide)
            slide.transform.localPosition = Vector3.zero;

        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    private void Update()
    {
        if (Time.timeScale == 0f || (background && background.activeInHierarchy))
            return;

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

    private void LateUpdate()
    {
        if (!slide)
            return;

        // Release slide if infinite ammo cheat or refill made magazine non-empty
        if (slideLockedBack && (ammo > 0 || InfiniteAmmoCheat))
        {
            slideLockedBack = false;
            slideLockWaitTimer = 0f;
            slideReleaseTimer = SlideReleaseDuration;
        }

        // Run in LateUpdate (after Unity's Animator evaluates) so Glock's slide stays realistically
        // locked back on the last round instead of snapping closed when Glock_Shoot -> Glock_Idle plays.
        if (slideLockedBack && ShouldLockSlideBackWhenEmpty)
        {
            if (slideLockWaitTimer > 0f)
            {
                slideLockWaitTimer -= Time.deltaTime;
            }
            else
            {
                slide.transform.localPosition = slideEndPosition;
            }
        }
        else if (slideReleaseTimer > 0f)
        {
            slideReleaseTimer = Mathf.Max(0f, slideReleaseTimer - Time.deltaTime);
            float t = slideReleaseTimer / SlideReleaseDuration;
            slide.transform.localPosition = Vector3.Lerp(Vector3.zero, slideEndPosition, t);
        }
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
            if (fireCooldown < 0f)
                fireCooldown = 0f;
        }

        bool fireHeld = GameInput.FireHeld;
        if (fireHeld && fireCooldown <= 0f && !reloading && !switchedWeapon)
        {
            if (ammo > 0 || InfiniteAmmoCheat)
            {
                Shoot();
                holdingButton = true;
                if (!InfiniteAmmoCheat)
                    ammo = Mathf.Max(0, ammo - 1);
                if (_ammoText)
                    _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);

                if (shootSound is { Length: > 0 } && audioManager)
                    audioManager.PlaySFX(shootSound[Random.Range(0, shootSound.Length)]);

                if (HasUnityAnimator)
                {
                    if (reloadState == WeaponReloadType.PutDown && chokeSound is { Length: > 0 } && audioManager)
                        audioManager.PlaySFX(chokeSound[Random.Range(0, chokeSound.Length)]);
                    weaponAnimator.ResetTrigger(AnimShootHash);
                    weaponAnimator.SetTrigger(AnimShootHash);

                    if (ShouldLockSlideBackWhenEmpty && ammo == 0 && !InfiniteAmmoCheat)
                    {
                        slideLockedBack = true;
                        slideReleaseTimer = 0f;
                        // Wait until Glock_Shoot reaches peak rearward slide travel (~38% of clip) then lock it back
                        slideLockWaitTimer = Mathf.Max(0.01f, (slideMoveTime > 0f ? slideMoveTime : 0.1f) * 0.38f);
                    }
                }
                else if (shootAnimation && slide)
                {
                    if (shootAnimCoroutine != null)
                        StopCoroutine(shootAnimCoroutine);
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
            if (fireCooldown < 0f)
                fireCooldown = 0f;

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
        if (!NoRecoilCheat)
        {
            transform.localPosition += new Vector3(kickbackForce, 0f, 0f);
            if (recoilScript)
                recoilScript.RecoilFire();
        }
        if (muzzleFlash)
            muzzleFlash.Play();

        if (!_playerCamera)
            return;

        int pellets = Mathf.Max(1, pelletCount);
        float spreadDeg = scoping ? pelletSpreadAngle * 0.68f : pelletSpreadAngle;
        bool hasFalloff = useShotgunFalloff || reloadState == WeaponReloadType.PutDown;

        pelletDamageByTarget.Clear();
        pelletHitPointByTarget.Clear();
        int groundPuffsSpawned = 0;

        for (int i = 0; i < pellets; i++)
        {
            Vector3 shotDir = GetPelletDirection(_playerCamera, i, pellets, spreadDeg);
            if (
                !Physics.Raycast(
                    _playerCamera.position,
                    shotDir,
                    out var hitInfo,
                    500f,
                    excludedLayerMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                continue;

            Rigidbody hitRb = hitInfo.rigidbody;
            if (hitRb && !hitRb.isKinematic)
            {
                Vector3 knockDir = (shotDir + Vector3.up * 0.16f).normalized;
                float totalImpulse = hitForce * (pellets > 1 ? 0.15f : 0.095f);
                float perPelletImpulse = totalImpulse / pellets;
                float safeMass = Mathf.Max(hitRb.mass, 0.2f);
                float maxPerPelletSpeed = pellets > 1 ? 7.2f / pellets : 5.5f;
                float clampedImpulse = Mathf.Min(perPelletImpulse, safeMass * maxPerPelletSpeed);
                hitRb.AddForceAtPosition(knockDir * clampedImpulse, hitInfo.point, ForceMode.Impulse);
            }

            if (hitInfo.transform.TryGetComponent<Secret>(out var secret))
                secret.RunSecret();

            bool hasAttributes = hitInfo.transform.TryGetComponent<AttributesManager>(out var atm);
            bool isEnemyHit =
                hasAttributes
                || hitInfo.transform.gameObject.layer == EnemyLayer
                || hitInfo.transform.CompareTag("Enemy");

            if (!isEnemyHit && !hitInfo.collider.isTrigger && !hitInfo.transform.CompareTag("Pickables"))
            {
                bool disallowDecal =
                    hitInfo.transform.GetComponentInParent<IInteractable>() != null
                    || hitInfo.transform.GetComponentInParent<IInformable>() != null
                    || hitInfo.transform.GetComponentInParent<PickupBase>() != null;

                bool spawnFx = groundPuffsSpawned < 4;
                BulletImpactFX.SpawnImpact(hitInfo.point, hitInfo.normal, hitInfo.transform, spawnFx, !disallowDecal);
                if (spawnFx)
                    groundPuffsSpawned++;
            }

            if (!hasAttributes)
                continue;

            int pelletDamage = damage;
            if (hasFalloff)
            {
                if (hitInfo.distance >= falloffEndDistance)
                {
                    pelletDamage = 1;
                }
                else if (hitInfo.distance > falloffStartDistance)
                {
                    float t =
                        (hitInfo.distance - falloffStartDistance)
                        / Mathf.Max(0.1f, falloffEndDistance - falloffStartDistance);
                    pelletDamage = Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(damage, 1f, t)));
                }
            }

            if (pelletDamageByTarget.TryGetValue(atm, out int existing))
                pelletDamageByTarget[atm] = existing + pelletDamage;
            else
                pelletDamageByTarget[atm] = pelletDamage;

            if (!pelletHitPointByTarget.ContainsKey(atm))
                pelletHitPointByTarget[atm] = hitInfo.point;
        }

        // Apply summed blast damage once per hit enemy (cleaner VFX, single hit SFX, no double kill triggers)
        bool hitAnyEnemy = false;
        foreach (var kvp in pelletDamageByTarget)
        {
            AttributesManager atm = kvp.Key;
            int totalDamage = kvp.Value;
            if (!atm)
                continue;

            if (atm.gameObject.layer == EnemyLayer && pelletHitPointByTarget.TryGetValue(atm, out Vector3 pt))
                ObjectPoolManager.SpawnParticle(hitParticle, pt, Quaternion.identity, -1f, totalDamage);

            atm.DealDamage(atm.gameObject, totalDamage);
            hitAnyEnemy = true;
        }

        if (hitAnyEnemy && audioManager)
            audioManager.PlaySFX(audioManager.enemyHit);
    }

    private static Vector3 GetPelletDirection(Transform cam, int pelletIndex, int totalPellets, float spreadAngleDeg)
    {
        if (totalPellets <= 1 || spreadAngleDeg <= 0.001f)
            return cam.forward;

        float maxTan = Mathf.Tan(spreadAngleDeg * Mathf.Deg2Rad);
        float radius;
        float theta;

        if (pelletIndex == 0)
        {
            radius = Random.Range(0f, 0.25f) * maxTan;
            theta = Random.Range(0f, Mathf.PI * 2f);
        }
        else
        {
            int ringCount = totalPellets - 1;
            float sector = Mathf.PI * 2f / ringCount;
            theta = (pelletIndex - 1) * sector + Random.Range(-sector * 0.35f, sector * 0.35f);
            radius = Mathf.Sqrt(Random.Range(0.28f, 1f)) * maxTan;
        }

        Vector3 dir = cam.forward + cam.right * (Mathf.Cos(theta) * radius) + cam.up * (Mathf.Sin(theta) * radius);
        return dir.normalized;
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
        if (ammo == 0)
            yield break;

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
        if (_ammoText)
            _ammoText.text = "Reloading";

        if (reloadOutSound is { Length: > 0 } && audioManager)
            audioManager.PlaySFX(reloadOutSound[Random.Range(0, reloadOutSound.Length)]);

        if (reloadState == WeaponReloadType.MagazineDrop)
        {
            if (HasUnityAnimator)
            {
                weaponAnimator.SetFloat(AnimReloadSpeedHash, 1f / Mathf.Max(0.15f, reloadSpeed));
                weaponAnimator.SetTrigger(AnimReloadHash);
            }
            else
            {
                StartCoroutine(DropMagazine());
            }
            yield return CoroutineWait.Seconds(reloadSpeed);
        }
        else if (reloadState == WeaponReloadType.PutDown)
        {
            moveUpDown = reloadSpeed;
            ammoToReload = allAmmo < magSize - ammo ? allAmmo : magSize - ammo;
            timeDown = ammoToReload * reloadSpeed;

            float modifiedReloadSpeed = moveUpDown * 2f + timeDown;
            if (HasUnityAnimator)
            {
                weaponAnimator.SetFloat(AnimReloadSpeedHash, 1f / Mathf.Max(0.25f, modifiedReloadSpeed));
                weaponAnimator.SetTrigger(AnimReloadHash);

                // Play one shell-insert SFX per shell while the shotgun is lowered (matches PutDown timing)
                yield return CoroutineWait.Seconds(moveUpDown);
                for (int s = 0; s < ammoToReload; s++)
                {
                    if (reloadInSound is { Length: > 0 } && audioManager)
                        audioManager.PlaySFX(reloadInSound[Random.Range(0, reloadInSound.Length)]);
                    yield return CoroutineWait.Seconds(moveUpDown);
                }
                yield return CoroutineWait.Seconds(moveUpDown);
            }
            else
            {
                StartCoroutine(PutDown());
                yield return CoroutineWait.Seconds(modifiedReloadSpeed);
            }
        }
        else if (reloadState == WeaponReloadType.Rotate)
        {
            if (HasUnityAnimator)
            {
                weaponAnimator.SetFloat(AnimReloadSpeedHash, 1f / Mathf.Max(0.15f, reloadSpeed));
                weaponAnimator.SetTrigger(AnimReloadHash);
            }
            else
            {
                StartCoroutine(RotationReload());
            }
            yield return CoroutineWait.Seconds(reloadSpeed);
        }

        bool wasSlideLocked = slideLockedBack;
        slideLockedBack = false;
        slideLockWaitTimer = 0f;
        if (wasSlideLocked && slide)
            slideReleaseTimer = SlideReleaseDuration;
        else if (shootAnimation && slide)
            slide.transform.localPosition = Vector3.zero;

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

        if (_ammoText)
            _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);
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
                Quaternion.Lerp(Quaternion.identity, Quaternion.Euler(0f, 0f, 30f), t)
            );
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
                Quaternion.Lerp(Quaternion.Euler(0f, 0f, 30f), Quaternion.identity, t)
            );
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
        if (_ammoText)
            _ammoText.SetText("{0} / {1}", (float)ammo, (float)allAmmo);

        scoping = false;
        reloading = false;
        fireCooldown = 0f;
        switchedWeapon = true;
    }
}
