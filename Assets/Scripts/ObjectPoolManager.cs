using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight, zero-allocation scene-scoped object pool for combat VFX and enemy projectiles.
/// Automatically cleans up when scenes unload (e.g., Respawn / Main Menu).
/// </summary>
public class ObjectPoolManager : MonoBehaviour
{
    private sealed class PooledItem : MonoBehaviour
    {
        public EntityId prefabId;
        public int generation;
        public bool isInPool;
        public Rigidbody cachedRigidbody;
        public ProjectileScript cachedProjectile;
        public ParticleSystem rootParticle;
        public ParticleSystem[] allParticles;
        public TrailRenderer[] allTrails;
        public float defaultParticleDuration;

        public void CacheComponents(EntityId id)
        {
            prefabId = id;
            cachedRigidbody = GetComponent<Rigidbody>();
            cachedProjectile = GetComponent<ProjectileScript>();
            rootParticle = GetComponent<ParticleSystem>();
            allParticles = GetComponentsInChildren<ParticleSystem>(true);
            allTrails = GetComponentsInChildren<TrailRenderer>(true);

            if (allParticles != null)
            {
                for (int i = 0; i < allParticles.Length; i++)
                {
                    var main = allParticles[i].main;
                    if (main.stopAction == ParticleSystemStopAction.Destroy)
                        main.stopAction = ParticleSystemStopAction.None;
                }
            }

            if (rootParticle != null)
            {
                defaultParticleDuration = rootParticle.main.duration + rootParticle.main.startLifetime.constantMax;
                if (defaultParticleDuration <= 0.05f) defaultParticleDuration = 1f;
            }
            else if (allParticles != null && allParticles.Length > 0)
            {
                float maxDur = 1f;
                for (int i = 0; i < allParticles.Length; i++)
                {
                    float d = allParticles[i].main.duration;
                    if (d > maxDur) maxDur = d;
                }
                defaultParticleDuration = maxDur;
            }
            else
            {
                defaultParticleDuration = 1f;
            }
        }
    }

    private struct ReturnTimer
    {
        public PooledItem item;
        public int generation;
        public float returnAtTime;
    }

