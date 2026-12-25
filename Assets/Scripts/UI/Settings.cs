using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;
using UnityEngine.UI;

[NoAutoStaticsCleanup]
public class Settings : MonoBehaviour
{
    private static readonly List<string> DisplayModeOptions = new() { "FULLSCREEN", "BORDERLESS", "WINDOWED" };
    private static readonly List<string> AntiAliasingOptions = new() { "OFF", "FXAA", "SMAA", "MSAA 2X", "MSAA 4X" };

    [Header("References")]
    [SerializeField]
    private AudioMixer myMixer;

    [SerializeField]
    private FpsLock fpsLock;

    [SerializeField]
    private MainMenu mainMenu;

    [SerializeField]
    private AttributesManager attributesManager;

    [SerializeField]
    private WaveSpawner waveSpawner;
    public GameObject playerSpeed;

    [FormerlySerializedAs("postProccesing")]
    public GameObject postProcessing;

    [Header("Sliders/Buttons")]
    public Slider musicSlider;
    public Slider sfxSlider;
    public Slider fpsSlider;
    public Slider fovSlider;
    public Slider sensSlider;
    public Slider waveSlider;
    public Toggle fullScreenToggle;
    public Toggle vSyncToggle;
    public Toggle postProcessToggle;
    public Toggle playerSpeedToggle;
    public Toggle invincibilityToggle;

    [Header("UI Theme Sprites")]
    [SerializeField]
    private Sprite sliderFillRust2Sprite;

    [SerializeField]
    private Sprite uiSteelSprite;

    private TMP_Dropdown displayModeDropdown;
    private TMP_Text borderlessWarningText;
    private TMP_Dropdown resolutionDropdown;
    private TMP_Dropdown qualityDropdown;
    private TMP_Dropdown antiAliasingDropdown;
    private readonly List<Vector2Int> availableResolutions = new();
    private Slider masterSlider;
    private TMP_Text masterValueText;
    private Toggle vignetteToggle;
    private Toggle chromaticAberrationToggle;
    private Toggle bloomToggle;
    private Toggle fpsCounterToggle;
    private Toggle devConsoleToggle;
    private Toggle hdrToggle;
    private TMP_Text hdrLabelText;
    private Slider hdrPaperWhiteSlider;
    private TMP_Text hdrPaperWhiteLabelText;
    private TMP_Text hdrPaperWhiteValueText;
    private TMP_FontAsset menuFont;
    private Material menuFontMaterial;
    private bool layoutBuilt;

    private void OnEnable()
    {
        BuildCleanOptionsLayout();
        SyncDynamicControlsFromData();
    }

    public void ApplyAllSettings(bool saveAfter = false)
    {
        BuildCleanOptionsLayout();
        GameSettingsData data = SettingsManager.Current;

        if (data.qualityLevel < 0 || data.qualityLevel >= QualitySettings.names.Length)
            data.qualityLevel = QualitySettings.GetQualityLevel();
        QualitySettings.SetQualityLevel(data.qualityLevel, true);

        ApplyDisplayAndResolutionRuntime(data.displayMode, data.resolutionWidth, data.resolutionHeight);
        ApplyAntiAliasingRuntime(data.antiAliasing);
        ApplyHdrRuntime(data.hdrOutput, data.hdrPaperWhiteNits);

        QualitySettings.vSyncCount = data.vsync ? 1 : 0;
        if (vSyncToggle)
            vSyncToggle.SetIsOnWithoutNotify(data.vsync);
        if (fpsSlider)
        {
            fpsSlider.maxValue = 1000f;
            fpsSlider.wholeNumbers = true;
            fpsSlider.interactable = !data.vsync;
            fpsSlider.SetValueWithoutNotify(data.targetFps);
        }
        ApplyFpsRuntime(data.targetFps);

        if (masterSlider)
            masterSlider.SetValueWithoutNotify(data.masterVolume);
        if (musicSlider)
            musicSlider.SetValueWithoutNotify(data.musicVolume);
        if (sfxSlider)
            sfxSlider.SetValueWithoutNotify(data.sfxVolume);
        ApplyAllAudioVolumes(data.masterVolume, data.musicVolume, data.sfxVolume);

        if (fovSlider)
            fovSlider.SetValueWithoutNotify(data.fov);
        ApplyFovRuntime(data.fov);

        if (sensSlider)
            sensSlider.SetValueWithoutNotify(data.sensitivity);
        ApplySensitivityRuntime(data.sensitivity);

        if (postProcessing)
            postProcessing.SetActive(true);
        ApplyPostProcessOverrides(data.vignette, data.chromaticAberration, data.bloom);

        FpsCounterHUD.SetVisible(data.showFpsCounter, menuFont);

        if (playerSpeed)
            playerSpeed.SetActive(data.showPlayerSpeed);
        if (playerSpeedToggle)
            playerSpeedToggle.SetIsOnWithoutNotify(data.showPlayerSpeed);

        if (attributesManager)
            attributesManager.invincibility = false;

        SyncDynamicControlsFromData();

        if (saveAfter)
            SettingsManager.Save();
    }

