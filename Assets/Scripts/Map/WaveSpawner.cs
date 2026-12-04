using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

public class WaveSpawner : MonoBehaviour
{
    [Header("Enemies")]
    [SerializeField] private GameObject magoObject;
    [SerializeField] private GameObject runnerObject;
    [SerializeField] private GameObject ramboObject;

    [Header("Projectiles")]
    [SerializeField] private GameObject magoProjectile;
    [SerializeField] private GameObject ramboProjectile;
    [SerializeField] private GameObject ramboLeadProjectile;

    [Header("Weapons")]
    [SerializeField] private WeaponSwitching weaponSwitching;
    [SerializeField] private GameObject tommyGun;
    [SerializeField] private GameObject ak47;
    [SerializeField] private GameObject shotgun;
    [SerializeField] private GameObject mg3;
    [SerializeField] private GameObject weaponHolder;

    [Header("Other")]
    [SerializeField] private PlayerUI playerUI;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private GameObject abilities;
    [SerializeField] private GameObject weaponPopUp;
    [SerializeField] private GameObject secretDoor;
    [SerializeField] private TMP_Text waveInfo;
    [SerializeField] private Settings settings;
    
    private float waveCountdown;
    private NavMeshAgent agent;
    private Mago magoScript;
    private Runner runnerScript;
    private Rambo ramboScript;
    private bool receivedWeapon = true;
    private Transform[] spawnPosts;
    private bool waveMusic = false;

    private int lastIndexUsed = 0;
    private int lastDisplayedCountdown = -1;
    private int lastDisplayedWave = -1;
    private int lastDisplayedAlive = -1;
    
    private enum SpawnState
    {
        Spawning,
        Waiting,
        Counting,
        PickBoost
    }

    [System.Serializable]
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

    public Wave[] waves;

    [Header("Wave Settings")]
    [SerializeField] private float timeBetweenWaves;
    [SerializeField] private SpawnState state = SpawnState.Counting;
    [SerializeField] private Dictionary<GameObject, int> enemyCounts = new();
    [SerializeField] private float timePlayed;
    [SerializeField] private int pickWave;
    public int nextWave = -1;
    

    private void Start()
    {
        waveCountdown = timeBetweenWaves;
        settings.SetWave(true);
        spawnPosts = GetComponentsInChildren<Transform>();
        pickWave = UnityEngine.Random.Range(5, 12);
        NextWave();
    }

    private void Update()
    {
        timePlayed += Time.deltaTime;

        int aliveEnemies = EnemyCount();
        bool anyEnemyAlive = aliveEnemies > 0;

        if (state == SpawnState.Waiting && !anyEnemyAlive)
        {
            waveInfo.text = "Choose new upgrade";
            lastDisplayedCountdown = -1;
            lastDisplayedAlive = -1;
            receivedWeapon = false;
            NextWave();

            if (nextWave == pickWave)
                secretDoor.SetActive(false);
            else
                secretDoor.SetActive(true);
        }

        if (waveCountdown <= 0 && state == SpawnState.Counting)
        {
            StartCoroutine(SpawnWave(waves[nextWave]));
            waveCountdown = timeBetweenWaves;
            lastDisplayedCountdown = -1;
        }
        else if (!anyEnemyAlive && !abilities.activeSelf && state != SpawnState.Spawning)
        {
            state = SpawnState.Counting;
            waveCountdown -= Time.deltaTime;
            int seconds = Mathf.RoundToInt(waveCountdown + 1);
            if (seconds != lastDisplayedCountdown)
            {
                lastDisplayedCountdown = seconds;
                lastDisplayedAlive = -1;
                waveInfo.text = seconds.ToString();
            }
        }

        if (!abilities.activeSelf && !waveMusic)
        {
            audioManager.PlayArenaMusic();
            waveMusic = true;
        }
        if (anyEnemyAlive && (aliveEnemies != lastDisplayedAlive || nextWave != lastDisplayedWave))
        {
            lastDisplayedAlive = aliveEnemies;
            lastDisplayedWave = nextWave;
            lastDisplayedCountdown = -1;
            waveInfo.text = $"Wave {nextWave + 1}\nEnemies alive: {aliveEnemies}";
        }
    }

    private bool EnemyIsAlive()
    {
        return EnemyCount() > 0;
    }

    private int EnemyCount()
    {
        return SceneCache.AliveEnemyCount;
    }

