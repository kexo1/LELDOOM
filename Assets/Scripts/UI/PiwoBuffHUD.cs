using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum PiwoBuffType
{
    Rage,
    Speed
}

/// <summary>
/// Manages active Piwo (Rage & Speed) buff icons side-by-side with live countdown timers
/// on the lower part of each beer icon, plus safe duration refresh if picked up again while active.
/// Automatically initializes from the existing scene PiwoIndicator template.
/// </summary>
public class PiwoBuffHUD : MonoBehaviour
{
    private sealed class BuffSlot
    {
        public GameObject root;
        public RectTransform rect;
        public Image iconImage;
        public TMP_Text timerText;
        public float remainingTime;
        public int lastDisplayedTenths = -1;
        public Action onExpire;
        public bool active;
    }

    private static PiwoBuffHUD instance;

    private RectTransform templateRect;
    private Vector2 baseAnchorPos;
    private float slotSpacing = 120f;
    private TMP_FontAsset hudFont;

    private readonly BuffSlot rageSlot = new BuffSlot();
    private readonly BuffSlot speedSlot = new BuffSlot();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    public static PiwoBuffHUD EnsureInitialized(GameObject piwoIndicatorTemplate)
    {
        if (instance) return instance;
        if (!piwoIndicatorTemplate) return null;

        Transform parent = piwoIndicatorTemplate.transform.parent;
        var host = new GameObject("[PiwoBuffHUD]");
        if (parent) host.transform.SetParent(parent, false);

        instance = host.AddComponent<PiwoBuffHUD>();
        instance.InitializeFromTemplate(piwoIndicatorTemplate);
        return instance;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void InitializeFromTemplate(GameObject template)
    {
        templateRect = template.GetComponent<RectTransform>();
        baseAnchorPos = templateRect ? templateRect.anchoredPosition : new Vector2(1155f, 567.4f);

        float width = templateRect ? templateRect.sizeDelta.x * templateRect.localScale.x : 96f;
        slotSpacing = Mathf.Max(width + 24f, 115f);

        // Reuse the same TMP font asset as the rest of the Arena HUD
        if (template.transform.parent)
        {
            TMP_Text siblingText = template.transform.parent.GetComponentInChildren<TMP_Text>(true);
            if (siblingText) hudFont = siblingText.font;
        }

        // Reuse original PiwoIndicator as Rage slot and clone a matching Speed slot beside it
        SetupSlot(rageSlot, template);

        GameObject speedClone = Instantiate(template, template.transform.parent);
        speedClone.name = "PiwoIndicator_Speed";
        SetupSlot(speedSlot, speedClone);
    }

    private void SetupSlot(BuffSlot slot, GameObject slotObj)
    {
        slot.root = slotObj;
        slot.rect = slotObj.GetComponent<RectTransform>();
        slot.iconImage = slotObj.GetComponent<Image>();

        // Create a subtle dark pill backdrop + bold timer label on the lower part of the beer icon
        var badgeObj = new GameObject("TimerBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        badgeObj.transform.SetParent(slotObj.transform, false);

        RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(0.05f, 0.02f);
        badgeRect.anchorMax = new Vector2(0.95f, 0.24f);
        badgeRect.offsetMin = Vector2.zero;
        badgeRect.offsetMax = Vector2.zero;

        Image badgeBg = badgeObj.GetComponent<Image>();
        badgeBg.color = new Color(0f, 0f, 0f, 0.72f);
        badgeBg.raycastTarget = false;

        var textObj = new GameObject("TimerText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(badgeObj.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        if (hudFont) tmp.font = hudFont;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.fontSize = 34f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 18f;
        tmp.fontSizeMax = 38f;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;

        slot.timerText = tmp;
        slot.root.SetActive(false);
        slot.active = false;
    }

    public bool IsBuffActive(PiwoBuffType type)
    {
        return GetSlot(type).active;
    }

    public void ActivateOrRefreshBuff(PiwoBuffType type, Sprite icon, float duration, Action onExpire)
    {
        BuffSlot slot = GetSlot(type);

        if (slot.iconImage && icon)
            slot.iconImage.sprite = icon;

        slot.remainingTime = duration;
        slot.lastDisplayedTenths = -1;

        if (!slot.active)
        {
            slot.onExpire = onExpire;
            slot.active = true;
            if (slot.root) slot.root.SetActive(true);
            RefreshLayout();
        }
        else if (onExpire != null && slot.onExpire == null)
        {
            slot.onExpire = onExpire;
        }

        UpdateTimerText(slot);
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;

        float dt = Time.deltaTime;
        bool layoutChanged = false;

        if (TickSlot(rageSlot, dt)) layoutChanged = true;
        if (TickSlot(speedSlot, dt)) layoutChanged = true;

        if (layoutChanged)
            RefreshLayout();
    }

    private bool TickSlot(BuffSlot slot, float dt)
    {
        if (!slot.active) return false;

        slot.remainingTime -= dt;
        if (slot.remainingTime <= 0f)
        {
            slot.active = false;
            slot.remainingTime = 0f;
            if (slot.root) slot.root.SetActive(false);

            Action expireCallback = slot.onExpire;
            slot.onExpire = null;
            expireCallback?.Invoke();
            return true;
        }

        UpdateTimerText(slot);
        return false;
    }

    private static void UpdateTimerText(BuffSlot slot)
    {
        if (!slot.timerText) return;

        int tenths = Mathf.CeilToInt(slot.remainingTime * 10f);
        if (tenths == slot.lastDisplayedTenths) return;
        slot.lastDisplayedTenths = tenths;

        float displaySeconds = tenths * 0.1f;
        slot.timerText.text = displaySeconds >= 10f
            ? $"{Mathf.CeilToInt(slot.remainingTime)}s"
            : $"{displaySeconds:0.0}s";
    }

    private void RefreshLayout()
    {
        // Right-aligned row growing leftward so both icons stay cleanly inside the top-right corner
        int visibleIndex = 0;

        if (rageSlot.active && rageSlot.rect)
        {
            rageSlot.rect.anchoredPosition = baseAnchorPos - new Vector2(visibleIndex * slotSpacing, 0f);
            visibleIndex++;
        }

        if (speedSlot.active && speedSlot.rect)
        {
            speedSlot.rect.anchoredPosition = baseAnchorPos - new Vector2(visibleIndex * slotSpacing, 0f);
        }
    }

    private BuffSlot GetSlot(PiwoBuffType type)
    {
        return type == PiwoBuffType.Rage ? rageSlot : speedSlot;
    }
}
