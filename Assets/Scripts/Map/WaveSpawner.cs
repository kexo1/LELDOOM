using System;
using System.Collections;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[NoAutoStaticsCleanup]
public class WaveSpawner : MonoBehaviour
{
    public enum SpawnState
    {
        Spawning,
        Waiting,
        Counting,
        PickBoost,
    }

    [Serializable]
    public class Wave
    {
        public int magoCount;
        public int runnerCount;
        public int ramboCount;

        [Header("Mago Settings")]
        public int magoSpeed;
        public int magoDamage;
        public float magoAttackSpeed;
        public bool magoAbility;
        public int magoProjectileCount;
        public int magoProjectileDegree;

        [Header("Runner Settings")]
        public int runnerSpeed;
        public int runnerDamage;
        public float runnerAttackSpeed;
        public bool runnerAbility;
        public int runnerDashSpeedMultiplier;

        [Header("Rambo Settings")]
        public int ramboSpeed;
        public int ramboDamage;
        public float ramboAttackSpeed;
        public int ramboReloadTime;
        public int ramboMaxAmmo;
        public bool ramboAbility;

        [Header("Spawn Rate")]
        public float spawnRate;
    }

    [Header("Enemies")]
    [SerializeField]
    private GameObject magoObject;

    [SerializeField]
    private GameObject runnerObject;

    [SerializeField]
    private GameObject ramboObject;

    [Header("Projectiles")]
    [SerializeField]
    private GameObject magoProjectile;

    [SerializeField]
    private GameObject ramboProjectile;

    [SerializeField]
    private GameObject ramboLeadProjectile;

    [Header("Weapons")]
    [SerializeField]
    private WeaponSwitching weaponSwitching;

    [SerializeField]
    private GameObject tommyGun;

    [SerializeField]
    private GameObject ak47;

    [SerializeField]
    private GameObject shotgun;

    [SerializeField]
    private GameObject mg3;

    [SerializeField]
    private GameObject weaponHolder;

    [Header("Other")]
    [SerializeField]
    private PlayerUI playerUI;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private GameObject abilities;

    [SerializeField]
    private GameObject weaponPopUp;

    [SerializeField]
    private GameObject secretDoor;

    [SerializeField]
    private TMP_Text waveInfo;

    [SerializeField]
    private Settings settings;

    public Wave[] waves;

    [Header("Wave Settings")]
    [SerializeField]
    private float timeBetweenWaves;

    [SerializeField]
    private SpawnState state = SpawnState.Counting;

    [SerializeField]
    private float timePlayed;

    [SerializeField]
    private int pickWave;
    public int nextWave = -1;

    private Transform[] spawnPosts;
    private float waveCountdown;
    private bool receivedWeapon = true;
    private bool waveMusicStarted;
    private bool gameWon;

    private int lastSpawnIndex = -1;
    private int lastDisplayedCountdown = -1;
    private int lastDisplayedWave = -1;
    private int lastDisplayedAlive = -1;

    public static bool FirstWaveStarted { get; private set; }
    public static event Action OnFirstWaveStarted;

    public GameObject MagoPrefab => magoObject;
    public GameObject RunnerPrefab => runnerObject;
    public GameObject RamboPrefab => ramboObject;
    public GameObject WeaponHolder => weaponHolder;
    public WeaponSwitching WeaponSwitchingRef => weaponSwitching;
    public GameObject SecretDoor => secretDoor;
    public GameObject AbilitiesObject => abilities;
    public int WaveCount => waves != null ? waves.Length : 0;

    private Wave difficultyOverride;
    private string difficultyOverrideLabel;

    public string DifficultyLabel =>
        difficultyOverride != null
            ? difficultyOverrideLabel
            : $"Wave {Mathf.Clamp(nextWave + 1, 1, Mathf.Max(1, WaveCount))} (Auto)";

    public Wave GetWaveConfig(int oneBasedWave)
    {
        if (waves == null || waves.Length == 0)
            return null;
        int idx = Mathf.Clamp(oneBasedWave - 1, 0, waves.Length - 1);
        return waves[idx];
    }

    public Wave GetActiveWaveConfig()
    {
        if (difficultyOverride != null)
            return difficultyOverride;
        if (waves == null || waves.Length == 0)
            return null;
        int idx = Mathf.Clamp(nextWave, 0, waves.Length - 1);
        return waves[idx];
    }

    public void SetDifficultyOverride(Wave customConfig, string label)
    {
        difficultyOverride = customConfig;
        difficultyOverrideLabel = label;

        Wave activeCfg = GetActiveWaveConfig();
        if (activeCfg != null)
            ApplyDifficultyToAllAlive(activeCfg);
    }