    // -------------------------------------------------------------------------
    // Clean, Consistent, All-Uppercase 2-Column Options Layout (Arena & Menu)
    //   LEFT COLUMN  (VIDEO & DISPLAY): DISPLAY MODE, GRAPHICS, V-SYNC,
    //                                   FPS LIMIT, FOV, VIGNETTE, CHROMATIC AB., BLOOM
    //   RIGHT COLUMN (AUDIO & GAMEPLAY): MASTER, MUSIC, SFX, SENSITIVITY,
    //                                    FPS COUNTER, [Arena: PLAYER SPEED, INVINCIBILITY, NEXT WAVE]
    // -------------------------------------------------------------------------
    private void BuildCleanOptionsLayout()
    {
        if (layoutBuilt)
            return;
        layoutBuilt = true;

        Transform settingsParent =
            fullScreenToggle ? fullScreenToggle.transform.parent
            : vSyncToggle ? vSyncToggle.transform.parent
            : null;
        Transform optionsRoot = settingsParent ? settingsParent.parent : null;
        Transform oldPanel = optionsRoot ? optionsRoot.Find("Panel") : null;
        if (!optionsRoot)
            return;

        // Load crisp, clean, zero-blood TMP font + Drop Shadow/Outline variant so every label & number is 100% readable
        menuFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        menuFontMaterial = Resources.Load<Material>("Fonts & Materials/LiberationSans SDF - Drop Shadow");
        if (!menuFont && oldPanel)
        {
            TMP_Text anyTmp = oldPanel.GetComponentInChildren<TMP_Text>(true);
            if (anyTmp)
                menuFont = anyTmp.font;
        }

        // Hide old scattered text labels inside Panel (keep Panel itself in case it holds a backdrop)
        if (oldPanel)
        {
            for (int i = 0; i < oldPanel.childCount; i++)
                oldPanel.GetChild(i).gameObject.SetActive(false);
        }

        // Hide deprecated checkboxes/sliders replaced by dropdowns or the F1 developer console
        if (fullScreenToggle)
            fullScreenToggle.gameObject.SetActive(false);
        if (postProcessToggle)
            postProcessToggle.gameObject.SetActive(false);
        if (invincibilityToggle)
            invincibilityToggle.gameObject.SetActive(false);
        if (waveSlider)
            waveSlider.gameObject.SetActive(false);

        // Create unified, centered 2-column grid container directly under OptionsPanel (same coordinate space in both scenes!)
        var gridObj = new GameObject("OrganizedOptionsGrid", typeof(RectTransform));
        gridObj.transform.SetParent(optionsRoot, false);
        RectTransform gridRt = gridObj.GetComponent<RectTransform>();
        gridRt.anchorMin = new Vector2(0.5f, 0.5f);
        gridRt.anchorMax = new Vector2(0.5f, 0.5f);
        gridRt.pivot = new Vector2(0.5f, 0.5f);
        gridRt.anchoredPosition = new Vector2(0f, 80f);
        gridRt.sizeDelta = new Vector2(2260f, 1020f);

        // Make sure Back button stays clickable on top if needed
        Transform backBtn = optionsRoot.Find("Back");
        if (backBtn)
            backBtn.SetAsLastSibling();

        const float leftColX = -560f;
        const float rightColX = 560f;
        const float startY = 430f;
        const float rowPitch = 78f;

        Toggle toggleTemplate = vSyncToggle ? vSyncToggle : playerSpeedToggle;

        // Column Section Headers
        CreateSectionHeader("VideoHeader", gridObj.transform, leftColX, startY + 66f, "VIDEO & DISPLAY");
        CreateSectionHeader("AudioHeader", gridObj.transform, rightColX, startY + 66f, "AUDIO & GAMEPLAY");

        // ===== LEFT COLUMN: VIDEO & DISPLAY =====
        int leftRow = 0;

        // Row 0: DISPLAY MODE (Dropdown)
        CreateRowLabel("Lbl_DisplayMode", gridObj.transform, leftColX, startY - leftRow * rowPitch, "DISPLAY MODE");
        displayModeDropdown = CreateDropdown(
            "DisplayModeDropdown",
            gridObj.transform,
            leftColX,
            startY - leftRow * rowPitch,
            DisplayModeOptions
        );
        displayModeDropdown.onValueChanged.AddListener(SetDisplayMode);
        borderlessWarningText = CreateInlineWarning(
            "BorderlessWarning",
            gridObj.transform,
            leftColX,
            startY - leftRow * rowPitch - 35f,
            "NOTE: BORDERLESS MAY STUTTER ON WINDOWS — USE FULLSCREEN"
        );
        leftRow++;

        // Row 1: RESOLUTION (Dropdown)
        List<string> resolutionLabels = BuildResolutionOptions();
        CreateRowLabel("Lbl_Resolution", gridObj.transform, leftColX, startY - leftRow * rowPitch, "RESOLUTION");
        resolutionDropdown = CreateDropdown(
            "ResolutionDropdown",
            gridObj.transform,
            leftColX,
            startY - leftRow * rowPitch,
            resolutionLabels
        );
        resolutionDropdown.onValueChanged.AddListener(SetResolutionIndex);
        leftRow++;

        // Row 2: GRAPHICS (Dropdown)
        List<string> qualityNames = new();
        for (int i = 0; i < QualitySettings.names.Length; i++)
            qualityNames.Add(QualitySettings.names[i].ToUpperInvariant());
        CreateRowLabel("Lbl_Graphics", gridObj.transform, leftColX, startY - leftRow * rowPitch, "GRAPHICS");
        qualityDropdown = CreateDropdown(
            "GraphicsDropdown",
            gridObj.transform,
            leftColX,
            startY - leftRow * rowPitch,
            qualityNames
        );
        qualityDropdown.onValueChanged.AddListener(SetQualityLevel);
        leftRow++;

        // Row 3: ANTI-ALIASING (Dropdown)
        CreateRowLabel("Lbl_AntiAliasing", gridObj.transform, leftColX, startY - leftRow * rowPitch, "ANTI-ALIASING");
        antiAliasingDropdown = CreateDropdown(
            "AntiAliasingDropdown",
            gridObj.transform,
            leftColX,
            startY - leftRow * rowPitch,
            AntiAliasingOptions
        );
        antiAliasingDropdown.onValueChanged.AddListener(SetAntiAliasing);
        leftRow++;

        // Row 2: V-SYNC
        if (vSyncToggle)
        {
            CreateRowLabel("Lbl_VSync", gridObj.transform, leftColX, startY - leftRow * rowPitch, "V-SYNC");
            PlaceToggle(vSyncToggle, gridObj.transform, leftColX, startY - leftRow * rowPitch);
            leftRow++;
        }

        // Row 3: FPS LIMIT
        if (fpsSlider)
        {
            CreateRowLabel("Lbl_Fps", gridObj.transform, leftColX, startY - leftRow * rowPitch, "FPS LIMIT");
            PlaceSlider(fpsSlider, gridObj.transform, leftColX, startY - leftRow * rowPitch);
            leftRow++;
        }

        // Row 4: FOV
        if (fovSlider)
        {
            CreateRowLabel("Lbl_Fov", gridObj.transform, leftColX, startY - leftRow * rowPitch, "FOV");
            PlaceSlider(fovSlider, gridObj.transform, leftColX, startY - leftRow * rowPitch);
            leftRow++;
        }

        // Row 5: VIGNETTE
        if (toggleTemplate)
        {
            CreateRowLabel("Lbl_Vignette", gridObj.transform, leftColX, startY - leftRow * rowPitch, "VIGNETTE");
            vignetteToggle = CloneToggle(
                "VignetteToggle",
                toggleTemplate,
                gridObj.transform,
                leftColX,
                startY - leftRow * rowPitch,
                SetVignette
            );
            leftRow++;

            // Row 6: CHROMATIC AB.
            CreateRowLabel("Lbl_Chromatic", gridObj.transform, leftColX, startY - leftRow * rowPitch, "CHROMATIC AB.");
            chromaticAberrationToggle = CloneToggle(
                "ChromaticAbToggle",
                toggleTemplate,
                gridObj.transform,
                leftColX,
                startY - leftRow * rowPitch,
                SetChromaticAberration
            );
            leftRow++;

            // Row 7: BLOOM
            CreateRowLabel("Lbl_Bloom", gridObj.transform, leftColX, startY - leftRow * rowPitch, "BLOOM");
            bloomToggle = CloneToggle(
                "BloomToggle",
                toggleTemplate,
                gridObj.transform,
                leftColX,
                startY - leftRow * rowPitch,
                SetBloom
            );
        }

        // ===== RIGHT COLUMN: AUDIO & GAMEPLAY =====
        int rightRow = 0;

        // Row 0: MASTER VOLUME (Slider cloned from musicSlider)
        if (musicSlider)
        {
            CreateRowLabel("Lbl_Master", gridObj.transform, rightColX, startY - rightRow * rowPitch, "MASTER");
            masterSlider = CloneSlider(
                "MasterSlider",
                musicSlider,
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                SetMasterVolume,
                out masterValueText
            );
            rightRow++;

            // Row 1: MUSIC
            CreateRowLabel("Lbl_Music", gridObj.transform, rightColX, startY - rightRow * rowPitch, "MUSIC");
            PlaceSlider(musicSlider, gridObj.transform, rightColX, startY - rightRow * rowPitch);
            rightRow++;
        }

        // Row 2: SFX
        if (sfxSlider)
        {
            CreateRowLabel("Lbl_Sfx", gridObj.transform, rightColX, startY - rightRow * rowPitch, "SFX");
            PlaceSlider(sfxSlider, gridObj.transform, rightColX, startY - rightRow * rowPitch);
            rightRow++;
        }

        // Row 3: SENSITIVITY
        if (sensSlider)
        {
            CreateRowLabel(
                "Lbl_Sensitivity",
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                "SENSITIVITY"
            );
            PlaceSlider(sensSlider, gridObj.transform, rightColX, startY - rightRow * rowPitch);
            rightRow++;
        }

        // Row 4: FPS COUNTER
        if (toggleTemplate)
        {
            CreateRowLabel("Lbl_FpsCounter", gridObj.transform, rightColX, startY - rightRow * rowPitch, "FPS COUNTER");
            fpsCounterToggle = CloneToggle(
                "FpsCounterToggle",
                toggleTemplate,
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                SetFpsCounter
            );
            rightRow++;
        }

        // Arena-only gameplay toggles (cleanly grouped at bottom of right column)
        if (playerSpeedToggle)
        {
            CreateRowLabel("Lbl_Speed", gridObj.transform, rightColX, startY - rightRow * rowPitch, "PLAYER SPEED");
            PlaceToggle(playerSpeedToggle, gridObj.transform, rightColX, startY - rightRow * rowPitch);
            rightRow++;
        }

        if (toggleTemplate)
        {
            CreateRowLabel(
                "Lbl_DevConsole",
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                "DEV CONSOLE (F1)"
            );
            devConsoleToggle = CloneToggle(
                "DevConsoleToggle",
                toggleTemplate,
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                SetDevConsole
            );
            rightRow++;

            // HDR Output toggle (auto-greyed out when monitor / Windows HDR is unavailable)
            hdrLabelText = CreateRowLabel(
                "Lbl_HdrOutput",
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                "HDR OUTPUT"
            );
            hdrToggle = CloneToggle(
                "HdrOutputToggle",
                toggleTemplate,
                gridObj.transform,
                rightColX,
                startY - rightRow * rowPitch,
                SetHdrOutput
            );
            rightRow++;

            if (musicSlider)
            {
                hdrPaperWhiteLabelText = CreateRowLabel(
                    "Lbl_HdrPaperWhite",
                    gridObj.transform,
                    rightColX,
                    startY - rightRow * rowPitch,
                    "HDR PAPER WHITE"
                );
                hdrPaperWhiteSlider = CloneSlider(
                    "HdrPaperWhiteSlider",
                    musicSlider,
                    gridObj.transform,
                    rightColX,
                    startY - rightRow * rowPitch,
                    SetHdrPaperWhite,
                    out hdrPaperWhiteValueText
                );
                hdrPaperWhiteSlider.minValue = 80f;
                hdrPaperWhiteSlider.maxValue = 400f;
                hdrPaperWhiteSlider.wholeNumbers = true;
                rightRow++;
            }
        }

        // Keep dropdowns last in sibling order (bottom-to-top) so expanded menus always render above rows below them
        if (antiAliasingDropdown)
            antiAliasingDropdown.transform.SetAsLastSibling();
        if (qualityDropdown)
            qualityDropdown.transform.SetAsLastSibling();
        if (resolutionDropdown)
            resolutionDropdown.transform.SetAsLastSibling();
        if (displayModeDropdown)
            displayModeDropdown.transform.SetAsLastSibling();
    }

