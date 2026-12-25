using System.Collections;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[NoAutoStaticsCleanup]
public class SceneLoader : MonoBehaviour
{
    private static readonly WaitForSecondsRealtime ReadyDelay = new(0.12f);

    private static SceneLoader instance;
    private static bool isLoading;

    private Canvas canvas;
    private CanvasGroup canvasGroup;
    private TMP_Text titleText;
    private TMP_Text stageText;
    private TMP_Text percentText;
    private Image progressFill;
    private LoadingScreenConfig config;

    private float displayedProgress;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        isLoading = false;
    }

    public static void LoadScene(string sceneName)
    {
        if (isLoading)
            return;

        if (!instance)
        {
            var go = new GameObject("[SceneLoader]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoader>();
            instance.InitializeUI();
        }

        instance.StartCoroutine(instance.LoadSceneRoutine(sceneName));
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            isLoading = false;
        }
    }

    private void InitializeUI()
    {
        config = Resources.Load<LoadingScreenConfig>("LoadingScreenConfig");
        TMP_FontAsset font = config ? config.hudFont : null;

        if (!font)
        {
            TMP_Text existing = FindAnyObjectByType<TMP_Text>();
            if (existing)
                font = existing.font;
        }

        // Root overlay Canvas (renders above everything, including pause menus)
        var canvasObj = new GameObject(
            "LoadingCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster),
            typeof(CanvasGroup)
        );
        canvasObj.transform.SetParent(transform, false);

        canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGroup = canvasObj.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = true;

        // Fullscreen dark backdrop
        var bgObj = new GameObject("Backdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgObj.transform.SetParent(canvasObj.transform, false);
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        bgObj.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.06f, 1f);

        // Centered container panel
        var panelObj = new GameObject("CenterPanel", typeof(RectTransform));
        panelObj.transform.SetParent(bgObj.transform, false);
        RectTransform panelRect = panelObj.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(960f, 260f);
        panelRect.anchoredPosition = Vector2.zero;

        // Exact Main Menu Grimes Blood text color
        Color menuRed = new(0.26415092f, 0.04540094f, 0f, 1f);

        // Title ("LOADING ARENA")
        titleText = CreateLabel(
            "TitleText",
            panelObj.transform,
            font,
            66f,
            FontStyles.Normal,
            menuRed,
            TextAlignmentOptions.Center,
            new Vector2(0f, 84f),
            new Vector2(920f, 84f)
        );

        // Progress bar outer frame
        var frameObj = new GameObject("ProgressBarFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        frameObj.transform.SetParent(panelObj.transform, false);
        RectTransform frameRect = frameObj.GetComponent<RectTransform>();
        frameRect.anchorMin = new Vector2(0.5f, 0.5f);
        frameRect.anchorMax = new Vector2(0.5f, 0.5f);
        frameRect.sizeDelta = new Vector2(880f, 34f);
        frameRect.anchoredPosition = new Vector2(0f, 4f);
        frameObj.GetComponent<Image>().color = menuRed;

        // Progress bar inner dark track
        var trackObj = new GameObject("ProgressBarTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trackObj.transform.SetParent(frameObj.transform, false);
        RectTransform trackRect = trackObj.GetComponent<RectTransform>();
        trackRect.anchorMin = Vector2.zero;
        trackRect.anchorMax = Vector2.one;
        trackRect.offsetMin = new Vector2(3f, 3f);
        trackRect.offsetMax = new Vector2(-3f, -3f);
        trackObj.GetComponent<Image>().color = new Color(0.06f, 0.06f, 0.07f, 1f);

        // Progress bar fill (using anchorMax.x scaling so no sprite asset is required!)
        var fillObj = new GameObject("ProgressBarFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObj.transform.SetParent(trackObj.transform, false);
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        progressFill = fillObj.GetComponent<Image>();
        progressFill.color = menuRed;

        // Live stage/file-type status text (left-aligned below bar)
        stageText = CreateLabel(
            "StageText",
            panelObj.transform,
            font,
            30f,
            FontStyles.Normal,
            menuRed,
            TextAlignmentOptions.Left,
            new Vector2(-90f, -46f),
            new Vector2(700f, 46f)
        );

        // Percentage readout (right-aligned below bar)
        percentText = CreateLabel(
            "PercentText",
            panelObj.transform,
            font,
            30f,
            FontStyles.Normal,
            menuRed,
            TextAlignmentOptions.Right,
            new Vector2(350f, -46f),
            new Vector2(180f, 46f)
        );

        canvasObj.SetActive(false);
    }

    private static TMP_Text CreateLabel(
        string name,
        Transform parent,
        TMP_FontAsset font,
        float fontSize,
        FontStyles style,
        Color color,
        TextAlignmentOptions alignment,
        Vector2 anchoredPos,
        Vector2 size
    )
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        if (font)
            tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        return tmp;
    }

    private IEnumerator LoadSceneRoutine(string sceneName)
    {
        isLoading = true;
        Time.timeScale = 1f;

        if (titleText)
            titleText.text = $"LOADING {sceneName.ToUpperInvariant()}";
        displayedProgress = 0f;
        UpdateBar(0f, "Preparing scene transition...");

        canvas.gameObject.SetActive(true);
        yield return FadeCanvas(0f, 1f, 0.14f);

        // Stage 1 (0% -> 40%): Incremental Shader Pre-Compilation (runs once per launch!)
        ShaderVariantCollection warmup = config ? config.shaderWarmupCollection : null;
        if (warmup && !warmup.isWarmedUp)
        {
            int totalVariants = Mathf.Max(1, warmup.variantCount);
            const int batchSize = 8;

            while (!warmup.isWarmedUp)
            {
                warmup.WarmUpProgressively(batchSize);
                int done = Mathf.Min(warmup.warmedUpVariantCount, totalVariants);
                float frac = (float)done / totalVariants;
                UpdateBar(
                    Mathf.Lerp(0.05f, 0.40f, frac),
                    $"Pre-compiling shaders & materials ({done} / {totalVariants})..."
                );
                yield return null;
            }
        }
        else
        {
            UpdateBar(0.25f, "Shaders already compiled in cache...");
            yield return null;
        }

        // Stage 2 (40% -> 85%): Async scene geometry, terrain, textures, audio & lighting
        UpdateBar(0.42f, "Loading scene geometry, textures & lighting...");
        AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (loadOp != null)
        {
            loadOp.allowSceneActivation = false;

            while (loadOp.progress < 0.9f)
            {
                float sceneFrac = Mathf.Clamp01(loadOp.progress / 0.9f);
                string fileStage =
                    sceneFrac < 0.45f
                        ? "Loading terrain, meshes & textures..."
                        : "Loading lighting, audio & NavMesh data...";

                UpdateBar(Mathf.Lerp(0.42f, 0.85f, sceneFrac), fileStage);
                yield return null;
            }

            UpdateBar(0.88f, "Activating scene objects...");
            loadOp.allowSceneActivation = true;

            while (!loadOp.isDone)
                yield return null;
        }

        // Stage 3 (88% -> 96%): Pre-warm combat object pools in Arena so wave 1 has zero GC spikes
        if (sceneName == "Arena")
        {
            UpdateBar(0.91f, "Pre-warming combat pools & particle VFX...");
            yield return null;

            ObjectPoolManager.Prewarm(SceneCache.MagoProjectile, 16);
            ObjectPoolManager.Prewarm(SceneCache.RamboProjectile, 16);
            ObjectPoolManager.Prewarm(SceneCache.RamboLeadProjectile, 8);
            yield return null;

            UpdateBar(0.95f, "Pre-warming blood & impact effects...");
            ObjectPoolManager.Prewarm(SceneCache.MagoProjectileImpact, 12);
            ObjectPoolManager.Prewarm(SceneCache.RamboProjectileImpact, 12);
            ObjectPoolManager.Prewarm(SceneCache.BloodExplosion, 12);
            yield return null;
        }

        // Stage 4 (96% -> 100%): Release stale unused assets from previous scene
        UpdateBar(0.98f, "Cleaning up unused memory...");
        AsyncOperation unloadOp = Resources.UnloadUnusedAssets();
        while (unloadOp != null && !unloadOp.isDone)
            yield return null;

        UpdateBar(1f, "Ready!");
        yield return ReadyDelay;

        yield return FadeCanvas(1f, 0f, 0.22f);
        canvas.gameObject.SetActive(false);
        isLoading = false;
    }

    private void UpdateBar(float targetProgress, string status)
    {
        displayedProgress = Mathf.Max(displayedProgress, Mathf.Clamp01(targetProgress));

        if (progressFill)
        {
            RectTransform fillRect = progressFill.rectTransform;
            fillRect.anchorMax = new Vector2(displayedProgress, 1f);
        }

        if (stageText)
            stageText.text = status;
        if (percentText)
            percentText.SetText("{0}%", Mathf.RoundToInt(displayedProgress * 100f));
    }

    private IEnumerator FadeCanvas(float from, float to, float duration)
    {
        if (!canvasGroup || duration <= 0f)
        {
            if (canvasGroup)
                canvasGroup.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        canvasGroup.alpha = to;
    }
}
