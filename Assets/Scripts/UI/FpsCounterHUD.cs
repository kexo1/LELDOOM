using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lightweight, zero-GC top-left FPS counter toggled via Options -> FPS COUNTER.
/// Persists across Main Menu and Arena scenes.
/// </summary>
[NoAutoStaticsCleanup]
public class FpsCounterHUD : MonoBehaviour
{
    private static FpsCounterHUD instance;
    private static bool requestedVisible;
    private static bool hudHiddenOverride;

    private Canvas canvas;
    private TMP_Text fpsText;
    private float accumTime;
    private int accumFrames;
    private int lastDisplayedFps = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        requestedVisible = false;
        hudHiddenOverride = false;
    }

    public static void SetHudHidden(bool hidden)
    {
        hudHiddenOverride = hidden;
        if (instance && instance.canvas)
            instance.canvas.enabled = requestedVisible && !hudHiddenOverride;
    }

    public static void SetVisible(bool visible, TMP_FontAsset font = null)
    {
        requestedVisible = visible;

        if (!visible)
        {
            if (instance && instance.canvas)
                instance.canvas.enabled = false;
            return;
        }

        if (!instance)
        {
            var go = new GameObject("[FpsCounterHUD]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FpsCounterHUD>();
            instance.BuildUI(font);
        }
        else if (font && instance.fpsText && !instance.fpsText.font)
        {
            instance.fpsText.font = font;
        }

        if (instance.canvas)
            instance.canvas.enabled = !hudHiddenOverride;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void BuildUI(TMP_FontAsset font)
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(2560f, 1440f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("FpsBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        box.transform.SetParent(transform, false);
        RectTransform br = box.GetComponent<RectTransform>();
        br.anchorMin = new Vector2(0f, 1f);
        br.anchorMax = new Vector2(0f, 1f);
        br.pivot = new Vector2(0f, 1f);
        br.anchoredPosition = new Vector2(24f, -20f);
        br.sizeDelta = new Vector2(180f, 44f);

        Image bg = box.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.55f);
        bg.raycastTarget = false;

        var txtObj = new GameObject("FpsText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(box.transform, false);
        RectTransform tr = txtObj.GetComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(10f, 0f);
        tr.offsetMax = new Vector2(-10f, 0f);

        TextMeshProUGUI tmp = txtObj.GetComponent<TextMeshProUGUI>();
        if (font)
            tmp.font = font;
        tmp.fontSize = 28f;
        tmp.color = new Color(0.95f, 0.92f, 0.85f, 1f);
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        tmp.text = "FPS: --";
        fpsText = tmp;
    }

    private void Update()
    {
        if (!canvas || !canvas.enabled || !fpsText)
            return;

        accumTime += Time.unscaledDeltaTime;
        accumFrames++;

        if (accumTime >= 0.25f)
        {
            int fps = Mathf.RoundToInt(accumFrames / accumTime);
            accumTime = 0f;
            accumFrames = 0;

            if (fps != lastDisplayedFps)
            {
                lastDisplayedFps = fps;
                fpsText.SetText("{0} FPS", fps);
            }
        }
    }
}
