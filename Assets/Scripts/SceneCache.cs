using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Caches common scene references and provides pooled one-shot SFX playback
/// to avoid repeated GameObject.Find and temporary AudioSource GameObject allocations.
/// Automatically refreshes cached references if objects are destroyed on scene change.
/// </summary>
[NoAutoStaticsCleanup]
public static class SceneCache
{
    private static GameObject playerRoot;
    private static PlayerMovement playerMovement;
    private static Rigidbody playerRb;
    private static Transform playerObject;
    private static AttributesManager playerAttributes;
    private static Camera playerCamera;
    private static GameObject canvasObject;
    private static PlayerUI playerUI;
    private static AudioManager audioManager;
    private static WeaponManager weaponManager;

    private static GameObject magoProjectile;
    private static GameObject ramboProjectile;
    private static GameObject ramboLeadProjectile;
    private static GameObject magoProjectileImpact;
    private static GameObject ramboProjectileImpact;
    private static GameObject bloodExplosion;
    private static GameObject ammoPack;

    private static AudioSource pooledSfxSource;
    private static AudioMixer cachedMixer;
    private static AudioMixerGroup cachedSfxGroup;

    private static int aliveEnemyCount;
    public static int AliveEnemyCount => aliveEnemyCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        playerRoot = null;
        playerMovement = null;
        playerRb = null;
        playerObject = null;
        playerAttributes = null;
        playerCamera = null;
        canvasObject = null;
        playerUI = null;
        audioManager = null;
        weaponManager = null;
        magoProjectile = null;
        ramboProjectile = null;
        ramboLeadProjectile = null;
        magoProjectileImpact = null;
        ramboProjectileImpact = null;
        bloodExplosion = null;
        ammoPack = null;
        pooledSfxSource = null;
        cachedMixer = null;
        cachedSfxGroup = null;
        aliveEnemyCount = 0;
    }

    public static void RegisterEnemy() => aliveEnemyCount++;

    public static void UnregisterEnemy() => aliveEnemyCount = Mathf.Max(0, aliveEnemyCount - 1);

    public static GameObject PlayerRoot
    {
        get
        {
            if (playerRoot == null)
                playerRoot = GameObject.Find("Player");
            return playerRoot;
        }
    }

    public static PlayerMovement PlayerMovement
    {
        get
        {
            if (playerMovement == null && PlayerRoot != null)
                playerMovement = PlayerRoot.GetComponent<PlayerMovement>();
            return playerMovement;
        }
    }

    public static Rigidbody PlayerRb
    {
        get
        {
            if (playerRb == null && PlayerRoot != null)
                playerRb = PlayerRoot.GetComponent<Rigidbody>();
            return playerRb;
        }
    }

    public static Transform PlayerObject
    {
        get
        {
            if (playerObject == null)
            {
                var go = GameObject.Find("PlayerObject");
                if (go != null)
                    playerObject = go.transform;
            }
            return playerObject;
        }
    }

    public static AttributesManager PlayerAttributes
    {
        get
        {
            if (playerAttributes == null && PlayerObject != null)
                playerAttributes = PlayerObject.GetComponent<AttributesManager>();
            return playerAttributes;
        }
    }

    public static Camera PlayerCamera
    {
        get
        {
            if (playerCamera == null)
            {
                var go = GameObject.Find("Camera");
                if (go != null)
                    playerCamera = go.GetComponent<Camera>();
            }
            return playerCamera;
        }
    }

    public static GameObject CanvasObject
    {
        get
        {
            if (canvasObject == null)
                canvasObject = GameObject.Find("Canvas");
            return canvasObject;
        }
    }

    public static PlayerUI PlayerUI
    {
        get
        {
            if (playerUI == null && CanvasObject != null)
                playerUI = CanvasObject.GetComponentInChildren<PlayerUI>();
            return playerUI;
        }
    }

    public static AudioManager AudioManager
    {
        get
        {
            if (audioManager == null)
            {
                var go = GameObject.Find("AudioManager");
                if (go != null)
                    audioManager = go.GetComponent<AudioManager>();
            }
            return audioManager;
        }
    }

    public static WeaponManager WeaponManager
    {
        get
        {
            if (weaponManager == null)
            {
                var go = GameObject.Find("WeaponManager");
                if (go != null)
                    weaponManager = go.GetComponent<WeaponManager>();
            }
            return weaponManager;
        }
    }

    public static GameObject MagoProjectile =>
        magoProjectile != null ? magoProjectile : (magoProjectile = GameObject.Find("MagoProjectile"));
    public static GameObject RamboProjectile =>
        ramboProjectile != null ? ramboProjectile : (ramboProjectile = GameObject.Find("RamboProjectile"));
    public static GameObject RamboLeadProjectile =>
        ramboLeadProjectile != null
            ? ramboLeadProjectile
            : (ramboLeadProjectile = GameObject.Find("RamboLeadProjectile"));
    public static GameObject MagoProjectileImpact =>
        magoProjectileImpact != null
            ? magoProjectileImpact
            : (magoProjectileImpact = GameObject.Find("MagoProjectileImpact"));
    public static GameObject RamboProjectileImpact =>
        ramboProjectileImpact != null
            ? ramboProjectileImpact
            : (ramboProjectileImpact = GameObject.Find("RamboProjectileImpact"));
    public static GameObject BloodExplosion =>
        bloodExplosion != null ? bloodExplosion : (bloodExplosion = GameObject.Find("BloodExplosion"));
    public static GameObject AmmoPack => ammoPack != null ? ammoPack : (ammoPack = GameObject.Find("Ammo1"));

    /// <summary>
    /// Plays a one-shot clip routed to the SFX mixer group without allocating a temporary GameObject.
    /// </summary>
    public static void PlayPooledSFX(AudioClip clip, AudioMixer mixer)
    {
        if (clip == null)
            return;

        if (pooledSfxSource == null)
        {
            var host = new GameObject("PooledEnemySFX");
            pooledSfxSource = host.AddComponent<AudioSource>();
            pooledSfxSource.playOnAwake = false;
            pooledSfxSource.spatialBlend = 0f;
        }

        if (mixer != null && (cachedSfxGroup == null || cachedMixer != mixer))
        {
            cachedMixer = mixer;
            var groups = mixer.FindMatchingGroups("SFX");
            cachedSfxGroup = groups != null && groups.Length > 0 ? groups[0] : null;
        }

        if (cachedSfxGroup != null)
            pooledSfxSource.outputAudioMixerGroup = cachedSfxGroup;

        pooledSfxSource.PlayOneShot(clip);
    }
}
