using UnityEngine;

/// <summary>
/// Controls match rain activation AND keeps the localized zero-physics rain emitter
/// snapped to a coarse world-space grid around the player (never tied to camera rotation
/// or smooth per-frame following, so raindrops feel 100% locked to the world while costing
/// ~60% fewer particles and 0 PhysX collisions).
/// </summary>
public class RainChance : MonoBehaviour
{
    [SerializeField]
    private GameObject rain;

    [Header("World-Grid Localized Rain")]
    [Tooltip(
        "Keeps rain localized around the player on a coarse world grid instead of rendering across the entire 100x100m map."
    )]
    [SerializeField]
    private bool localizeAroundPlayer = true;

    [Tooltip("Height above the player where raindrops spawn.")]
    [Range(14f, 35f)]
    [SerializeField]
    private float spawnHeightAbovePlayer = 22f;

    [Tooltip(
        "World-space grid cell size (meters). Snapping to discrete cells prevents the emitter from sliding smoothly with you."
    )]
    [Range(4f, 16f)]
    [SerializeField]
    private float worldGridStep = 8f;

    [Tooltip("Shifts the spawn volume upwind so wind-slanted rain lands directly over your current grid cell.")]
    [Range(0f, 1.2f)]
    [SerializeField]
    private float upwindCompensation = 0.50f;

    private bool initialized;
    private Transform rainTransform;
    private Transform playerTarget;
    private PsxPineWindController cachedWind;
    private ArenaFogController cachedFog;
    private Vector3Int lastGridCell = new(int.MinValue, int.MinValue, int.MinValue);
    private bool hasSnappedToPlayer;

    public bool IsRaining
    {
        get
        {
            EnsureInitialized();
            return (rain ? rain : gameObject).activeSelf;
        }
    }

    private void Awake()
    {
        ApplyArenaTerrainOptimizations();
        RainExclusionZone.EnsureArenaZonesExist(forceRebuild: false);
        EnsureInitialized();
        cachedFog = ArenaFogController.EnsureExists();
        if (cachedFog)
            cachedFog.SetRainState(IsRaining, instant: true);
    }

    private void Start()
    {
        EnsureInitialized();
        if (IsRaining)
            SnapEmitterToViewer(prewarm: true);
    }

    private void LateUpdate()
    {
        if (!localizeAroundPlayer)
            return;

        GameObject target = rain ? rain : gameObject;
        if (!target || !target.activeInHierarchy)
            return;

        UpdateEmitterGridPosition(forceSnap: !hasSnappedToPlayer);
    }

    public void EnsureInitialized()
    {
        if (initialized)
            return;
        initialized = true;

        GameObject target = rain ? rain : gameObject;
        if (target)
            rainTransform = target.transform;

        if (!rain)
            return;
        int randomNumber = Random.Range(1, 4);
        if (randomNumber < 3)
        {
            rain.SetActive(false);
        }
        else
        {
            SnapEmitterToViewer(prewarm: false);
        }
    }