    public void ClearDifficultyOverride()
    {
        difficultyOverride = null;
        difficultyOverrideLabel = null;

        Wave activeCfg = GetActiveWaveConfig();
        if (activeCfg != null)
            ApplyDifficultyToAllAlive(activeCfg);
    }

    private void ApplyDifficultyToAllAlive(Wave cfg)
    {
        ApplyWaveProjectileDamage(cfg);
        var alive = EnemyStateManager.AllActiveEnemies;
        for (int i = 0; i < alive.Count; i++)
        {
            if (alive[i])
                alive[i].ConfigureForWave(cfg);
        }
    }

    public GameObject GetMilestoneWeaponObject(string key)
    {
        return key switch
        {
            "tommy" or "tommygun" => tommyGun,
            "ak" or "ak47" => ak47,
            "shotgun" or "pump" => shotgun,
            "mg3" or "mg" => mg3,
            _ => null,
        };
    }

    public EnemyStateManager SpawnEnemyFromConsole(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (!prefab)
            return null;

        Wave cfg = GetActiveWaveConfig();
        if (cfg != null)
            ApplyWaveProjectileDamage(cfg);

        GameObject spawned = Instantiate(prefab, position, rotation);
        if (spawned.TryGetComponent<EnemyStateManager>(out var enemy))
        {
            if (cfg != null)
                enemy.ConfigureForWave(cfg);
            return enemy;
        }
        return null;
    }

