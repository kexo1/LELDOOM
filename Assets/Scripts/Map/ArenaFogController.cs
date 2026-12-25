using UnityEngine;

/// <summary>
/// Standalone Atmospheric Lighting Fog controller for LELDOOM Arena (completely decoupled from PSXTreeWind).
/// Drives Unity's zero-cost built-in Exponential Squared Lighting Fog (FOG_EXP2), smoothly blending between
/// clear moonlit night mist and stormier rain mist while keeping enemies readable.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class ArenaFogController : MonoBehaviour
{
    [Header("Atmospheric Night Fog (Zero-Cost Lighting Fog)")]
    [Tooltip("Enables and drives Unity's built-in Exponential Squared Lighting Fog.")]
    public bool enableLightingFog = true;

    [Header("Clear Night Mist")]
    [Tooltip(
        "Lifted moonlit mist color (bright enough under ACES tonemapping to show eerie mist & dark building silhouettes instead of pitch black)."
    )]
    public Color clearFogColor = new(0.24f, 0.29f, 0.36f, 1f);

    [Tooltip(
        "Clear-weather Exp2 fog density (~0.0135 keeps close/mid combat crisp while wrapping distant pines & houses in moonlit mist)."
    )]
    [Range(0.001f, 0.05f)]
    public float clearFogDensity = 0.0135f;

    [Header("Rainstorm Mist")]
    [Tooltip("Slightly denser, cooler storm mist color when raining.")]
    public Color rainFogColor = new(0.20f, 0.25f, 0.32f, 1f);

    [Tooltip("Rain-weather Exp2 fog density (moodier storm mist while keeping enemies readable).")]
    [Range(0.001f, 0.05f)]
    public float rainFogDensity = 0.0165f;

    [Header("Weather Transition")]
    [Tooltip("How smoothly fog transitions between clear and rain settings during gameplay.")]
    [Range(0.2f, 10f)]
    public float weatherBlendSpeed = 1.5f;

    private bool isRainingState;
    private float currentDensity;
    private Color currentColor;
    private bool initialized;

    public bool IsRainingState => isRainingState;

    /// <summary>
    /// Finds an existing ArenaFogController in the scene, or creates a clean 'ArenaFog' object
    /// under '--- LIGHTING & FX ---' so runtime fog works even before saving it into the scene.
    /// </summary>
    public static ArenaFogController EnsureExists()
    {
        ArenaFogController existing = FindAnyObjectByType<ArenaFogController>(FindObjectsInactive.Include);
        if (existing)
        {
            if (!existing.gameObject.activeSelf)
                existing.gameObject.SetActive(true);
            return existing;
        }

        GameObject go = new("ArenaFog");
        GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
        if (lightingGroup)
            go.transform.SetParent(lightingGroup.transform, false);

        return go.AddComponent<ArenaFogController>();
    }

    private void OnEnable()
    {
        initialized = false;
        if (Application.isPlaying)
        {
            RainChance rain = FindAnyObjectByType<RainChance>(FindObjectsInactive.Include);
            SetRainState(rain && rain.IsRaining, instant: true);
        }
        else
        {
            ApplyCurrentFogImmediate();
        }
    }

    private void OnValidate()
    {
        ApplyCurrentFogImmediate();
    }

    private void Update()
    {
        if (!Application.isPlaying || !enableLightingFog || !initialized)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        float targetDens = isRainingState ? rainFogDensity : clearFogDensity;
        Color targetCol = isRainingState ? rainFogColor : clearFogColor;

        if (
            Mathf.Abs(currentDensity - targetDens) < 0.00005f
            && Mathf.Abs(currentColor.r - targetCol.r) < 0.0005f
            && Mathf.Abs(currentColor.g - targetCol.g) < 0.0005f
            && Mathf.Abs(currentColor.b - targetCol.b) < 0.0005f
        )
            return;

        float k = 1f - Mathf.Exp(-weatherBlendSpeed * dt);
        currentDensity = Mathf.Lerp(currentDensity, targetDens, k);
        currentColor = Color.Lerp(currentColor, targetCol, k);
        RenderSettings.fogDensity = currentDensity;
        RenderSettings.fogColor = currentColor;
    }

    public void SetRainState(bool isRaining, bool instant = false)
    {
        isRainingState = isRaining;
        if (!enableLightingFog)
            return;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        float targetDens = isRainingState ? rainFogDensity : clearFogDensity;
        Color targetCol = isRainingState ? rainFogColor : clearFogColor;

        if (instant || !initialized || !Application.isPlaying)
        {
            initialized = true;
            currentDensity = targetDens;
            currentColor = targetCol;
            RenderSettings.fogDensity = currentDensity;
            RenderSettings.fogColor = currentColor;
        }
    }

    public void ApplyCurrentFogImmediate()
    {
        if (!enableLightingFog)
        {
            RenderSettings.fog = false;
            return;
        }

        SetRainState(isRainingState, instant: true);
    }
}