    public void SetRain(bool active)
    {
        initialized = true;
        GameObject target = rain ? rain : gameObject;
        if (!target)
            return;

        rainTransform = target.transform;
        RainExclusionZone.EnsureArenaZonesExist(forceRebuild: false);

        if (!cachedWind)
            cachedWind = FindAnyObjectByType<PsxPineWindController>();
        if (!cachedFog)
            cachedFog = ArenaFogController.EnsureExists();

        if (active)
        {
            target.SetActive(true);
            if (cachedWind)
            {
                cachedWind.OnRainStateChanged(true, instant: false);
                cachedWind.ForceSyncWeatherParticles();
            }
            if (cachedFog)
                cachedFog.SetRainState(true, instant: false);
            SnapEmitterToViewer(prewarm: true);

            AudioSource[] sources = target.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                if (!sources[i].isPlaying && sources[i].clip)
                    sources[i].Play();
            }
        }
        else
        {
            target.SetActive(false);
            if (cachedWind)
                cachedWind.OnRainStateChanged(false, instant: false);
            if (cachedFog)
                cachedFog.SetRainState(false, instant: false);
        }
    }

    private void SnapEmitterToViewer(bool prewarm)
    {
        hasSnappedToPlayer = false;
        lastGridCell = new Vector3Int(int.MinValue, int.MinValue, int.MinValue);
        UpdateEmitterGridPosition(forceSnap: true);

        if (prewarm)
        {
            if (!cachedWind)
                cachedWind = FindAnyObjectByType<PsxPineWindController>();
            if (cachedWind)
                cachedWind.ForceSyncWeatherParticles();

            GameObject target = rain ? rain : gameObject;
            if (target && target.activeInHierarchy)
            {
                ParticleSystem[] systems = target.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    systems[i].Clear(true);
                    systems[i].Simulate(1.1f, true, true);
                    systems[i].Play(true);
                }
            }
        }
    }

    private void UpdateEmitterGridPosition(bool forceSnap)
    {
        if (!rainTransform)
        {
            GameObject target = rain ? rain : gameObject;
            if (!target)
                return;
            rainTransform = target.transform;
        }

        if (!playerTarget)
        {
            if (SceneCache.PlayerObject)
                playerTarget = SceneCache.PlayerObject;
            else if (SceneCache.PlayerCamera)
                playerTarget = SceneCache.PlayerCamera.transform;
            else
                return;
        }

        Vector3 p = playerTarget.position;

        Vector3 windOffset = Vector3.zero;
        if (!cachedWind)
            cachedWind = FindAnyObjectByType<PsxPineWindController>();

        if (cachedWind && cachedWind.affectRainAndClouds && upwindCompensation > 0.001f)
        {
            Vector3 wf = cachedWind.transform.forward;
            Vector3 windDir = new(wf.x, 0f, wf.z);
            if (windDir.sqrMagnitude > 0.001f)
                windDir.Normalize();

            float rainHorizontalSpeed = cachedWind.GetRainHorizontalSpeed();
            float fallDurationEstimate = spawnHeightAbovePlayer / 30f;
            windOffset = -windDir * (rainHorizontalSpeed * fallDurationEstimate * upwindCompensation);
        }

        float step = Mathf.Max(2f, worldGridStep);
        const float yStep = 4f;

        int cellX = Mathf.RoundToInt((p.x + windOffset.x) / step);
        int cellY = Mathf.RoundToInt(p.y / yStep);
        int cellZ = Mathf.RoundToInt((p.z + windOffset.z) / step);
        Vector3Int cell = new(cellX, cellY, cellZ);

        if (!forceSnap && hasSnappedToPlayer && cell == lastGridCell)
            return;

        hasSnappedToPlayer = true;
        lastGridCell = cell;
        rainTransform.position = new Vector3(cellX * step, cellY * yStep + spawnHeightAbovePlayer, cellZ * step);
    }

    private static void ApplyArenaTerrainOptimizations()
    {
        // Disable needless motion vectors & enable offscreen frustum culling on looping ambient particles
        // (never disable lightProbeUsage on Lit particles like GroundFog or swap materials that use custom soft-additive!)
        ParticleSystemRenderer[] psRenderers = FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include);
        for (int i = 0; i < psRenderers.Length; i++)
        {
            ParticleSystemRenderer psr = psRenderers[i];
            if (!psr)
                continue;

            psr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

            if (psr.TryGetComponent(out ParticleSystem ps))
            {
                var main = ps.main;
                if (
                    main.loop
                    && main.cullingMode == ParticleSystemCullingMode.AlwaysSimulate
                    && !psr.gameObject.name.Contains("Rain")
                )
                    main.cullingMode = ParticleSystemCullingMode.PauseAndCatchup;
            }
        }
    }
}
