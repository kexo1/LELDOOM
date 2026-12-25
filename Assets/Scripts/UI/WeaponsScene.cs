using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public class WeaponsScene : MonoBehaviour
{
    [Header("Physics")]
    public float jumpForce = 9.0f;
    public float randomRotationRange = 22.0f;

    [Header("Shooting")]
    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private WeaponData[] weaponDatabase;

    [SerializeField]
    private float recoilKickMultiplier = 3.2f;

    [SerializeField]
    private float recoilTorqueMultiplier = 3.5f;

    [SerializeField]
    private float minShotHop = 0.9f;

    private Camera mainCamera;
    private int weaponLayer;
    private int weaponLayerMask;
    private int impactLayerMask;

    private Rigidbody activeWeaponRb;
    private WeaponData activeWeaponData;
    private float fireCooldown;
    private bool firedWhileHolding;

    private Light muzzleFlashLight;
    private float muzzleLightTimer;
    private PhysicsMaterial butteryWeaponMat;

    private readonly List<Rigidbody> weaponBodies = new();
    private readonly Dictionary<Rigidbody, WeaponData> dataByRb = new();

    private Bounds innerRoomBounds;
    private bool hasInnerBounds;

    private void Start()
    {
        mainCamera = Camera.main;
        weaponLayer = LayerMask.NameToLayer("Weapon");
        weaponLayerMask = weaponLayer >= 0 ? (1 << weaponLayer) : ~0;
        impactLayerMask = ~(1 << LayerMask.NameToLayer("Ignore Raycast"));

        if (!audioManager)
            audioManager = GetComponent<AudioManager>();
        if (!audioManager)
            audioManager = FindAnyObjectByType<AudioManager>();

        // Smooth, low-friction, lightly bouncy physics material so guns glide & bounce off walls cleanly
        butteryWeaponMat = new PhysicsMaterial("MenuWeaponButtery")
        {
            dynamicFriction = 0.08f,
            staticFriction = 0.06f,
            bounciness = 0.45f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Maximum,
        };

        // Ensure all menu weapon Rigidbodies have buttery interpolated physics
        Rigidbody[] allRbs = FindObjectsByType<Rigidbody>(FindObjectsInactive.Include);
        for (int i = 0; i < allRbs.Length; i++)
        {
            Rigidbody rb = allRbs[i];
            if (!rb || rb.isKinematic)
                continue;
            if (weaponLayer >= 0 && !HasLayerInHierarchy(rb.transform, weaponLayer))
                continue;

            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0.45f;
            rb.angularDamping = 0.55f;
            rb.maxAngularVelocity = 12f;

            Collider[] cols = rb.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
                cols[c].sharedMaterial = butteryWeaponMat;

            weaponBodies.Add(rb);
            dataByRb[rb] = ResolveWeaponData(rb.gameObject.name);
        }

        ResolveInnerRoomBounds();

        // Shared lightweight warm flash light for menu gunshots (zero per-shot allocation)
        var lightObj = new GameObject("[MenuMuzzleLight]");
        lightObj.transform.SetParent(transform, false);
        muzzleFlashLight = lightObj.AddComponent<Light>();
        muzzleFlashLight.type = LightType.Point;
        muzzleFlashLight.color = new Color(1f, 0.72f, 0.28f, 1f);
        muzzleFlashLight.range = 6.5f;
        muzzleFlashLight.intensity = 10f;
        muzzleFlashLight.shadows = LightShadows.None;
        muzzleFlashLight.enabled = false;
    }

    private void OnDestroy()
    {
        if (butteryWeaponMat)
            Destroy(butteryWeaponMat);
    }

    private void FixedUpdate()
    {
        if (!hasInnerBounds || weaponBodies.Count == 0)
            return;

        // Soft wall-cushion pushback so guns bounce smoothly into the room and never get pinned on walls/corners
        for (int i = 0; i < weaponBodies.Count; i++)
        {
            Rigidbody rb = weaponBodies[i];
            if (!rb || rb.IsSleeping())
                continue;

            Vector3 p = rb.position;
            Vector3 push = Vector3.zero;

            if (p.x < innerRoomBounds.min.x)
                push.x = innerRoomBounds.min.x - p.x;
            else if (p.x > innerRoomBounds.max.x)
                push.x = innerRoomBounds.max.x - p.x;

            if (p.z < innerRoomBounds.min.z)
                push.z = innerRoomBounds.min.z - p.z;
            else if (p.z > innerRoomBounds.max.z)
                push.z = innerRoomBounds.max.z - p.z;

            if (push.sqrMagnitude > 0.0001f)
                rb.AddForce(push * 18f, ForceMode.Acceleration);
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        if (muzzleLightTimer > 0f)
        {
            muzzleLightTimer -= dt;
            if (muzzleLightTimer <= 0f && muzzleFlashLight)
                muzzleFlashLight.enabled = false;
        }

        if (fireCooldown > 0f)
            fireCooldown -= dt;

        // Ignore clicks on Menu/Options UI buttons
        bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();

        if (GameInput.FirePressed && !overUI)
        {
            if (TryPickWeapon(out Rigidbody pickedRb))
            {
                activeWeaponRb = pickedRb;
                if (!dataByRb.TryGetValue(pickedRb, out activeWeaponData))
                {
                    activeWeaponData = ResolveWeaponData(pickedRb.gameObject.name);
                    dataByRb[pickedRb] = activeWeaponData;
                }

                // Smooth jump + gentle center nudge if near a wall + playful spin
                Vector3 hopDir = Vector3.up * jumpForce;
                if (hasInnerBounds)
                {
                    Vector3 toCenter = innerRoomBounds.center - pickedRb.position;
                    toCenter.y = 0f;
                    if (toCenter.sqrMagnitude > 4f)
                        hopDir += toCenter.normalized * 2.2f;
                }

                pickedRb.interpolation = RigidbodyInterpolation.Interpolate;
                pickedRb.AddForce(hopDir, ForceMode.Impulse);
                pickedRb.AddTorque(
                    Random.insideUnitSphere * Mathf.Min(randomRotationRange * 0.16f, 4.5f),
                    ForceMode.Impulse
                );

                // Fire immediately on click
                fireCooldown = 0f;
                firedWhileHolding = false;
                FireActiveWeapon();
            }
        }
        else if (GameInput.FireHeld && activeWeaponRb)
        {
            if (fireCooldown <= 0f)
                FireActiveWeapon();
        }
        else if (!GameInput.FireHeld && activeWeaponRb)
        {
            if (firedWhileHolding && activeWeaponData && activeWeaponData.loopEndSound && audioManager)
                audioManager.PlaySFX(activeWeaponData.loopEndSound);

            activeWeaponRb = null;
            activeWeaponData = null;
            firedWhileHolding = false;
        }
    }

    private void ResolveInnerRoomBounds()
    {
        GameObject menuMap = GameObject.Find("MenuMap");
        Transform floor = menuMap ? menuMap.transform.Find("Cube") : null;
        if (floor && floor.TryGetComponent<Renderer>(out var floorRenderer))
        {
            Bounds b = floorRenderer.bounds;
            const float margin = 1.25f;
            innerRoomBounds = new Bounds();
            innerRoomBounds.SetMinMax(
                new Vector3(b.min.x + margin, b.max.y, b.min.z + margin),
                new Vector3(b.max.x - margin, b.max.y + 8f, b.max.z - margin)
            );
            hasInnerBounds = true;
        }
    }

    private bool TryPickWeapon(out Rigidbody hitRb)
    {
        hitRb = null;
        if (!mainCamera)
            mainCamera = Camera.main;
        if (!mainCamera)
            return false;

        Ray ray = mainCamera.ScreenPointToRay(GameInput.PointerPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, 40f, weaponLayerMask))
        {
            hitRb = hit.collider.GetComponentInParent<Rigidbody>();
            return hitRb != null;
        }
        return false;
    }

    private void FireActiveWeapon()
    {
        if (!activeWeaponRb)
            return;

        float fireRate = activeWeaponData && activeWeaponData.fireRate > 0f ? activeWeaponData.fireRate : 6f;
        float interval = 1f / fireRate;
        fireCooldown = Mathf.Max(fireCooldown, -interval * 0.5f) + interval;
        firedWhileHolding = true;

        // 1. Play real weapon shoot sound (+ pump/choke sound for shotgun)
        if (audioManager && activeWeaponData)
        {
            if (activeWeaponData.shootSound is { Length: > 0 })
                audioManager.PlaySFX(activeWeaponData.shootSound);
            if (activeWeaponData.chokeSound is { Length: > 0 })
                audioManager.PlaySFX(activeWeaponData.chokeSound);
        }

        // 2. Compute barrel direction & muzzle tip in world space
        GetMuzzlePose(activeWeaponRb.transform, out Vector3 muzzlePos, out Vector3 barrelDir);

        // 3. Muzzle flash burst + brief warm flash light
        BulletImpactFX.SpawnImpact(muzzlePos, barrelDir, null, spawnParticles: true, spawnDecal: false);
        if (muzzleFlashLight)
        {
            muzzleFlashLight.transform.position = muzzlePos + barrelDir * 0.12f;
            muzzleFlashLight.enabled = true;
            muzzleLightTimer = 0.045f;
        }

        // 4. Smooth directional recoil kickback + gentle inward wall-avoidance bias
        float kick = activeWeaponData ? Mathf.Clamp(activeWeaponData.kickbackForce, 0.12f, 2.2f) : 0.25f;
        float recoilImpulse = Mathf.Clamp(kick * recoilKickMultiplier, 1.0f, 4.6f);
        Vector3 kickDir = -barrelDir;
        if (hasInnerBounds)
        {
            Vector3 toCenter = innerRoomBounds.center - activeWeaponRb.position;
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude > 3.5f)
                kickDir = (kickDir + toCenter.normalized * 0.45f).normalized;
        }

        Vector3 kickVec = (kickDir * recoilImpulse) + Vector3.up * Mathf.Max(minShotHop, kick * 1.25f);
        activeWeaponRb.AddForce(kickVec, ForceMode.Impulse);
        activeWeaponRb.AddTorque(
            Random.insideUnitSphere * Mathf.Clamp(kick * recoilTorqueMultiplier, 0.9f, 4.2f),
            ForceMode.Impulse
        );

        // 5. Real projectile raycast(s) along the tumbling barrel for impacts & decals
        int pellets = activeWeaponData ? Mathf.Max(1, activeWeaponData.pelletCount) : 1;
        float spreadDeg = activeWeaponData && pellets > 1 ? activeWeaponData.pelletSpreadAngle : 1.5f;
        int sparksSpawned = 0;

        for (int i = 0; i < pellets; i++)
        {
            Vector3 shotDir = ApplySpread(barrelDir, spreadDeg);
            if (
                !Physics.Raycast(
                    muzzlePos,
                    shotDir,
                    out RaycastHit hit,
                    80f,
                    impactLayerMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                continue;

            if (hit.rigidbody == activeWeaponRb)
                continue;

            if (hit.rigidbody && !hit.rigidbody.isKinematic)
                hit.rigidbody.AddForce((shotDir + Vector3.up * 0.25f).normalized * 2.8f, ForceMode.Impulse);

            bool spawnFx = sparksSpawned < 3;
            BulletImpactFX.SpawnImpact(hit.point, hit.normal, hit.transform, spawnFx, spawnDecal: true);
            if (spawnFx)
                sparksSpawned++;
        }
    }

    private static void GetMuzzlePose(Transform weaponTr, out Vector3 muzzlePos, out Vector3 barrelDir)
    {
        string n = weaponTr.name.ToLowerInvariant();
        // TommyGun & MG3 meshes are authored facing -Z; Glock, AK74U, Shotgun face -X
        Vector3 localDir = (n.Contains("tommy") || n.Contains("mg3")) ? Vector3.back : Vector3.left;
        barrelDir = weaponTr.TransformDirection(localDir).normalized;

        Renderer[] renderers = weaponTr.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);

            Vector3 ext = b.extents;
            float reach =
                Mathf.Abs(barrelDir.x) * ext.x + Mathf.Abs(barrelDir.y) * ext.y + Mathf.Abs(barrelDir.z) * ext.z;
            muzzlePos = b.center + barrelDir * (reach + 0.05f);
        }
        else
        {
            muzzlePos = weaponTr.position + barrelDir * 0.4f;
        }
    }

    private static Vector3 ApplySpread(Vector3 dir, float spreadAngleDeg)
    {
        if (spreadAngleDeg <= 0.01f)
            return dir;
        float tan = Mathf.Tan(spreadAngleDeg * Mathf.Deg2Rad);
        Vector3 perpA = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 perpB = Vector3.Cross(dir, perpA);
        Vector2 r = Random.insideUnitCircle * tan;
        return (dir + perpA * r.x + perpB * r.y).normalized;
    }

    private WeaponData ResolveWeaponData(string objName)
    {
        if (weaponDatabase == null || weaponDatabase.Length == 0 || string.IsNullOrEmpty(objName))
            return null;

        string lower = objName.ToLowerInvariant();
        for (int i = 0; i < weaponDatabase.Length; i++)
        {
            WeaponData wd = weaponDatabase[i];
            if (!wd)
                continue;
            string wn = (wd.weaponName + " " + wd.name).ToLowerInvariant();

            if (lower.Contains("glock") && wn.Contains("glock"))
                return wd;
            if (lower.Contains("tommy") && wn.Contains("tommy"))
                return wd;
            if ((lower.Contains("ak74") || lower.Contains("ak47")) && (wn.Contains("ak47") || wn.Contains("ak74")))
                return wd;
            if (lower.Contains("shotgun") && wn.Contains("shotgun"))
                return wd;
            if (lower.Contains("mg3") && wn.Contains("mg3"))
                return wd;
            if (lower.Contains("malorian") && wn.Contains("malorian"))
                return wd;
        }
        return weaponDatabase[0];
    }

    private static bool HasLayerInHierarchy(Transform root, int layer)
    {
        if (root.gameObject.layer == layer)
            return true;
        for (int i = 0; i < root.childCount; i++)
        {
            if (HasLayerInHierarchy(root.GetChild(i), layer))
                return true;
        }
        return false;
    }
}