    public void SetNextWaveFromConsole(int oneBasedWave, bool startImmediately)
    {
        if (waves == null || waves.Length == 0)
            return;

        int clampedIndex = Mathf.Clamp(oneBasedWave - 1, 0, waves.Length - 1);
        nextWave = clampedIndex;

        if (settings)
            settings.SetWave(true);

        if (startImmediately)
        {
            gameWon = false;
            StopAllCoroutines();
            if (abilities)
                abilities.SetActive(false);
            if (audioManager && !waveMusicStarted)
            {
                audioManager.PlayArenaMusic();
                waveMusicStarted = true;
            }

            var alive = EnemyStateManager.AllActiveEnemies;
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                if (alive[i])
                    Destroy(alive[i].gameObject);
            }

            StartCoroutine(SpawnWaveRoutine(waves[nextWave]));
        }
        else if (waveInfo && state == SpawnState.PickBoost)
        {
            waveInfo.SetText("Next wave: {0}", (float)(nextWave + 1));
        }
    }

    public void TriggerWinFromConsole()
    {
        if (gameWon)
            return;
        gameWon = true;
        TimeSpan time = TimeSpan.FromSeconds(timePlayed);
        string formattedTime = $"{(int)time.TotalMinutes:D2}:{time.Seconds:D2}";
        if (playerUI)
            playerUI.WinScreen(formattedTime);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        FirstWaveStarted = false;
        OnFirstWaveStarted = null;
    }

    private void Start()
    {
        FirstWaveStarted = false;
        CacheSpawnPosts();
        waveCountdown = timeBetweenWaves;
        pickWave = UnityEngine.Random.Range(5, 12);

        if (settings)
            settings.SetWave(true);
        AdvanceToNextWave();
    }

    private void CacheSpawnPosts()
    {
        int childCount = transform.childCount;
        spawnPosts = new Transform[childCount];
        for (int i = 0; i < childCount; i++)
            spawnPosts[i] = transform.GetChild(i);
    }

    private void Update()
    {
        if (gameWon || Time.timeScale == 0f)
            return;

        timePlayed += Time.deltaTime;

        bool abilitiesOpen = abilities && abilities.activeSelf;
        if (!abilitiesOpen && !waveMusicStarted)
        {
            if (audioManager)
                audioManager.PlayArenaMusic();
            waveMusicStarted = true;
        }

        int aliveEnemies = SceneCache.AliveEnemyCount;

        switch (state)
        {
            case SpawnState.PickBoost:
                if (!abilitiesOpen && aliveEnemies == 0)
                    EnterCountingState();
                break;

            case SpawnState.Counting:
                UpdateCountingState();
                break;

            case SpawnState.Spawning:
                UpdateAliveEnemiesHUD(aliveEnemies);
                break;

            case SpawnState.Waiting:
                if (aliveEnemies == 0)
                    OnWaveCleared();
                else
                    UpdateAliveEnemiesHUD(aliveEnemies);
                break;
        }
    }

    private void EnterCountingState()
    {
        state = SpawnState.Counting;
        waveCountdown = timeBetweenWaves;
        lastDisplayedCountdown = -1;
    }

    private void UpdateCountingState()
    {
        waveCountdown -= Time.deltaTime;
        if (waveCountdown <= 0f)
        {
            if (waves != null && nextWave >= 0 && nextWave < waves.Length)
                StartCoroutine(SpawnWaveRoutine(waves[nextWave]));
            waveCountdown = timeBetweenWaves;
            lastDisplayedCountdown = -1;
            return;
        }

        int seconds = Mathf.RoundToInt(waveCountdown + 1f);
        if (seconds != lastDisplayedCountdown)
        {
            lastDisplayedCountdown = seconds;
            lastDisplayedAlive = -1;
            if (waveInfo)
                waveInfo.SetText("{0}", seconds);
        }
    }

    private void OnWaveCleared()
    {
        if (waveInfo)
            waveInfo.text = "Choose new upgrade";
        lastDisplayedCountdown = -1;
        lastDisplayedAlive = -1;
        receivedWeapon = false;

        AdvanceToNextWave();

        if (secretDoor)
            secretDoor.SetActive(nextWave != pickWave);
    }

    private void AdvanceToNextWave()
    {
        state = SpawnState.PickBoost;
        nextWave++;

        if (waves == null || nextWave >= waves.Length)
        {
            gameWon = true;
            TimeSpan time = TimeSpan.FromSeconds(timePlayed);
            string formattedTime = $"{(int)time.TotalMinutes:D2}:{time.Seconds:D2}";
            if (playerUI)
                playerUI.WinScreen(formattedTime);
            nextWave = 0;
            return;
        }

        if (abilities)
        {
            abilities.SetActive(true);
            PushPlayerOutOfAbilities();
        }
        if (settings)
            settings.SetWave(true);

        if (!receivedWeapon)
        {
            TryUnlockMilestoneWeapon(nextWave);
            receivedWeapon = true;
        }
    }

    private void PushPlayerOutOfAbilities()
    {
        if (!abilities)
            return;

        Rigidbody playerRb = SceneCache.PlayerRb;
        GameObject playerRoot = SceneCache.PlayerRoot;
        if (!playerRb && !playerRoot)
            return;

        Collider[] abilityColliders = abilities.GetComponentsInChildren<Collider>(false);
        if (abilityColliders == null || abilityColliders.Length == 0)
            return;

        Bounds combined = abilityColliders[0].bounds;
        for (int i = 1; i < abilityColliders.Length; i++)
            combined.Encapsulate(abilityColliders[i].bounds);

        // Expand horizontally by player capsule radius + safety buffer
        const float pad = 0.85f;
        Bounds safeZone = combined;
        safeZone.Expand(new Vector3(pad * 2f, 0.8f, pad * 2f));

        Transform playerTr = playerRb ? playerRb.transform : playerRoot.transform;
        Vector3 playerPos = playerTr.position;

        // Check both combined zone overlap and direct penetration against any pedestal collider
        Collider playerCol = playerRoot ? playerRoot.GetComponentInChildren<Collider>() : null;
        bool overlapping = safeZone.Contains(playerPos);
        if (!overlapping && playerCol)
        {
            for (int i = 0; i < abilityColliders.Length; i++)
            {
                if (
                    Physics.ComputePenetration(
                        playerCol,
                        playerCol.transform.position,
                        playerCol.transform.rotation,
                        abilityColliders[i],
                        abilityColliders[i].transform.position,
                        abilityColliders[i].transform.rotation,
                        out _,
                        out _
                    )
                )
                {
                    overlapping = true;
                    break;
                }
            }
        }

        if (!overlapping)
            return;

        // Push horizontally outward along the shortest clear direction away from the ability cluster
        Vector3 away = playerPos - combined.center;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = abilities.transform.forward;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = Vector3.forward;
        away.Normalize();

        float exitRadius = Mathf.Max(combined.extents.x, combined.extents.z) + 1.35f;

        // Avoid pushing the player into the van or a nearby wall: test away, then perpendicular/opposite if blocked
        Vector3 bestDir = away;
        Vector3 castStart = new(combined.center.x, combined.center.y + 0.5f, combined.center.z);
        Vector3 right = new(-away.z, 0f, away.x);
        Vector3[] candidates = { away, right, -right, -away };
        int worldMask = ~(LayerMask.GetMask("WhatIsPlayer", "Weapon", "Ignore Raycast", "ExcludedProjectile"));
        for (int i = 0; i < candidates.Length; i++)
        {
            if (
                !Physics.SphereCast(
                    castStart,
                    0.45f,
                    candidates[i],
                    out RaycastHit hit,
                    exitRadius + 0.4f,
                    worldMask,
                    QueryTriggerInteraction.Ignore
                ) || hit.transform.IsChildOf(abilities.transform)
            )
            {
                bestDir = candidates[i];
                break;
            }
        }

        Vector3 safePos = new(
            combined.center.x + bestDir.x * exitRadius,
            Mathf.Max(playerPos.y, combined.min.y + 0.15f),
            combined.center.z + bestDir.z * exitRadius
        );

        if (playerRb)
        {
            playerRb.position = safePos;
            Vector3 vel = playerRb.linearVelocity;
            // Remove any velocity pointing back into the spawned pedestals and add a gentle outward shove
            float inward = Vector3.Dot(vel, -bestDir);
            if (inward > 0f)
                vel += bestDir * inward;
            vel += bestDir * 4.5f;
            playerRb.linearVelocity = vel;
        }
        else
        {
            playerTr.position = safePos;
        }
    }

    private void TryUnlockMilestoneWeapon(int waveIndex)
    {
        GameObject weaponObj = null;
        int slotIndex = -1;

        switch (waveIndex)
        {
            case 3:
                weaponObj = tommyGun;
                slotIndex = 1;
                break;
            case 6:
                weaponObj = ak47;
                slotIndex = 2;
                break;
            case 9:
                weaponObj = shotgun;
                slotIndex = 3;
                break;
            case 12:
                weaponObj = mg3;
                slotIndex = 4;
                break;
        }

        if (!weaponObj || !weaponHolder)
            return;

        weaponObj.transform.parent = weaponHolder.transform;
        if (weaponSwitching)
        {
            weaponSwitching.SetWeapons();
            weaponSwitching.Select(slotIndex);
        }
        StartCoroutine(WeaponPopUp());
    }

    private IEnumerator SpawnWaveRoutine(Wave wave)
    {
        if (!FirstWaveStarted)
        {
            FirstWaveStarted = true;
            OnFirstWaveStarted?.Invoke();
        }

        state = SpawnState.Spawning;
        Wave effectiveStats = GetActiveWaveConfig() ?? wave;
        ApplyWaveProjectileDamage(effectiveStats);

        WaitForSeconds spawnDelay = CoroutineWait.Seconds(wave.spawnRate);

        yield return SpawnBatch(magoObject, wave.magoCount, effectiveStats, spawnDelay);
        yield return SpawnBatch(runnerObject, wave.runnerCount, effectiveStats, spawnDelay);
        yield return SpawnBatch(ramboObject, wave.ramboCount, effectiveStats, spawnDelay);

        state = SpawnState.Waiting;
    }

    private void ApplyWaveProjectileDamage(Wave wave)
    {
        if (magoProjectile && magoProjectile.TryGetComponent<ProjectileScript>(out var magoProj))
            magoProj.damage = wave.magoDamage;
        if (ramboProjectile && ramboProjectile.TryGetComponent<ProjectileScript>(out var ramboProj))
            ramboProj.damage = wave.ramboDamage;
        if (ramboLeadProjectile && ramboLeadProjectile.TryGetComponent<ProjectileScript>(out var ramboLeadProj))
            ramboLeadProj.damage = wave.ramboDamage;
    }

    private IEnumerator SpawnBatch(GameObject prefab, int count, Wave wave, WaitForSeconds delay)
    {
        if (!prefab || count <= 0)
            yield break;

        for (int i = 0; i < count; i++)
        {
            GameObject spawned = SpawnAtNextPost(prefab);
            if (spawned && spawned.TryGetComponent<EnemyStateManager>(out var enemy))
                enemy.ConfigureForWave(wave);

            yield return delay;
        }
    }

    private GameObject SpawnAtNextPost(GameObject prefab)
    {
        if (spawnPosts == null || spawnPosts.Length == 0)
            return Instantiate(prefab, transform.position, Quaternion.identity);

        lastSpawnIndex = (lastSpawnIndex + 1) % spawnPosts.Length;
        return Instantiate(prefab, spawnPosts[lastSpawnIndex].position, Quaternion.identity);
    }

    private void UpdateAliveEnemiesHUD(int aliveEnemies)
    {
        if (aliveEnemies <= 0)
            return;
        if (aliveEnemies == lastDisplayedAlive && nextWave == lastDisplayedWave)
            return;

        lastDisplayedAlive = aliveEnemies;
        lastDisplayedWave = nextWave;
        lastDisplayedCountdown = -1;
        if (waveInfo)
            waveInfo.SetText("Wave {0}\nEnemies alive: {1}", (float)(nextWave + 1), (float)aliveEnemies);
    }

    public IEnumerator WeaponPopUp()
    {
        if (!weaponPopUp)
            yield break;
        weaponPopUp.SetActive(true);
        yield return CoroutineWait.Seconds(5f);
        weaponPopUp.SetActive(false);
    }
}
