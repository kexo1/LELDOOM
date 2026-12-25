using UnityEngine;

/// <summary>
/// Unified "Wind Fan" scene controller for LELDOOM PSX Pine trees AND Ground Foliage
/// (Terrain grass, flowers, and shrubs using Stylized Grass Shader).
/// Runs once per frame on CPU (~0.002 ms) and drives all vegetation via GPU globals.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class PsxPineWindController : MonoBehaviour
{
    public enum WindProfileId
    {
        CalmAir = 0,
        LightWind = 1,
        ModerateBreeze = 2,
        StrongGusty = 3,
        HeavyRainstorm = 4,
    }

    [System.Serializable]
    public struct WindProfile
    {
        public string name;

        [Range(0f, 6f)]
        public float windStrength;

        [Range(0f, 3f)]
        public float gustStrength;

        [Range(0.03f, 1.0f)]
        public float gustFrequency;

        [Range(0f, 1f)]
        public float gustIrregularity;

        [Range(0f, 4f)]
        public float trunkSway;

        [Range(0.1f, 3f)]
        public float trunkSpeed;

        [Range(0f, 4f)]
        public float branchSway;

        [Range(0f, 4f)]
        public float branchTurbulence;

        [Range(0.1f, 3f)]
        public float branchSpeed;

        [Range(0f, 3f)]
        public float foliageStrength;

        [Range(0.1f, 3f)]
        public float foliageSpeed;

        [Range(0f, 3f)]
        public float rainWindMultiplier;

        [Range(0f, 3f)]
        public float cloudWindMultiplier;

        [Range(0f, 45f)]
        public float directionWanderDeg;

        [Range(0.01f, 0.3f)]
        public float directionWanderSpeed;
    }

    [Header("Startup Randomization & Weather")]
    [Tooltip("Randomizes wind profile (stronger when raining) and compass direction on each match start.")]
    public bool randomizeOnStart = true;

    [Tooltip("Slowly veers and backs the wind direction over time during gameplay, just like real outdoor wind.")]
    public bool driftDirectionOverTime = true;

    [Tooltip("Currently active wind profile index (0..4).")]
    public WindProfileId activeProfile = WindProfileId.LightWind;

    [Header("Live Active Wind Values (Rotate object in Scene View!)")]
    [Tooltip("Base steady wind force. 2.0 = Light Wind, 4.6 = Heavy Rainstorm.")]
    [Range(0f, 6f)]
    public float windStrength = 2.0f;

    [Tooltip("Extra wind push added during rolling irregular gusts.")]
    [Range(0f, 3f)]
    public float gustStrength = 0.55f;

    [Tooltip("How often irregular gusts roll through the forest.")]
    [Range(0.03f, 1.0f)]
    public float gustFrequency = 0.11f;

    [Tooltip("0 = steady breeze, 1 = natural irregular lulls and smooth gust swells.")]
    [Range(0f, 1f)]
    public float gustIrregularity = 0.68f;

    [Header("Trunk Sway (Moves Trunk & Leaves Together)")]
    [Range(0f, 4f)]
    public float trunkSway = 0.90f;

    [Range(0.1f, 3f)]
    public float trunkSpeed = 1.00f;

    [Header("Branch & Leaf Physics")]
    [Range(0f, 4f)]
    public float branchSway = 1.10f;

    [Range(0f, 4f)]
    public float branchTurbulence = 1.05f;

    [Range(0.1f, 3f)]
    public float branchSpeed = 0.45f;

    [Header("Ground Foliage (Grass, Flowers & Bush Shrubs)")]
    [Tooltip("Drives Terrain grass, flowers, and Stylized Grass shrubs in the exact same wind direction & gusts!")]
    public bool affectGroundFoliage = true;

    [Tooltip("Strength multiplier for grass, flowers, and shrub wind bending.")]
    [Range(0f, 3f)]
    public float groundFoliageStrength = 1.0f;

    [Tooltip("Speed multiplier for grass, flowers, and shrub wave animation.")]
    [Range(0.1f, 3f)]
    public float groundFoliageSpeed = 1.0f;

    [Header("Rain & Clouds")]
    [Tooltip(
        "Slants falling Rain particles and drifts SpookyCloudDome + Cloud particles along live wind direction & gusts."
    )]
    public bool affectRainAndClouds = true;

    [Tooltip("How strongly wind slants falling rain streaks.")]
    [Range(0f, 3f)]
    public float rainWindMultiplier = 1.0f;

    [Tooltip("How fast SpookyCloudDome and Cloud particles drift with the wind.")]
    [Range(0f, 3f)]
    public float cloudWindMultiplier = 1.0f;

    [Header("Live Wind Direction Drift")]
    [Tooltip("How many degrees left/right the wind direction slowly wanders around its base compass heading.")]
    [Range(0f, 45f)]
    public float directionWanderDeg = 16f;

    [Tooltip("How slowly the wind compass direction drifts over time.")]
    [Range(0.01f, 0.3f)]
    public float directionWanderSpeed = 0.04f;

    [Header("5 Wind Profiles (Editable Presets)")]
    public WindProfile[] profiles;

    [Header("Gizmo")]
    [Range(0.5f, 10f)]
    public float gizmoScale = 2.5f;

    // PSX Pine shader globals
    private static readonly int WindDirID = Shader.PropertyToID("_PSXPine_WindDir");
    private static readonly int TrunkParamsID = Shader.PropertyToID("_PSXPine_TrunkParams");
    private static readonly int BranchParamsID = Shader.PropertyToID("_PSXPine_BranchParams");
    private static readonly int PhaseTimeID = Shader.PropertyToID("_PSXPine_PhaseTime");

    // Stylized Grass Shader & LELDOOM Indirect Grass globals (drives Grass, Flowers & Shrubs!)
    private static readonly int GrassWindParamsID = Shader.PropertyToID("_GlobalWindParams");
    private static readonly int GrassWindDirID = Shader.PropertyToID("_GlobalWindDirection");
    private static readonly int GrassWindGustID = Shader.PropertyToID("_GlobalWindGust");
    private static readonly int GrassWindWavesID = Shader.PropertyToID("_GlobalWindWaves");
    private static readonly int GrassFadeID = Shader.PropertyToID("_GlobalGrassFade");

    // SpookyCloudDome procedural sky dome global
    private static readonly int CloudWindID = Shader.PropertyToID("_PSXPine_CloudWind");

    [SerializeField, HideInInspector]
    private int profileVersion;
    private const int CurrentProfileVersion = 7;

    private float noiseSeedA = 17.3f;
    private float noiseSeedB = 83.7f;
    private float baseYawDeg;
    private bool baseYawInitialized;

    // Smoothly integrated phase & scroll accumulators (prevents _Time.y * speed jumps and rotating-dir UV blowup!)
    private float trunkPhaseTime;
    private float branchPhaseTime;
    private float foliagePhaseTime;
    private float grassWave1Phase;
    private float grassWave2Phase;
    private float grassWave3Phase;
    private Vector2 cloudScrollOffset;
    private double lastEditorTimestamp;
    private float lastUploadedGrassDetailDist = -1f;

    // Cached scene rain & cloud ParticleSystems (zero per-frame Find calls!)
    private ParticleSystem[] cachedRainSystems;
    private ParticleSystem[] cachedCloudSystems;
    private bool weatherParticlesCached;

    // Throttle ParticleSystem velocity writes (~6 Hz) so Unity doesn't stall on SyncJobs() every frame!
    private float nextParticleUpdateTime;
    private Vector2 lastAppliedRainVel;
    private Vector2 lastAppliedCloudVel;
    private bool hasAppliedParticleVel;

    // Smooth inertial damping on wind & gusts
    private float smoothedWind;
    private float smoothedWindVel;
    private float smoothedGust;
    private float smoothedGustVel;
    private bool windFilterInitialized;

    private bool isBlendingProfile;
    private WindProfile targetBlendProfile;
    private const float BlendSpeed = 2.6f;

    public float CurrentLiveWind { get; private set; }
    public float CurrentGustBurst { get; private set; }

    private void Reset()
    {
        profileVersion = 0;
        profiles = null;
        EnsureDefaultProfiles();
        ApplyProfile((int)WindProfileId.LightWind, instant: true);
    }

    private void OnEnable()
    {
        EnsureDefaultProfiles();
        lastEditorTimestamp = Time.realtimeSinceStartupAsDouble;
        lastUploadedGrassDetailDist = -1f;
        windFilterInitialized = false;
        weatherParticlesCached = false;
        hasAppliedParticleVel = false;
        nextParticleUpdateTime = 0f;
        if (!Application.isPlaying)
        {
            baseYawDeg = transform.eulerAngles.y;
            baseYawInitialized = true;
        }
        CacheWeatherParticles();
        StepSimulation(0.016f);
    }

    private void Start()
    {
        EnsureDefaultProfiles();
        if (!Application.isPlaying)
            return;

        noiseSeedA = Random.Range(5f, 500f);
        noiseSeedB = Random.Range(505f, 995f);
        windFilterInitialized = false;

        if (randomizeOnStart)
        {
            baseYawDeg = Random.Range(0f, 360f);
            baseYawInitialized = true;
            transform.rotation = Quaternion.Euler(0f, baseYawDeg, 0f);

            RainChance rain = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);
            bool raining = rain && rain.IsRaining;
            RollWeatherProfile(raining, instant: true);
        }
        else
        {
            baseYawDeg = transform.eulerAngles.y;
            baseYawInitialized = true;
        }

        StepSimulation(0f);
        ForceSyncWeatherParticles();
    }

    private void OnValidate()
    {
        EnsureDefaultProfiles();
        StepSimulation(0f);
    }

    private void Update()
    {
        float dt;
        if (Application.isPlaying)
        {
            dt = Time.deltaTime;
            if (!baseYawInitialized)
            {
                baseYawDeg = transform.eulerAngles.y;
                baseYawInitialized = true;
            }

            if (isBlendingProfile)
                StepProfileBlend(dt);

            if (driftDirectionOverTime && directionWanderDeg > 0.01f && dt > 0f)
            {
                float t = Time.time;
                float slowWander = (Mathf.PerlinNoise(noiseSeedB, t * directionWanderSpeed) - 0.5f) * 2f;
                float targetYaw = baseYawDeg + slowWander * directionWanderDeg;
                Quaternion desiredRot = Quaternion.Euler(0f, targetYaw, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, 1f - Mathf.Exp(-0.8f * dt));
            }
        }
        else
        {
            double now = Time.realtimeSinceStartupAsDouble;
            dt = Mathf.Clamp((float)(now - lastEditorTimestamp), 0f, 0.05f);
            lastEditorTimestamp = now;
        }

        StepSimulation(dt);
    }

    private void OnDisable()
    {
        Shader.SetGlobalVector(TrunkParamsID, Vector4.zero);
        Shader.SetGlobalVector(GrassWindParamsID, Vector4.zero);
        Shader.SetGlobalVector(GrassWindGustID, Vector4.zero);
        Shader.SetGlobalVector(GrassWindWavesID, Vector4.zero);
        Shader.SetGlobalVector(CloudWindID, Vector4.zero);
    }

    public void OnRainStateChanged(bool isRaining, bool instant = false)
    {
        RollWeatherProfile(isRaining, instant);
    }

    public void RollWeatherProfile(bool isRaining, bool instant)
    {
        EnsureDefaultProfiles();

        WindProfileId chosen;
        float r = Random.value;

        if (isRaining)
        {
            chosen = r < 0.38f ? WindProfileId.StrongGusty : WindProfileId.HeavyRainstorm;
        }
        else
        {
            // Clear weather always has some wind (Calm Air stays available manually, never rolled randomly)
            if (r < 0.45f)
                chosen = WindProfileId.LightWind;
            else if (r < 0.82f)
                chosen = WindProfileId.ModerateBreeze;
            else
                chosen = WindProfileId.StrongGusty;
        }

        ApplyProfile((int)chosen, instant);
    }

    public void RandomizeDirection()
    {
        baseYawDeg = Random.Range(0f, 360f);
        baseYawInitialized = true;
        transform.rotation = Quaternion.Euler(0f, baseYawDeg, 0f);
        StepSimulation(0f);
    }

    public void ApplyProfile(int index, bool instant = true)
    {
        EnsureDefaultProfiles();
        if (profiles == null || profiles.Length == 0)
            return;

        index = Mathf.Clamp(index, 0, profiles.Length - 1);
        activeProfile = (WindProfileId)index;
        WindProfile p = profiles[index];

        if (instant || !Application.isPlaying)
        {
            isBlendingProfile = false;
            CopyProfileToLive(p);
            windFilterInitialized = false;
            StepSimulation(0f);
            if (Application.isPlaying)
                ForceSyncWeatherParticles();
        }
        else
        {
            targetBlendProfile = p;
            isBlendingProfile = true;
            nextParticleUpdateTime = 0f;
        }
    }

    private void CopyProfileToLive(WindProfile p)
    {
        windStrength = p.windStrength;
        gustStrength = p.gustStrength;
        gustFrequency = p.gustFrequency;
        gustIrregularity = p.gustIrregularity;
        trunkSway = p.trunkSway;
        trunkSpeed = p.trunkSpeed;
        branchSway = p.branchSway;
        branchTurbulence = p.branchTurbulence;
        branchSpeed = p.branchSpeed;
        groundFoliageStrength = p.foliageStrength;
        groundFoliageSpeed = p.foliageSpeed;
        rainWindMultiplier = p.rainWindMultiplier;
        cloudWindMultiplier = p.cloudWindMultiplier;
        directionWanderDeg = p.directionWanderDeg;
        directionWanderSpeed = p.directionWanderSpeed;
    }

    private void StepProfileBlend(float dt)
    {
        float k = 1f - Mathf.Exp(-BlendSpeed * dt);
        windStrength = Mathf.Lerp(windStrength, targetBlendProfile.windStrength, k);
        gustStrength = Mathf.Lerp(gustStrength, targetBlendProfile.gustStrength, k);
        gustFrequency = Mathf.Lerp(gustFrequency, targetBlendProfile.gustFrequency, k);
        gustIrregularity = Mathf.Lerp(gustIrregularity, targetBlendProfile.gustIrregularity, k);
        trunkSway = Mathf.Lerp(trunkSway, targetBlendProfile.trunkSway, k);
        trunkSpeed = Mathf.Lerp(trunkSpeed, targetBlendProfile.trunkSpeed, k);
        branchSway = Mathf.Lerp(branchSway, targetBlendProfile.branchSway, k);
        branchTurbulence = Mathf.Lerp(branchTurbulence, targetBlendProfile.branchTurbulence, k);
        branchSpeed = Mathf.Lerp(branchSpeed, targetBlendProfile.branchSpeed, k);
        groundFoliageStrength = Mathf.Lerp(groundFoliageStrength, targetBlendProfile.foliageStrength, k);
        groundFoliageSpeed = Mathf.Lerp(groundFoliageSpeed, targetBlendProfile.foliageSpeed, k);
        rainWindMultiplier = Mathf.Lerp(rainWindMultiplier, targetBlendProfile.rainWindMultiplier, k);
        cloudWindMultiplier = Mathf.Lerp(cloudWindMultiplier, targetBlendProfile.cloudWindMultiplier, k);
        directionWanderDeg = Mathf.Lerp(directionWanderDeg, targetBlendProfile.directionWanderDeg, k);
        directionWanderSpeed = Mathf.Lerp(directionWanderSpeed, targetBlendProfile.directionWanderSpeed, k);

        if (
            Mathf.Abs(windStrength - targetBlendProfile.windStrength) < 0.005f
            && Mathf.Abs(trunkSway - targetBlendProfile.trunkSway) < 0.005f
            && Mathf.Abs(rainWindMultiplier - targetBlendProfile.rainWindMultiplier) < 0.005f
            && Mathf.Abs(cloudWindMultiplier - targetBlendProfile.cloudWindMultiplier) < 0.005f
            && Mathf.Abs(groundFoliageStrength - targetBlendProfile.foliageStrength) < 0.005f
        )
        {
            CopyProfileToLive(targetBlendProfile);
            isBlendingProfile = false;
            ForceSyncWeatherParticles();
        }
    }

    public void EnsureDefaultProfiles()
    {
        if (
            profileVersion == CurrentProfileVersion
            && profiles != null
            && profiles.Length == 5
            && !string.IsNullOrEmpty(profiles[1].name)
        )
            return;

        int previousVersion = profileVersion;
        profileVersion = CurrentProfileVersion;
        profiles = new WindProfile[5]
        {
            // 0: Calm Air — soft breathing night forest, gentle grass, nearly vertical drizzle, slow drifting clouds
            new WindProfile
            {
                name = "Calm Air",
                windStrength = 0.95f,
                gustStrength = 0.28f,
                gustFrequency = 0.07f,
                gustIrregularity = 0.55f,
                trunkSway = 0.45f,
                trunkSpeed = 0.74f,
                branchSway = 0.62f,
                branchTurbulence = 0.58f,
                branchSpeed = 0.32f,
                foliageStrength = 0.45f,
                foliageSpeed = 0.28f,
                rainWindMultiplier = 0.25f,
                cloudWindMultiplier = 0.28f,
                directionWanderDeg = 10f,
                directionWanderSpeed = 0.03f,
            },
            // 1: Light Wind — lively baseline across trees, grass, light rain slant, steady cloud drift
            new WindProfile
            {
                name = "Light Wind",
                windStrength = 2.85f,
                gustStrength = 0.95f,
                gustFrequency = 0.13f,
                gustIrregularity = 0.75f,
                trunkSway = 1.20f,
                trunkSpeed = 1.12f,
                branchSway = 1.38f,
                branchTurbulence = 1.32f,
                branchSpeed = 0.66f,
                foliageStrength = 0.75f,
                foliageSpeed = 0.36f,
                rainWindMultiplier = 0.75f,
                cloudWindMultiplier = 0.70f,
                directionWanderDeg = 22f,
                directionWanderSpeed = 0.05f,
            },
            // 2: Moderate Breeze — brisk waving foliage, angled rain, brisk clouds
            new WindProfile
            {
                name = "Moderate Breeze",
                windStrength = 3.30f,
                gustStrength = 1.20f,
                gustFrequency = 0.145f,
                gustIrregularity = 0.80f,
                trunkSway = 1.30f,
                trunkSpeed = 1.18f,
                branchSway = 1.54f,
                branchTurbulence = 1.50f,
                branchSpeed = 0.74f,
                foliageStrength = 0.90f,
                foliageSpeed = 0.42f,
                rainWindMultiplier = 1.15f,
                cloudWindMultiplier = 1.15f,
                directionWanderDeg = 25f,
                directionWanderSpeed = 0.058f,
            },
            // 3: Strong Gusty Wind — heavy bowing trees, deep gusty grass waves, driving slanted rain, fast clouds
            new WindProfile
            {
                name = "Strong Gusty Wind",
                windStrength = 3.75f,
                gustStrength = 1.45f,
                gustFrequency = 0.16f,
                gustIrregularity = 0.84f,
                trunkSway = 1.38f,
                trunkSpeed = 1.24f,
                branchSway = 1.70f,
                branchTurbulence = 1.68f,
                branchSpeed = 0.82f,
                foliageStrength = 1.05f,
                foliageSpeed = 0.48f,
                rainWindMultiplier = 1.55f,
                cloudWindMultiplier = 1.65f,
                directionWanderDeg = 28f,
                directionWanderSpeed = 0.065f,
            },
            // 4: Heavy Rainstorm — controlled storm trunk lean, whipping grass, steep storm rain sheets, racing clouds
            new WindProfile
            {
                name = "Heavy Rainstorm",
                windStrength = 4.75f,
                gustStrength = 2.05f,
                gustFrequency = 0.20f,
                gustIrregularity = 0.90f,
                trunkSway = 1.48f,
                trunkSpeed = 1.36f,
                branchSway = 2.05f,
                branchTurbulence = 2.05f,
                branchSpeed = 1.00f,
                foliageStrength = 1.35f,
                foliageSpeed = 0.62f,
                rainWindMultiplier = 2.15f,
                cloudWindMultiplier = 2.35f,
                directionWanderDeg = 34f,
                directionWanderSpeed = 0.08f,
            },
        };

        // Sync newly added per-profile foliage/rain/cloud fields onto live values when upgrading from older profile versions
        if (previousVersion > 0 && previousVersion < CurrentProfileVersion)
        {
            int idx = Mathf.Clamp((int)activeProfile, 0, profiles.Length - 1);
            groundFoliageStrength = profiles[idx].foliageStrength;
            groundFoliageSpeed = profiles[idx].foliageSpeed;
            rainWindMultiplier = profiles[idx].rainWindMultiplier;
            cloudWindMultiplier = profiles[idx].cloudWindMultiplier;
        }
    }

    public void StepSimulation(float dt)
    {
        Vector3 fwd = transform.forward;
        Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
        Vector3 dir = flatFwd.sqrMagnitude > 0.0001f ? flatFwd.normalized : Vector3.forward;

        float t = Application.isPlaying ? Time.time : (float)Time.realtimeSinceStartup;

        // Smooth Perlin weather noise: gentle lulls (~70% base wind) + strong irregular gust swells
        float nSlow = Mathf.PerlinNoise(noiseSeedA, t * gustFrequency * 0.45f);
        float nMid = Mathf.PerlinNoise(noiseSeedA + 19.7f, t * gustFrequency * 1.10f);
        float composite = nSlow * 0.56f + nMid * 0.44f;

        float lullFactor = Mathf.Lerp(
            1f,
            Mathf.Lerp(0.68f, 1.06f, Mathf.SmoothStep(0.18f, 0.74f, nSlow)),
            gustIrregularity
        );

        float steadyPulse = 0.5f + 0.5f * Mathf.Sin(t * gustFrequency * 1.6f);
        float shapedGust = Mathf.SmoothStep(0.32f, 0.86f, composite);
        float targetGust = Mathf.Lerp(steadyPulse, shapedGust, gustIrregularity);
        float targetWind = Mathf.Max(0f, windStrength * lullFactor + gustStrength * targetGust);

        if (!windFilterInitialized || dt <= 0f)
        {
            smoothedWind = targetWind;
            smoothedGust = targetGust;
            smoothedWindVel = 0f;
            smoothedGustVel = 0f;
            windFilterInitialized = true;
        }
        else
        {
            smoothedWind = Mathf.SmoothDamp(smoothedWind, targetWind, ref smoothedWindVel, 0.85f, 18f, dt);
            smoothedGust = Mathf.SmoothDamp(smoothedGust, targetGust, ref smoothedGustVel, 0.85f, 18f, dt);
        }

        CurrentLiveWind = Mathf.Max(0f, smoothedWind);
        CurrentGustBurst = Mathf.Clamp01(smoothedGust);

        if (dt > 0f)
        {
            // Match the lively cadence previously seen in Scene View identically in BOTH Scene View and Play Mode
            trunkPhaseTime += dt * trunkSpeed * 1.35f * (0.92f + 0.16f * CurrentGustBurst);
            branchPhaseTime += dt * branchSpeed * 1.55f * (0.90f + 0.22f * CurrentGustBurst);

            // Bounded periodic phase in [0, 16) for legacy fallback & multi-wave phases wrapped strictly in [0, 2*PI)!
            // Strictly periodic wrapping guarantees ZERO acceleration, jitter, or float drift even after hours of play!
            const float twoPi = Mathf.PI * 2f;
            float grassFlutterRate = Mathf.Clamp(
                groundFoliageSpeed * (0.48f + 0.16f * Mathf.Min(CurrentLiveWind, 5.0f)),
                0.16f,
                1.45f
            );
            foliagePhaseTime += dt * grassFlutterRate;
            if (foliagePhaseTime >= 16f)
                foliagePhaseTime -= 16f;

            float waveSpeedScale = Mathf.Clamp(
                (0.55f + 0.35f * Mathf.Min(CurrentLiveWind, 5.5f)) * (0.65f + 0.70f * groundFoliageSpeed),
                0.35f,
                3.2f
            );
            grassWave1Phase = (grassWave1Phase + dt * 1.45f * waveSpeedScale) % twoPi;
            grassWave2Phase = (grassWave2Phase + dt * 2.15f * waveSpeedScale) % twoPi;
            grassWave3Phase = (grassWave3Phase + dt * 3.80f * waveSpeedScale) % twoPi;

            // Smoothly integrate world-space XZ cloud sky drift along wind direction (zero snapping when wind rotates!)
            float cloudDriftRate = 0.048f * cloudWindMultiplier * (0.35f + 0.65f * CurrentLiveWind);
            cloudScrollOffset.x += dir.x * (dt * cloudDriftRate);
            cloudScrollOffset.y += dir.z * (dt * cloudDriftRate);

            if (trunkPhaseTime > 100000f)
                trunkPhaseTime -= 100000f;
            if (branchPhaseTime > 100000f)
                branchPhaseTime -= 100000f;
            if (Mathf.Abs(cloudScrollOffset.x) > 10000f)
                cloudScrollOffset.x %= 10000f;
            if (Mathf.Abs(cloudScrollOffset.y) > 10000f)
                cloudScrollOffset.y %= 10000f;
        }

        // 1. Upload PSX Pine globals
        Shader.SetGlobalVector(WindDirID, new Vector4(dir.x, dir.y, dir.z, CurrentLiveWind));
        Shader.SetGlobalVector(TrunkParamsID, new Vector4(trunkSway, trunkSpeed, gustIrregularity, 1f));
        Shader.SetGlobalVector(
            BranchParamsID,
            new Vector4(branchSway, branchTurbulence, branchSpeed, CurrentGustBurst)
        );
        Shader.SetGlobalVector(PhaseTimeID, new Vector4(trunkPhaseTime, branchPhaseTime, 0f, 0f));

        // 2. Upload Multi-Wave Grass Wind globals (drives Indirect Grass Renderer + Stylized Grass Shrubs/Flowers!)
        if (affectGroundFoliage && groundFoliageStrength > 0.001f)
        {
            float grassStrengthMul = CurrentLiveWind * 0.55f * groundFoliageStrength;
            float grassGustMul = (0.45f + CurrentGustBurst * 1.15f) * groundFoliageStrength;
            float grassWindIntensity = Mathf.Clamp(CurrentLiveWind * 0.34f * groundFoliageStrength, 0f, 2.2f);

            // Use stable base compass heading for wave propagation so slow direction wander never distorts wave speed far from origin
            float baseRad = (baseYawInitialized ? baseYawDeg : transform.eulerAngles.y) * Mathf.Deg2Rad;
            Vector2 stableWaveDir = new(Mathf.Sin(baseRad), Mathf.Cos(baseRad));

            Shader.SetGlobalVector(GrassWindDirectionID(), new Vector4(dir.x, dir.y, dir.z, 0f));
            Shader.SetGlobalVector(
                GrassWindParamsID,
                new Vector4(foliagePhaseTime + 0.0001f, grassStrengthMul, grassGustMul, 1f)
            );
            Shader.SetGlobalVector(
                GrassWindGustID,
                new Vector4(stableWaveDir.x, stableWaveDir.y, CurrentGustBurst, CurrentLiveWind)
            );
            Shader.SetGlobalVector(
                GrassWindWavesID,
                new Vector4(grassWave1Phase, grassWave2Phase, grassWave3Phase, grassWindIntensity)
            );
        }
        else
        {
            Shader.SetGlobalVector(GrassWindParamsID, Vector4.zero);
            Shader.SetGlobalVector(GrassWindGustID, Vector4.zero);
            Shader.SetGlobalVector(GrassWindWavesID, Vector4.zero);
        }

        UpdateGrassDistanceFade();

        // 3. Drive SpookyCloudDome sky shader (Edit & Play) + Rain & Cloud particles (Play Mode, zero dirty prefab overrides!)
        if (affectRainAndClouds)
        {
            Shader.SetGlobalVector(
                CloudWindID,
                new Vector4(cloudScrollOffset.x, cloudScrollOffset.y, 1f, CurrentLiveWind)
            );
            if (Application.isPlaying)
                UpdateWeatherParticles(dir);
        }
        else
        {
            Shader.SetGlobalVector(CloudWindID, Vector4.zero);
        }
    }

    private void CacheWeatherParticles()
    {
        weatherParticlesCached = true;
        var rainList = new System.Collections.Generic.List<ParticleSystem>(4);
        var cloudList = new System.Collections.Generic.List<ParticleSystem>(4);

        // Find Rain via RainChance first (works even when Rain is inactive at start!)
        RainChance rc = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);
        if (rc)
        {
            ParticleSystem[] rcSystems = rc.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < rcSystems.Length; i++)
            {
                if (rcSystems[i] && !rainList.Contains(rcSystems[i]))
                    rainList.Add(rcSystems[i]);
            }
        }

        // Also scan inactive/active scene ParticleSystems for Rain & Cloud prefabs
        ParticleSystem[] allSystems = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include);
        for (int i = 0; i < allSystems.Length; i++)
        {
            ParticleSystem ps = allSystems[i];
            if (!ps)
                continue;
            string n = ps.gameObject.name.ToLowerInvariant();
            if (n.Contains("rain") && !rainList.Contains(ps))
                rainList.Add(ps);
            else if (n.Contains("cloud") && !cloudList.Contains(ps))
                cloudList.Add(ps);
        }

        cachedRainSystems = rainList.ToArray();
        cachedCloudSystems = cloudList.ToArray();
    }

    public float GetRainHorizontalSpeed()
    {
        if (!affectRainAndClouds || rainWindMultiplier <= 0.001f)
            return 0f;
        return Mathf.Clamp(CurrentLiveWind * 3.6f * rainWindMultiplier, 0f, 46f);
    }

    private void UpdateWeatherParticles(Vector3 dir)
    {
        if (!weatherParticlesCached || cachedRainSystems == null || cachedRainSystems.Length == 0)
            CacheWeatherParticles();

        // Throttle to ~6 Hz so Unity's ParticleSystem worker jobs don't stall the main thread every frame!
        float now = Time.time;
        if (hasAppliedParticleVel && now < nextParticleUpdateTime)
            return;
        nextParticleUpdateTime = now + 0.16f;

        // Rain: preserve vertical fall velocity (-25..-35 Y), drive world XZ horizontal slant & storm pace along live wind!
        if (cachedRainSystems != null)
        {
            float rainSpeed = GetRainHorizontalSpeed();
            float targetSimSpeed = Mathf.Clamp(0.58f + rainWindMultiplier * 0.18f, 0.58f, 1.12f);
            Vector2 targetRainVel = new Vector2(dir.x * rainSpeed, dir.z * rainSpeed);

            if (!hasAppliedParticleVel || (targetRainVel - lastAppliedRainVel).sqrMagnitude > 0.02f)
            {
                float rxMin = targetRainVel.x * 0.80f;
                float rxMax = targetRainVel.x * 1.20f;
                float rzMin = targetRainVel.y * 0.80f;
                float rzMax = targetRainVel.y * 1.20f;
                var curveX = new ParticleSystem.MinMaxCurve(Mathf.Min(rxMin, rxMax), Mathf.Max(rxMin, rxMax));
                var curveZ = new ParticleSystem.MinMaxCurve(Mathf.Min(rzMin, rzMax), Mathf.Max(rzMin, rzMax));

                bool anyUpdated = false;
                for (int i = 0; i < cachedRainSystems.Length; i++)
                {
                    ParticleSystem ps = cachedRainSystems[i];
                    if (!ps || !ps.gameObject.activeInHierarchy)
                        continue;

                    var main = ps.main;
                    if (Mathf.Abs(main.simulationSpeed - targetSimSpeed) > 0.02f)
                        main.simulationSpeed = targetSimSpeed;

                    var vel = ps.velocityOverLifetime;
                    if (!vel.enabled)
                        vel.enabled = true;
                    if (vel.space != ParticleSystemSimulationSpace.World)
                        vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = curveX;
                    vel.z = curveZ;
                    anyUpdated = true;
                }
                if (anyUpdated)
                    lastAppliedRainVel = targetRainVel;
            }
        }

        // Cloud particle system: drift gently in world XZ along exact wind direction & speed
        if (cachedCloudSystems != null && cloudWindMultiplier > 0.001f)
        {
            float cloudSpeed = CurrentLiveWind * 0.55f * cloudWindMultiplier;
            Vector2 targetCloudVel = new Vector2(dir.x * cloudSpeed, dir.z * cloudSpeed);

            if (!hasAppliedParticleVel || (targetCloudVel - lastAppliedCloudVel).sqrMagnitude > 0.002f)
            {
                float cxMin = targetCloudVel.x * 0.45f;
                float cxMax = targetCloudVel.x * 1.15f;
                float czMin = targetCloudVel.y * 0.45f;
                float czMax = targetCloudVel.y * 1.15f;
                var curveX = new ParticleSystem.MinMaxCurve(Mathf.Min(cxMin, cxMax), Mathf.Max(cxMin, cxMax));
                var curveZ = new ParticleSystem.MinMaxCurve(Mathf.Min(czMin, czMax), Mathf.Max(czMin, czMax));

                bool anyUpdated = false;
                for (int i = 0; i < cachedCloudSystems.Length; i++)
                {
                    ParticleSystem ps = cachedCloudSystems[i];
                    if (!ps || !ps.gameObject.activeInHierarchy)
                        continue;

                    var vel = ps.velocityOverLifetime;
                    if (!vel.enabled)
                        vel.enabled = true;
                    if (vel.space != ParticleSystemSimulationSpace.World)
                        vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = curveX;
                    vel.z = curveZ;
                    anyUpdated = true;
                }
                if (anyUpdated)
                    lastAppliedCloudVel = targetCloudVel;
            }
        }

        hasAppliedParticleVel = true;
    }

    private static int GrassWindDirectionID() => GrassWindDirID;

    private void UpdateGrassDistanceFade()
    {
        if (!Application.isPlaying)
        {
            if (lastUploadedGrassDetailDist != 0f)
            {
                Shader.SetGlobalVector(GrassFadeID, Vector4.zero);
                lastUploadedGrassDetailDist = 0f;
            }
            return;
        }

        Terrain activeTerrain = Terrain.activeTerrain;
        float detailDist =
            activeTerrain != null ? activeTerrain.detailObjectDistance : QualitySettings.terrainDetailDistance;
        if (Mathf.Abs(detailDist - lastUploadedGrassDetailDist) < 0.25f)
            return;

        lastUploadedGrassDetailDist = detailDist;
        float fadeEnd = Mathf.Max(10f, detailDist - 1f);
        float fadeStart = Mathf.Max(5f, detailDist * 0.78f);
        float invRange = 1f / Mathf.Max(0.5f, fadeEnd - fadeStart);
        Shader.SetGlobalVector(GrassFadeID, new Vector4(fadeStart, fadeEnd, invRange, 0f));
    }

    public void ApplyGlobals()
    {
        StepSimulation(0f);
    }

    public void ForceSyncWeatherParticles()
    {
        if (!Application.isPlaying || !affectRainAndClouds)
            return;
        hasAppliedParticleVel = false;
        nextParticleUpdateTime = 0f;
        Vector3 fwd = transform.forward;
        Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
        Vector3 dir = flatFwd.sqrMagnitude > 0.0001f ? flatFwd.normalized : Vector3.forward;
        UpdateWeatherParticles(dir);
    }

    private void OnDrawGizmos()
    {
        DrawFanGizmo(selected: false);
    }

    private void OnDrawGizmosSelected()
    {
        DrawFanGizmo(selected: true);
    }

    private void DrawFanGizmo(bool selected)
    {
        float s = Mathf.Max(0.5f, gizmoScale);
        Vector3 pos = transform.position;
        Vector3 fwd = transform.forward;
        Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
        Vector3 dir = flatFwd.sqrMagnitude > 0.0001f ? flatFwd.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 up = Vector3.up;

        Color ringCol = selected ? new Color(0.2f, 1f, 0.75f, 0.95f) : new Color(0.2f, 0.9f, 0.7f, 0.65f);
        Color arrowCol = selected ? new Color(0.35f, 1f, 0.35f, 1f) : new Color(0.3f, 0.95f, 0.4f, 0.7f);

        Gizmos.color = ringCol;
        const int segs = 24;
        float radius = 0.85f * s;
        Vector3 prev = pos + right * radius;
        for (int i = 1; i <= segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 next = pos + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }

        float spin = branchPhaseTime * 4.5f;
        for (int b = 0; b < 4; b++)
        {
            float a = spin + b * (Mathf.PI * 0.5f);
            Vector3 bladeTip = pos + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * (radius * 0.92f);
            Vector3 bladeSide =
                pos + (right * Mathf.Cos(a + 0.32f) + up * Mathf.Sin(a + 0.32f)) * (radius * 0.58f) + dir * (0.12f * s);
            Gizmos.DrawLine(pos, bladeTip);
            Gizmos.DrawLine(bladeTip, bladeSide);
            Gizmos.DrawLine(bladeSide, pos);
        }

        float liveW = CurrentLiveWind > 0.01f ? CurrentLiveWind : windStrength;
        Gizmos.color = arrowCol;
        float arrowLen = Mathf.Clamp(0.8f + liveW * 0.75f, 0.7f, 6.0f) * s;
        DrawArrow(pos, dir, right, up, arrowLen, 0.32f * s);
        DrawArrow(pos + right * (radius * 0.65f), dir, right, up, arrowLen * 0.75f, 0.22f * s);
        DrawArrow(pos - right * (radius * 0.65f), dir, right, up, arrowLen * 0.75f, 0.22f * s);
    }

    private static void DrawArrow(Vector3 start, Vector3 dir, Vector3 right, Vector3 up, float len, float headSize)
    {
        Vector3 end = start + dir * len;
        Gizmos.DrawLine(start, end);
        Gizmos.DrawLine(end, end - dir * headSize + right * (headSize * 0.55f));
        Gizmos.DrawLine(end, end - dir * headSize - right * (headSize * 0.55f));
        Gizmos.DrawLine(end, end - dir * headSize + up * (headSize * 0.55f));
        Gizmos.DrawLine(end, end - dir * headSize - up * (headSize * 0.55f));
    }
}