    private static ObjectPoolManager instance;
    private readonly Dictionary<EntityId, Stack<PooledItem>> pools = new Dictionary<EntityId, Stack<PooledItem>>(16);
    private readonly Dictionary<EntityId, ProjectileScript> templateProjectiles = new Dictionary<EntityId, ProjectileScript>(8);
    private readonly List<ReturnTimer> timers = new List<ReturnTimer>(64);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    private static ObjectPoolManager EnsureInstance()
    {
        if (instance == null)
        {
            var go = new GameObject("[ObjectPoolManager]");
            instance = go.AddComponent<ObjectPoolManager>();
        }
        return instance;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void Update()
    {
        float now = Time.time;
        for (int i = timers.Count - 1; i >= 0; i--)
        {
            var timer = timers[i];
            if (timer.item == null || timer.item.isInPool || timer.item.generation != timer.generation)
            {
                SwapRemoveTimer(i);
                continue;
            }

            if (now >= timer.returnAtTime)
            {
                ReturnInternal(timer.item);
                SwapRemoveTimer(i);
            }
        }
    }

    private void SwapRemoveTimer(int index)
    {
        int last = timers.Count - 1;
        if (index != last)
            timers[index] = timers[last];
        timers.RemoveAt(last);
    }

    private PooledItem Acquire(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        EntityId id = prefab.GetEntityId();
        if (!pools.TryGetValue(id, out var stack))
        {
            stack = new Stack<PooledItem>(16);
            pools[id] = stack;
        }

        PooledItem item = null;
        while (stack.Count > 0 && item == null)
        {
            item = stack.Pop();
        }

        if (item == null)
        {
            GameObject created = Instantiate(prefab, position, rotation, transform);
            if (!created.activeSelf)
                created.SetActive(true);
            item = created.GetComponent<PooledItem>();
            if (item == null)
                item = created.AddComponent<PooledItem>();
            item.CacheComponents(id);
        }
        else
        {
            Transform t = item.transform;
            t.SetPositionAndRotation(position, rotation);
            item.gameObject.SetActive(true);
        }

        item.isInPool = false;
        item.generation++;
        return item;
    }

    private void ReturnInternal(PooledItem item)
    {
        if (item == null || item.isInPool) return;

        item.isInPool = true;
        item.generation++;

        if (item.cachedRigidbody != null && !item.cachedRigidbody.isKinematic)
        {
            item.cachedRigidbody.linearVelocity = Vector3.zero;
            item.cachedRigidbody.angularVelocity = Vector3.zero;
        }

        if (item.allParticles != null)
        {
            for (int i = 0; i < item.allParticles.Length; i++)
            {
                if (item.allParticles[i] != null)
                    item.allParticles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        if (item.allTrails != null)
        {
            for (int i = 0; i < item.allTrails.Length; i++)
            {
                if (item.allTrails[i] != null)
                    item.allTrails[i].Clear();
            }
        }

        item.gameObject.SetActive(false);

        if (!pools.TryGetValue(item.prefabId, out var stack))
        {
            stack = new Stack<PooledItem>(16);
            pools[item.prefabId] = stack;
        }
        stack.Push(item);
    }

    /// <summary>
    /// Spawns a pooled particle VFX prefab, replays its ParticleSystem(s), and auto-returns it after its duration.
    /// Optionally overrides burst[0] count (used for damage-scaled blood hits).
    /// </summary>
    public static void SpawnParticle(GameObject prefab, Vector3 position, Quaternion rotation, float overrideDuration = -1f, int burstCount = -1)
    {
        if (prefab == null) return;

        var mgr = EnsureInstance();
        PooledItem item = mgr.Acquire(prefab, position, rotation);

        if (item.rootParticle != null)
        {
            if (burstCount >= 0)
            {
                var emission = item.rootParticle.emission;
                emission.SetBurst(0, new ParticleSystem.Burst(0f, burstCount));
            }
            item.rootParticle.Clear(true);
            item.rootParticle.Play(true);
        }
        else if (item.allParticles != null)
        {
            for (int i = 0; i < item.allParticles.Length; i++)
            {
                if (item.allParticles[i] != null)
                {
                    item.allParticles[i].Clear(true);
                    item.allParticles[i].Play(true);
                }
            }
        }

        float lifetime = overrideDuration > 0f ? overrideDuration : item.defaultParticleDuration;
        mgr.timers.Add(new ReturnTimer
        {
            item = item,
            generation = item.generation,
            returnAtTime = Time.time + lifetime
        });
    }

    /// <summary>
    /// Spawns a pooled enemy projectile, resets Rigidbody/Trails/Particles, syncs current wave damage
    /// from the template projectile, and schedules automatic return after lifetime seconds.
    /// </summary>
    public static Rigidbody SpawnProjectile(GameObject templatePrefab, Vector3 position, Quaternion rotation, float lifetime)
    {
        if (templatePrefab == null) return null;

        var mgr = EnsureInstance();
        PooledItem item = mgr.Acquire(templatePrefab, position, rotation);

        if (item.cachedRigidbody != null && !item.cachedRigidbody.isKinematic)
        {
            item.cachedRigidbody.linearVelocity = Vector3.zero;
            item.cachedRigidbody.angularVelocity = Vector3.zero;
        }

        if (item.allTrails != null)
        {
            for (int i = 0; i < item.allTrails.Length; i++)
            {
                if (item.allTrails[i] != null)
                    item.allTrails[i].Clear();
            }
        }

        if (item.allParticles != null)
        {
            for (int i = 0; i < item.allParticles.Length; i++)
            {
                if (item.allParticles[i] != null)
                {
                    item.allParticles[i].Clear(true);
                    item.allParticles[i].Play(true);
                }
            }
        }

        if (item.cachedProjectile != null)
        {
            EntityId id = templatePrefab.GetEntityId();
            if (!mgr.templateProjectiles.TryGetValue(id, out var templateProj) || templateProj == null)
            {
                templatePrefab.TryGetComponent(out templateProj);
                mgr.templateProjectiles[id] = templateProj;
            }

            int currentDamage = templateProj != null ? templateProj.damage : item.cachedProjectile.damage;
            item.cachedProjectile.ResetForSpawn(currentDamage);
        }

        mgr.timers.Add(new ReturnTimer
        {
            item = item,
            generation = item.generation,
            returnAtTime = Time.time + lifetime
        });

        return item.cachedRigidbody;
    }

    /// <summary>
    /// Returns a pooled GameObject back to its pool, or destroys it if it wasn't created by the pool.
    /// </summary>
    public static void Return(GameObject obj)
    {
        if (obj == null) return;

        if (instance != null && obj.TryGetComponent<PooledItem>(out var item))
        {
            instance.ReturnInternal(item);
        }
        else
        {
            Destroy(obj);
        }
    }
}