    private List<string> BuildResolutionOptions()
    {
        availableResolutions.Clear();
        var seen = new HashSet<long>();

        Resolution[] all = Screen.resolutions;
        for (int i = 0; i < all.Length; i++)
        {
            int w = all[i].width;
            int h = all[i].height;
            if (w < 800 || h < 600)
                continue;
            long key = ((long)w << 32) | (uint)h;
            if (seen.Add(key))
                availableResolutions.Add(new Vector2Int(w, h));
        }

        int nativeW = Display.main.systemWidth > 0 ? Display.main.systemWidth : Screen.currentResolution.width;
        int nativeH = Display.main.systemHeight > 0 ? Display.main.systemHeight : Screen.currentResolution.height;
        if (nativeW >= 800 && nativeH >= 600)
        {
            long nativeKey = ((long)nativeW << 32) | (uint)nativeH;
            if (seen.Add(nativeKey))
                availableResolutions.Add(new Vector2Int(nativeW, nativeH));
        }

        if (availableResolutions.Count == 0)
            availableResolutions.Add(new Vector2Int(Mathf.Max(Screen.width, 1280), Mathf.Max(Screen.height, 720)));

        // Sort highest resolution first
        availableResolutions.Sort(
            (a, b) =>
            {
                int cmp = b.x.CompareTo(a.x);
                return cmp != 0 ? cmp : b.y.CompareTo(a.y);
            }
        );

        var labels = new List<string>(availableResolutions.Count);
        for (int i = 0; i < availableResolutions.Count; i++)
            labels.Add($"{availableResolutions[i].x} X {availableResolutions[i].y}");
        return labels;
    }

