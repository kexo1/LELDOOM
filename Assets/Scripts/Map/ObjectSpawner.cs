using UnityEngine;

public class ObjectSpawner : MonoBehaviour
{
    [SerializeField]
    private GameObject objectToInstantiate;

    [SerializeField]
    private float timeBetweenChecks = 60f;

    [SerializeField]
    private bool waitForFirstWave = true;

    [SerializeField]
    private bool spawnImmediatelyOnFirstWave;

    private float nextCheckTime;
    private bool spawningUnlocked;

    private void OnEnable()
    {
        WaveSpawner.OnFirstWaveStarted += HandleFirstWaveStarted;
    }

    private void OnDisable()
    {
        WaveSpawner.OnFirstWaveStarted -= HandleFirstWaveStarted;
    }

    private void Start()
    {
        if (waitForFirstWave && !WaveSpawner.FirstWaveStarted)
        {
            spawningUnlocked = false;

            // Remove any pre-placed child pickup so none exist before Wave 1 starts
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
        }
        else
        {
            spawningUnlocked = true;
            nextCheckTime = Time.time + timeBetweenChecks;
        }
    }

    private void HandleFirstWaveStarted()
    {
        if (!waitForFirstWave || spawningUnlocked)
            return;

        spawningUnlocked = true;
        if (spawnImmediatelyOnFirstWave)
        {
            SpawnObject();
        }
        nextCheckTime = Time.time + timeBetweenChecks;
    }

    private void Update()
    {
        if (!spawningUnlocked)
            return;

        if (Time.time >= nextCheckTime)
        {
            nextCheckTime = Time.time + timeBetweenChecks;

            int randomNumber = Random.Range(1, 3);
            if (randomNumber == 1)
            {
                SpawnObject();
            }
        }
    }

    private void SpawnObject()
    {
        // Check if the object has already been spawned
        if (transform.childCount == 0 && objectToInstantiate)
        {
            // Spawn the object as a child of the spawner
            Instantiate(objectToInstantiate, transform.position, Quaternion.identity, transform);
        }
    }
}