    private void NextWave()
    {
        state = SpawnState.PickBoost;
        nextWave++;

        if (nextWave >= waves.Length)
        {
            TimeSpan time = TimeSpan.FromSeconds(timePlayed);

            string formattedTime = string.Format("{0:D2}:{1:D2}", (int)time.TotalMinutes, time.Seconds);

            playerUI.WinScreen(formattedTime);
            nextWave = 0;
            return;
        }

        abilities.SetActive(true);
        settings.SetWave(true);

        if (!receivedWeapon)
        {
            if (nextWave == 3)
            {
                tommyGun.transform.parent = weaponHolder.transform;
                weaponSwitching.SetWeapons();
                weaponSwitching.Select(1);
                // Show player he got new weapon
                StartCoroutine(WeaponPopUp());
        
            } else if (nextWave == 6)
            {
                ak47.transform.parent = weaponHolder.transform;
                weaponSwitching.SetWeapons();
                weaponSwitching.Select(2);
                StartCoroutine(WeaponPopUp());
                
            } else if (nextWave == 9)
            {
                shotgun.transform.parent = weaponHolder.transform;
                weaponSwitching.SetWeapons();
                weaponSwitching.Select(3);
                StartCoroutine(WeaponPopUp());
                
            } else if (nextWave == 12)
            {
                mg3.transform.parent = weaponHolder.transform;
                weaponSwitching.SetWeapons();
                weaponSwitching.Select(4);
                StartCoroutine(WeaponPopUp());
            } 
            receivedWeapon = true;
        }
    }

    private IEnumerator SpawnWave(Wave _wave)
    {
        state = SpawnState.Spawning;

        // Set projectile damages for this wave
        if (magoProjectile != null && magoProjectile.TryGetComponent<ProjectileScript>(out var magoProj))
            magoProj.damage = _wave.magoDamage;
        if (ramboProjectile != null && ramboProjectile.TryGetComponent<ProjectileScript>(out var ramboProj))
            ramboProj.damage = _wave.ramboDamage;
        if (ramboLeadProjectile != null && ramboLeadProjectile.TryGetComponent<ProjectileScript>(out var ramboLeadProj))
            ramboLeadProj.damage = _wave.ramboDamage;

        // Initialize the enemy counts
        enemyCounts.Clear();
        enemyCounts.Add(magoObject, _wave.magoCount);
        enemyCounts.Add(runnerObject, _wave.runnerCount);
        enemyCounts.Add(ramboObject, _wave.ramboCount);

        // Spawn enemies and configure each instance (without mutating prefab assets)
        foreach (var kvp in enemyCounts)
        {
            GameObject enemyPrefab = kvp.Key;
            int count = kvp.Value;

            for (int i = 0; i < count; i++)
            {
                GameObject spawned = SpawnEnemy(enemyPrefab);
                ConfigureEnemyInstance(spawned, enemyPrefab.name, _wave);
                yield return new WaitForSeconds(_wave.spawnRate);
            }
        }
        
        state = SpawnState.Waiting;
        enemyCounts.Clear();
        yield break;
    }

    private void ConfigureEnemyInstance(GameObject spawned, string prefabName, Wave _wave)
    {
        if (prefabName == "Mago")
        {
            magoScript = spawned.GetComponent<Mago>();
            magoScript.ability = _wave.magoAbility;
            magoScript.timeBetweenAttacks = _wave.magoAttackSpeed;
            magoScript.abilityProjectileCount = _wave.magoProjectileCount;
            magoScript.abilityProjectileDegree = _wave.magoProjectileDegree;

            agent = spawned.GetComponent<NavMeshAgent>();
            agent.speed = _wave.magoSpeed;
        }
        else if (prefabName == "Runner")
        {
            runnerScript = spawned.GetComponent<Runner>();
            runnerScript.damage = _wave.runnerDamage;
            runnerScript.timeBetweenAttacks = _wave.runnerAttackSpeed;
            runnerScript.ability = _wave.runnerAbility;
            runnerScript.dashSpeedMultiplier = _wave.runnerDashSpeedMultiplier;

            agent = spawned.GetComponent<NavMeshAgent>();
            agent.speed = _wave.runnerSpeed;
            agent.acceleration = _wave.runnerSpeed * 5;
        }
        else if (prefabName == "Rambo")
        {
            ramboScript = spawned.GetComponent<Rambo>();
            ramboScript.timeBetweenAttacks = _wave.ramboAttackSpeed;
            ramboScript.reloadTime = _wave.ramboReloadTime;
            ramboScript.maxAmmo = _wave.ramboMaxAmmo;
            ramboScript.ability = _wave.ramboAbility;

            agent = spawned.GetComponent<NavMeshAgent>();
            agent.speed = _wave.ramboSpeed;
            agent.acceleration = _wave.ramboSpeed * 8;
        }
    }

    private GameObject SpawnEnemy(GameObject _enemy)
    {
        // Generate a random position for spawning enemies
        lastIndexUsed++;

        if (lastIndexUsed >= spawnPosts.Length)
            lastIndexUsed = 1;

        return Instantiate(_enemy, spawnPosts[lastIndexUsed].transform.position, Quaternion.identity);
    }

    public IEnumerator WeaponPopUp()
    {
        weaponPopUp.SetActive(true);
        yield return new WaitForSeconds(5);
        weaponPopUp.SetActive(false);
    }
}