    private int FindResolutionIndex(int width, int height)
    {
        if (availableResolutions.Count == 0)
            return 0;

        int targetW = width > 0 ? width : Screen.width;
        int targetH = height > 0 ? height : Screen.height;

        for (int i = 0; i < availableResolutions.Count; i++)
        {
            if (availableResolutions[i].x == targetW && availableResolutions[i].y == targetH)
                return i;
        }

        // Closest match fallback
        int bestIdx = 0;
        long bestDist = long.MaxValue;
        for (int i = 0; i < availableResolutions.Count; i++)
        {
            long dw = availableResolutions[i].x - targetW;
            long dh = availableResolutions[i].y - targetH;
            long dist = dw * dw + dh * dh;
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private void SyncDynamicControlsFromData()
    {
        GameSettingsData data = SettingsManager.Current;

        if (displayModeDropdown)
            displayModeDropdown.SetValueWithoutNotify(Mathf.Clamp(data.displayMode, 0, DisplayModeOptions.Count - 1));
        if (borderlessWarningText)
            borderlessWarningText.gameObject.SetActive(ShouldShowBorderlessWarning(data.displayMode));

        if (resolutionDropdown && availableResolutions.Count > 0)
        {
            int idx = FindResolutionIndex(data.resolutionWidth, data.resolutionHeight);
            resolutionDropdown.SetValueWithoutNotify(idx);
        }

        if (qualityDropdown && QualitySettings.names.Length > 0)
        {
            int q = data.qualityLevel >= 0 ? data.qualityLevel : QualitySettings.GetQualityLevel();
            qualityDropdown.SetValueWithoutNotify(Mathf.Clamp(q, 0, QualitySettings.names.Length - 1));
        }

        if (antiAliasingDropdown)
            antiAliasingDropdown.SetValueWithoutNotify(
                Mathf.Clamp(data.antiAliasing, 0, AntiAliasingOptions.Count - 1)
            );

        if (masterSlider)
            masterSlider.SetValueWithoutNotify(data.masterVolume);
        if (masterValueText)
            masterValueText.SetText("{0}", Mathf.RoundToInt(data.masterVolume * 100f));

        if (vignetteToggle)
            vignetteToggle.SetIsOnWithoutNotify(data.vignette);
        if (chromaticAberrationToggle)
            chromaticAberrationToggle.SetIsOnWithoutNotify(data.chromaticAberration);
        if (bloomToggle)
            bloomToggle.SetIsOnWithoutNotify(data.bloom);
        if (fpsCounterToggle)
            fpsCounterToggle.SetIsOnWithoutNotify(data.showFpsCounter);
        if (devConsoleToggle)
            devConsoleToggle.SetIsOnWithoutNotify(data.enableDevConsole);

        SyncHdrControls(data);
    }

    private static bool IsHdrDisplayAvailable()
    {
        return (SystemInfo.hdrDisplaySupportFlags & HDRDisplaySupportFlags.Supported) != 0
            && HDROutputSettings.main != null
            && HDROutputSettings.main.available;
    }

    private void SyncHdrControls(GameSettingsData data)
    {
        bool hdrAvailable = IsHdrDisplayAvailable();
        bool hdrActive = hdrAvailable && data.hdrOutput;

        Color activeLabelColor = new(0.95f, 0.90f, 0.82f, 1f);
        Color disabledLabelColor = new(0.50f, 0.46f, 0.44f, 0.65f);

        if (hdrLabelText)
        {
            hdrLabelText.text = hdrAvailable ? "HDR OUTPUT" : "HDR (UNAVAILABLE)";
            hdrLabelText.color = hdrAvailable ? activeLabelColor : disabledLabelColor;
        }

        if (hdrToggle)
        {
            hdrToggle.interactable = hdrAvailable;
            hdrToggle.SetIsOnWithoutNotify(hdrActive);
        }

        if (hdrPaperWhiteLabelText)
            hdrPaperWhiteLabelText.color = hdrActive ? activeLabelColor : disabledLabelColor;

        if (hdrPaperWhiteSlider)
        {
            hdrPaperWhiteSlider.interactable = hdrActive;
            hdrPaperWhiteSlider.SetValueWithoutNotify(data.hdrPaperWhiteNits);
        }

        if (hdrPaperWhiteValueText)
        {
            hdrPaperWhiteValueText.SetText("{0}", (float)data.hdrPaperWhiteNits);
            hdrPaperWhiteValueText.color = hdrActive ? new Color(0.98f, 0.94f, 0.88f, 1f) : disabledLabelColor;
        }
    }

    public void SetHdrOutput()
    {
        bool available = IsHdrDisplayAvailable();
        bool enabled = available && hdrToggle && hdrToggle.isOn;
        GameSettingsData data = SettingsManager.Current;
        data.hdrOutput = enabled;
        ApplyHdrRuntime(enabled, data.hdrPaperWhiteNits);
        SyncHdrControls(data);
        SettingsManager.Save();
    }

    public void SetHdrPaperWhite()
    {
        if (!hdrPaperWhiteSlider)
            return;
        int nits = Mathf.Clamp(Mathf.RoundToInt(hdrPaperWhiteSlider.value / 10f) * 10, 80, 400);
        GameSettingsData data = SettingsManager.Current;
        data.hdrPaperWhiteNits = nits;
        ApplyHdrRuntime(data.hdrOutput, nits);
        SyncHdrControls(data);
        SettingsManager.Save();
    }

    private void ApplyHdrRuntime(bool requestedEnable, int paperWhiteNits)
    {
        bool available = IsHdrDisplayAvailable();
        bool enableHdr = available && requestedEnable;

        if (available)
        {
            HDROutputSettings hdr = HDROutputSettings.main;
            // URP performs its own ACES HDR tonemapping + PQ ST.2084 OETF; keep engine auto-tonemap OFF to avoid double tonemapping.
            hdr.automaticHDRTonemapping = false;
            hdr.paperWhiteNits = Mathf.Clamp(paperWhiteNits, 80, 400);
            if (hdr.active != enableHdr)
                hdr.RequestHDRModeChange(enableHdr);
        }

        // Sync URP ACES HDR Tonemapping parameters (true 0.005 nit black floor, display-matched peak preset,
        // and user paper white so UI & SDR diffuse stay balanced without raised blacks or blinding HUD).
        Volume vol = postProcessing ? postProcessing.GetComponent<Volume>() : null;
        if (!vol)
            vol = FindAnyObjectByType<Volume>();
        if (vol && vol.profile && vol.profile.TryGet(out Tonemapping tonemap))
        {
            tonemap.detectPaperWhite.overrideState = true;
            tonemap.detectPaperWhite.value = false;
            tonemap.paperWhite.overrideState = true;
            tonemap.paperWhite.value = Mathf.Clamp(paperWhiteNits, 80, 400);
            tonemap.detectBrightnessLimits.overrideState = true;
            tonemap.detectBrightnessLimits.value = true;
            tonemap.minNits.overrideState = true;
            tonemap.minNits.value = 0.005f;

            if (available)
            {
                int displayMax = HDROutputSettings.main.maxToneMapLuminance;
                tonemap.acesPreset.overrideState = true;
                if (displayMax >= 2800)
                    tonemap.acesPreset.value = HDRACESPreset.ACES4000Nits;
                else if (displayMax >= 1400)
                    tonemap.acesPreset.value = HDRACESPreset.ACES2000Nits;
                else
                    tonemap.acesPreset.value = HDRACESPreset.ACES1000Nits;
            }
        }
    }

    public void SetDisplayMode(int modeIndex)
    {
        int clamped = Mathf.Clamp(modeIndex, 0, 2);
        GameSettingsData data = SettingsManager.Current;
        data.displayMode = clamped;
        if (borderlessWarningText)
            borderlessWarningText.gameObject.SetActive(ShouldShowBorderlessWarning(clamped));
        ApplyDisplayAndResolutionRuntime(clamped, data.resolutionWidth, data.resolutionHeight);
        SettingsManager.Save();
    }

    private static bool ShouldShowBorderlessWarning(int modeIndex)
    {
        if (modeIndex != 1)
            return false;
        return Application.platform == RuntimePlatform.WindowsPlayer
            || Application.platform == RuntimePlatform.WindowsEditor;
    }

    public void SetResolutionIndex(int index)
    {
        if (index < 0 || index >= availableResolutions.Count)
            return;

        Vector2Int res = availableResolutions[index];
        GameSettingsData data = SettingsManager.Current;
        data.resolutionWidth = res.x;
        data.resolutionHeight = res.y;
        ApplyDisplayAndResolutionRuntime(data.displayMode, res.x, res.y);
        SettingsManager.Save();
    }

    public void SetQualityLevel(int levelIndex)
    {
        if (levelIndex < 0 || levelIndex >= QualitySettings.names.Length)
            return;

        QualitySettings.SetQualityLevel(levelIndex, true);
        QualitySettings.vSyncCount = SettingsManager.Current.vsync ? 1 : 0;
        SettingsManager.Current.qualityLevel = levelIndex;
        ApplyAntiAliasingRuntime(SettingsManager.Current.antiAliasing);
        ApplyHdrRuntime(SettingsManager.Current.hdrOutput, SettingsManager.Current.hdrPaperWhiteNits);
        SettingsManager.Save();
    }

    public void SetAntiAliasing(int modeIndex)
    {
        int clamped = Mathf.Clamp(modeIndex, 0, AntiAliasingOptions.Count - 1);
        SettingsManager.Current.antiAliasing = clamped;
        ApplyAntiAliasingRuntime(clamped);
        SettingsManager.Save();
    }

    public void SetMasterVolume()
    {
        if (!masterSlider)
            return;
        float vol = masterSlider.value;
        SettingsManager.Current.masterVolume = vol;
        ApplyAllAudioVolumes(vol, SettingsManager.Current.musicVolume, SettingsManager.Current.sfxVolume);
        SettingsManager.Save();
    }

    public void SetVignette()
    {
        bool enabled = vignetteToggle && vignetteToggle.isOn;
        SettingsManager.Current.vignette = enabled;
        ApplyPostProcessOverrides(enabled, SettingsManager.Current.chromaticAberration, SettingsManager.Current.bloom);
        SettingsManager.Save();
    }

    public void SetChromaticAberration()
    {
        bool enabled = chromaticAberrationToggle && chromaticAberrationToggle.isOn;
        SettingsManager.Current.chromaticAberration = enabled;
        ApplyPostProcessOverrides(SettingsManager.Current.vignette, enabled, SettingsManager.Current.bloom);
        SettingsManager.Save();
    }

    public void SetBloom()
    {
        bool enabled = bloomToggle && bloomToggle.isOn;
        SettingsManager.Current.bloom = enabled;
        ApplyPostProcessOverrides(
            SettingsManager.Current.vignette,
            SettingsManager.Current.chromaticAberration,
            enabled
        );
        SettingsManager.Save();
    }

    public void SetFpsCounter()
    {
        bool enabled = fpsCounterToggle && fpsCounterToggle.isOn;
        SettingsManager.Current.showFpsCounter = enabled;
        FpsCounterHUD.SetVisible(enabled, menuFont);
        SettingsManager.Save();
    }

    public void SetDevConsole()
    {
        bool enabled = devConsoleToggle && devConsoleToggle.isOn;
        SettingsManager.Current.enableDevConsole = enabled;
        if (!enabled)
            DevConsole.CloseIfOpen();
        SettingsManager.Save();
    }

    public void SetVsync()
    {
        bool enabled = vSyncToggle && vSyncToggle.isOn;
        QualitySettings.vSyncCount = enabled ? 1 : 0;
        if (fpsSlider)
            fpsSlider.interactable = !enabled;

        SettingsManager.Current.vsync = enabled;
        SettingsManager.Save();
    }

    // Backwards-compatibility shims for any old UnityEvents in scenes
    public void SetFullscreen() => SetDisplayMode((SettingsManager.Current.displayMode + 1) % 3);

    public void SetPostProcessing() => SetVignette();

    public void SetPlayerSpeed()
    {
        bool enabled = playerSpeedToggle && playerSpeedToggle.isOn;
        if (playerSpeed)
            playerSpeed.SetActive(enabled);

        SettingsManager.Current.showPlayerSpeed = enabled;
        SettingsManager.Save();
    }

    public void SetInvinciblity()
    {
        bool enabled = invincibilityToggle && invincibilityToggle.isOn;
        if (attributesManager)
            attributesManager.invincibility = enabled;

        SettingsManager.Current.invincibility = enabled;
        SettingsManager.Save();
    }

    public void SetFovValue()
    {
        if (!fovSlider)
            return;
        int fovValue = Mathf.RoundToInt(fovSlider.value);
        ApplyFovRuntime(fovValue);

        SettingsManager.Current.fov = fovValue;
        SettingsManager.Save();
    }

    public void SetSensitivityValue()
    {
        if (!sensSlider)
            return;
        float sensValue = sensSlider.value;
        ApplySensitivityRuntime(sensValue);

        SettingsManager.Current.sensitivity = sensValue;
        SettingsManager.Save();
    }

    public void SetSFXVolume()
    {
        if (!sfxSlider)
            return;
        float volume = sfxSlider.value;
        SettingsManager.Current.sfxVolume = volume;
        ApplyAllAudioVolumes(SettingsManager.Current.masterVolume, SettingsManager.Current.musicVolume, volume);
        SettingsManager.Save();
    }

    public void SetMusicVolume()
    {
        if (!musicSlider)
            return;
        float volume = musicSlider.value;
        SettingsManager.Current.musicVolume = volume;
        ApplyAllAudioVolumes(SettingsManager.Current.masterVolume, volume, SettingsManager.Current.sfxVolume);
        SettingsManager.Save();
    }

    public void SetFpsValue()
    {
        if (!fpsSlider)
            return;
        int fpsValue = Mathf.RoundToInt(fpsSlider.value);
        ApplyFpsRuntime(fpsValue);

        SettingsManager.Current.targetFps = fpsValue;
        SettingsManager.Save();
    }

    public void SetWave(bool updateTextOnly)
    {
        if (!waveSpawner)
            return;

        if (!updateTextOnly && waveSlider)
            waveSpawner.nextWave = Mathf.RoundToInt(waveSlider.value);

        if (mainMenu && mainMenu._waveText)
            mainMenu._waveText.SetText("{0}", waveSpawner.nextWave + 1);
    }

    private void ApplyDisplayAndResolutionRuntime(int modeIndex, int width, int height)
    {
        FullScreenMode mode = modeIndex switch
        {
            0 => FullScreenMode.ExclusiveFullScreen,
            2 => FullScreenMode.Windowed,
            _ => FullScreenMode.FullScreenWindow,
        };

        int nativeW = Display.main.systemWidth > 0 ? Display.main.systemWidth : Screen.currentResolution.width;
        int nativeH = Display.main.systemHeight > 0 ? Display.main.systemHeight : Screen.currentResolution.height;

        int targetW;
        int targetH;
        if (width >= 640 && height >= 360)
        {
            targetW = width;
            targetH = height;
        }
        else if (mode == FullScreenMode.Windowed)
        {
            targetW = Mathf.Clamp(Mathf.RoundToInt(nativeW * 0.8f), 1280, nativeW);
            targetH = Mathf.Clamp(Mathf.RoundToInt(nativeH * 0.8f), 720, nativeH);
        }
        else
        {
            targetW = nativeW;
            targetH = nativeH;
        }

        if (Screen.width == targetW && Screen.height == targetH && Screen.fullScreenMode == mode)
            return;

        Screen.SetResolution(targetW, targetH, mode);
    }

    private static void ApplyAntiAliasingRuntime(int aaIndex)
    {
        // 0 = Off, 1 = FXAA, 2 = SMAA, 3 = MSAA 2x, 4 = MSAA 4x
        int msaaSamples = aaIndex switch
        {
            3 => 2,
            4 => 4,
            _ => 1,
        };

        if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset activeUrp)
            activeUrp.msaaSampleCount = msaaSamples;
        else if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultUrp)
            defaultUrp.msaaSampleCount = msaaSamples;

        AntialiasingMode postMode = aaIndex switch
        {
            1 => AntialiasingMode.FastApproximateAntialiasing,
            2 => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
            _ => AntialiasingMode.None,
        };

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (!cam)
                continue;

            cam.allowMSAA = msaaSamples > 1;

            if (!cam.TryGetComponent<UniversalAdditionalCameraData>(out var camData))
                continue;

            if (camData.renderType != CameraRenderType.Base)
            {
                camData.antialiasing = AntialiasingMode.None;
                continue;
            }

            camData.antialiasing = postMode;
            camData.antialiasingQuality = AntialiasingQuality.High;
            camData.dithering = true;
        }
    }

    private void ApplyPostProcessOverrides(bool vignetteEnabled, bool chromaticEnabled, bool bloomEnabled)
    {
        Volume vol = postProcessing ? postProcessing.GetComponent<Volume>() : null;
        if (!vol)
            vol = FindAnyObjectByType<Volume>();
        if (!vol || !vol.profile)
            return;

        if (vol.profile.TryGet(out Vignette vig))
            vig.active = vignetteEnabled;

        if (vol.profile.TryGet(out ChromaticAberration ca))
            ca.active = chromaticEnabled;

        if (vol.profile.TryGet(out Bloom bl))
            bl.active = bloomEnabled;
    }

    private void ApplyAllAudioVolumes(float master, float music, float sfx)
    {
        float effMusic = Mathf.Max(master * music, 0.0001f);
        float effSfx = Mathf.Max(master * sfx, 0.0001f);

        if (myMixer)
        {
            myMixer.SetFloat("Music", Mathf.Log10(effMusic) * 20f);
            myMixer.SetFloat("SFX", Mathf.Log10(effSfx) * 20f);
        }

        if (masterValueText)
            masterValueText.SetText("{0}", Mathf.RoundToInt(master * 100f));
        if (mainMenu && mainMenu._musicText)
            mainMenu._musicText.SetText("{0}", Mathf.RoundToInt(music * 100f));
        if (mainMenu && mainMenu._sfxText)
            mainMenu._sfxText.SetText("{0}", Mathf.RoundToInt(sfx * 100f));
    }

    private void ApplyFovRuntime(int fovValue)
    {
        if (mainMenu && mainMenu._fovText)
            mainMenu._fovText.SetText("{0}", fovValue);
        CameraEffects.SetCachedFov(fovValue);
    }

    private void ApplySensitivityRuntime(float sensValue)
    {
        if (mainMenu && mainMenu._sensText)
            mainMenu._sensText.SetText("{0}", Mathf.RoundToInt(sensValue));
        MouseLook.SetCachedSensitivity(sensValue);
    }

    private void ApplyFpsRuntime(int fpsValue)
    {
        if (fpsLock)
            fpsLock.ApplyFrameRate(fpsValue);
        else
            Application.targetFrameRate = fpsValue >= 1000 ? -1 : fpsValue;

        if (mainMenu && mainMenu._fpsText)
            mainMenu._fpsText.SetText("{0}", fpsValue);
    }

    // -------------------------------------------------------------------------
    // UI Layout Helpers (strict uppercase, aligned 2-column grid, real TMP_Dropdown)
    // -------------------------------------------------------------------------
    private void CreateSectionHeader(string name, Transform parent, float colCenterX, float y, string title)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX, y);
        rt.sizeDelta = new Vector2(960f, 52f);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        ApplyCleanRetroFont(tmp, 42f, new Color(0.92f, 0.22f, 0.16f, 1f), TextAlignmentOptions.Left);
        tmp.text = title;

        // Clean crimson underline beneath header
        var line = new GameObject("Underline", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        line.transform.SetParent(go.transform, false);
        RectTransform lr = line.GetComponent<RectTransform>();
        lr.anchorMin = new Vector2(0f, 0f);
        lr.anchorMax = new Vector2(1f, 0f);
        lr.pivot = new Vector2(0.5f, 0f);
        lr.sizeDelta = new Vector2(0f, 3f);
        lr.anchoredPosition = new Vector2(0f, -4f);
        Image img = line.GetComponent<Image>();
        img.color = new Color(0.65f, 0.10f, 0.08f, 0.85f);
        img.raycastTarget = false;
    }

    private TMP_Text CreateInlineWarning(string name, Transform parent, float colCenterX, float y, string message)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX - 75f, y);
        rt.sizeDelta = new Vector2(560f, 24f);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        ApplyCleanRetroFont(tmp, 16f, new Color(0.98f, 0.72f, 0.25f, 0.95f), TextAlignmentOptions.MidlineLeft);
        tmp.text = message;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        go.SetActive(false);
        return tmp;
    }

    private TMP_Text CreateRowLabel(string name, Transform parent, float colCenterX, float y, string text)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX - 480f, y);
        rt.sizeDelta = new Vector2(360f, 56f);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        ApplyCleanRetroFont(tmp, 34f, new Color(0.95f, 0.92f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);
        tmp.text = text.ToUpperInvariant();
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }

    private void ApplyCleanRetroFont(TMP_Text tmp, float fontSize, Color color, TextAlignmentOptions alignment)
    {
        if (!tmp)
            return;
        if (menuFont)
            tmp.font = menuFont;
        if (menuFontMaterial)
            tmp.fontSharedMaterial = menuFontMaterial;
        tmp.fontStyle = FontStyles.Bold;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
    }

    private static void PlaceToggle(Toggle toggle, Transform parent, float colCenterX, float y)
    {
        toggle.transform.SetParent(parent, false);
        RectTransform rt = toggle.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX - 65f, y);
        // Normalize checkbox scale identically across Arena (0.6) and Main Menu (1.0)
        rt.localScale = new Vector3(0.85f, 0.85f, 0.85f);
    }

    private void PlaceSlider(Slider slider, Transform parent, float colCenterX, float y)
    {
        slider.transform.SetParent(parent, false);
        RectTransform rt = slider.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX - 75f, y);
        // Original sliders are 800x80; uniform 0.58 scale gives crisp ~464px width identically in both scenes
        rt.sizeDelta = new Vector2(800f, 80f);
        rt.localScale = new Vector3(0.58f, 0.58f, 0.58f);

        // Style left slider fill with one static full-width rust2 texture clipped by RectMask2D (no stretching or tiling)
        if (slider.fillRect && slider.fillRect.TryGetComponent<Image>(out var fillImg))
        {
            Sprite targetSprite = sliderFillRust2Sprite ? sliderFillRust2Sprite : uiSteelSprite;
            fillImg.sprite = null;
            fillImg.color = Color.clear;
            fillImg.raycastTarget = false;

            if (!slider.fillRect.TryGetComponent<RectMask2D>(out _))
                slider.fillRect.gameObject.AddComponent<RectMask2D>();

            Transform staticTexTr = slider.fillRect.Find("StaticRustFill");
            GameObject staticTexGo;
            if (staticTexTr)
            {
                staticTexGo = staticTexTr.gameObject;
            }
            else
            {
                staticTexGo = new GameObject(
                    "StaticRustFill",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image)
                );
                staticTexGo.transform.SetParent(slider.fillRect, false);
            }

            RectTransform staticRt = staticTexGo.GetComponent<RectTransform>();
            staticRt.anchorMin = new Vector2(0f, 0f);
            staticRt.anchorMax = new Vector2(0f, 1f);
            staticRt.pivot = new Vector2(0f, 0.5f);
            staticRt.anchoredPosition = Vector2.zero;
            staticRt.sizeDelta = new Vector2(800f, 0f);

            Image staticImg = staticTexGo.GetComponent<Image>();
            staticImg.sprite = targetSprite;
            staticImg.type = Image.Type.Simple;
            staticImg.color = new Color(0.92f, 0.88f, 0.85f, 1f);
            staticImg.raycastTarget = false;
        }

        // Restyle slider value number (e.g. 89, 120, 500) to crisp clean bold font (no unreadable rust texture!)
        TMP_Text valTmp = slider.GetComponentInChildren<TMP_Text>(true);
        if (valTmp)
        {
            if (menuFont)
                valTmp.font = menuFont;
            if (menuFontMaterial)
                valTmp.fontSharedMaterial = menuFontMaterial;
            valTmp.fontStyle = FontStyles.Bold;
            valTmp.color = new Color(0.96f, 0.92f, 0.85f, 1f);
        }
    }

    private static Toggle CloneToggle(
        string name,
        Toggle template,
        Transform parent,
        float colCenterX,
        float y,
        UnityEngine.Events.UnityAction onChanged
    )
    {
        Toggle t = Instantiate(template, parent);
        t.name = name;
        t.onValueChanged = new Toggle.ToggleEvent();
        PlaceToggle(t, parent, colCenterX, y);
        t.onValueChanged.AddListener(_ => onChanged());
        return t;
    }

    private Slider CloneSlider(
        string name,
        Slider template,
        Transform parent,
        float colCenterX,
        float y,
        UnityEngine.Events.UnityAction onChanged,
        out TMP_Text valueText
    )
    {
        Slider s = Instantiate(template, parent);
        s.name = name;
        s.onValueChanged = new Slider.SliderEvent();
        s.minValue = 0.0001f;
        s.maxValue = 1f;
        s.wholeNumbers = false;
        PlaceSlider(s, parent, colCenterX, y);
        s.onValueChanged.AddListener(_ => onChanged());
        valueText = s.GetComponentInChildren<TMP_Text>(true);
        return s;
    }

    private TMP_Dropdown CreateDropdown(string name, Transform parent, float colCenterX, float y, List<string> options)
    {
        const float width = 440f;
        const float height = 50f;
        const float itemHeight = 48f;

        var root = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(TMP_Dropdown)
        );
        root.transform.SetParent(parent, false);
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(colCenterX - 75f, y);
        rt.sizeDelta = new Vector2(width, height);

        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0.16f, 0.03f, 0.02f, 0.96f);

        // Caption Label
        var capObj = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        capObj.transform.SetParent(root.transform, false);
        RectTransform capRt = capObj.GetComponent<RectTransform>();
        capRt.anchorMin = Vector2.zero;
        capRt.anchorMax = Vector2.one;
        capRt.offsetMin = new Vector2(18f, 0f);
        capRt.offsetMax = new Vector2(-46f, 0f);
        TextMeshProUGUI capTmp = capObj.GetComponent<TextMeshProUGUI>();
        ApplyCleanRetroFont(capTmp, 28f, new Color(0.96f, 0.92f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);

        // Arrow indicator
        var arrowObj = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        arrowObj.transform.SetParent(root.transform, false);
        RectTransform arrowRt = arrowObj.GetComponent<RectTransform>();
        arrowRt.anchorMin = new Vector2(1f, 0f);
        arrowRt.anchorMax = new Vector2(1f, 1f);
        arrowRt.pivot = new Vector2(1f, 0.5f);
        arrowRt.sizeDelta = new Vector2(40f, 0f);
        arrowRt.anchoredPosition = new Vector2(-8f, 0f);
        TextMeshProUGUI arrowTmp = arrowObj.GetComponent<TextMeshProUGUI>();
        if (menuFont)
            arrowTmp.font = menuFont;
        arrowTmp.text = "V";
        arrowTmp.fontSize = 24f;
        arrowTmp.color = new Color(0.85f, 0.25f, 0.20f, 1f);
        arrowTmp.alignment = TextAlignmentOptions.Center;
        arrowTmp.raycastTarget = false;

        // Dropdown Template (scroll view + item)
        var templateObj = new GameObject(
            "Template",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(ScrollRect)
        );
        templateObj.transform.SetParent(root.transform, false);
        RectTransform tplRt = templateObj.GetComponent<RectTransform>();
        tplRt.anchorMin = new Vector2(0f, 0f);
        tplRt.anchorMax = new Vector2(1f, 0f);
        tplRt.pivot = new Vector2(0.5f, 1f);
        tplRt.anchoredPosition = new Vector2(0f, -2f);
        tplRt.sizeDelta = new Vector2(0f, Mathf.Min(options.Count, 6) * itemHeight + 8f);
        templateObj.GetComponent<Image>().color = new Color(0.08f, 0.02f, 0.02f, 0.98f);

        var viewportObj = new GameObject(
            "Viewport",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Mask)
        );
        viewportObj.transform.SetParent(templateObj.transform, false);
        RectTransform vpRt = viewportObj.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(2f, 2f);
        vpRt.offsetMax = new Vector2(-2f, -2f);
        viewportObj.GetComponent<Image>().color = Color.white;
        viewportObj.GetComponent<Mask>().showMaskGraphic = false;

        var contentObj = new GameObject("Content", typeof(RectTransform));
        contentObj.transform.SetParent(viewportObj.transform, false);
        RectTransform contentRt = contentObj.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, itemHeight);

        var itemObj = new GameObject("Item", typeof(RectTransform), typeof(Toggle));
        itemObj.transform.SetParent(contentObj.transform, false);
        RectTransform itemRt = itemObj.GetComponent<RectTransform>();
        itemRt.anchorMin = new Vector2(0f, 0.5f);
        itemRt.anchorMax = new Vector2(1f, 0.5f);
        itemRt.sizeDelta = new Vector2(0f, itemHeight);

        var itemBgObj = new GameObject("Item Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        itemBgObj.transform.SetParent(itemObj.transform, false);
        RectTransform itemBgRt = itemBgObj.GetComponent<RectTransform>();
        itemBgRt.anchorMin = Vector2.zero;
        itemBgRt.anchorMax = Vector2.one;
        itemBgRt.offsetMin = Vector2.zero;
        itemBgRt.offsetMax = Vector2.zero;
        Image itemBg = itemBgObj.GetComponent<Image>();
        itemBg.color = new Color(0.14f, 0.03f, 0.02f, 1f);

        var itemCheckObj = new GameObject(
            "Item Checkmark",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image)
        );
        itemCheckObj.transform.SetParent(itemObj.transform, false);
        RectTransform checkRt = itemCheckObj.GetComponent<RectTransform>();
        checkRt.anchorMin = new Vector2(0f, 0f);
        checkRt.anchorMax = new Vector2(0f, 1f);
        checkRt.pivot = new Vector2(0f, 0.5f);
        checkRt.sizeDelta = new Vector2(6f, 0f);
        checkRt.anchoredPosition = Vector2.zero;
        Image checkImg = itemCheckObj.GetComponent<Image>();
        checkImg.color = new Color(0.95f, 0.20f, 0.14f, 1f);

        var itemLblObj = new GameObject(
            "Item Label",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        itemLblObj.transform.SetParent(itemObj.transform, false);
        RectTransform itemLblRt = itemLblObj.GetComponent<RectTransform>();
        itemLblRt.anchorMin = Vector2.zero;
        itemLblRt.anchorMax = Vector2.one;
        itemLblRt.offsetMin = new Vector2(18f, 0f);
        itemLblRt.offsetMax = new Vector2(-12f, 0f);
        TextMeshProUGUI itemLbl = itemLblObj.GetComponent<TextMeshProUGUI>();
        ApplyCleanRetroFont(itemLbl, 26f, new Color(0.96f, 0.92f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);

        Toggle itemToggle = itemObj.GetComponent<Toggle>();
        itemToggle.targetGraphic = itemBg;
        itemToggle.graphic = checkImg;
        ColorBlock itemCb = itemToggle.colors;
        itemCb.normalColor = new Color(0.14f, 0.03f, 0.02f, 1f);
        itemCb.highlightedColor = new Color(0.55f, 0.06f, 0.03f, 1f);
        itemCb.pressedColor = new Color(0.30f, 0.03f, 0.02f, 1f);
        itemCb.selectedColor = itemCb.highlightedColor;
        itemToggle.colors = itemCb;

        ScrollRect sr = templateObj.GetComponent<ScrollRect>();
        sr.content = contentRt;
        sr.viewport = vpRt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;

        templateObj.SetActive(false);

        TMP_Dropdown dd = root.GetComponent<TMP_Dropdown>();
        dd.targetGraphic = bg;
        dd.template = tplRt;
        dd.captionText = capTmp;
        dd.itemText = itemLbl;
        ColorBlock ddCb = dd.colors;
        ddCb.normalColor = new Color(0.24f, 0.04f, 0.02f, 0.96f);
        ddCb.highlightedColor = new Color(0.65f, 0.06f, 0.03f, 1f);
        ddCb.pressedColor = new Color(0.16f, 0.02f, 0.01f, 1f);
        ddCb.selectedColor = ddCb.normalColor;
        dd.colors = ddCb;

        dd.ClearOptions();
        dd.AddOptions(options);
        return dd;
    }
}
