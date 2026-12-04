using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class Settings : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private AudioMixer myMixer;
    [SerializeField] private FpsLock fpsLock;
    [SerializeField] private MainMenu mainMenu;
    [SerializeField] private AttributesManager attributesManager;
    [SerializeField] private WaveSpawner waveSpawner;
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

    public void ApplyAllSettings(bool saveAfter = false)
    {
        GameSettingsData data = SettingsManager.Current;

        if (data.qualityLevel >= 0 && data.qualityLevel < QualitySettings.names.Length)
            QualitySettings.SetQualityLevel(data.qualityLevel, true);

        Screen.fullScreen = data.fullscreen;
        if (fullScreenToggle) fullScreenToggle.SetIsOnWithoutNotify(data.fullscreen);

        QualitySettings.vSyncCount = data.vsync ? 1 : 0;
        if (vSyncToggle) vSyncToggle.SetIsOnWithoutNotify(data.vsync);
        if (fpsSlider)
        {
            fpsSlider.maxValue = 1000f;
            fpsSlider.wholeNumbers = true;
            fpsSlider.interactable = !data.vsync;
            fpsSlider.SetValueWithoutNotify(data.targetFps);
        }
        ApplyFpsRuntime(data.targetFps);

        if (musicSlider) musicSlider.SetValueWithoutNotify(data.musicVolume);
        ApplyMusicRuntime(data.musicVolume);

        if (sfxSlider) sfxSlider.SetValueWithoutNotify(data.sfxVolume);
        ApplySfxRuntime(data.sfxVolume);

        if (fovSlider) fovSlider.SetValueWithoutNotify(data.fov);
        ApplyFovRuntime(data.fov);

        if (sensSlider) sensSlider.SetValueWithoutNotify(data.sensitivity);
        ApplySensitivityRuntime(data.sensitivity);

        if (postProcessing) postProcessing.SetActive(data.postProcessing);
        if (postProcessToggle) postProcessToggle.SetIsOnWithoutNotify(data.postProcessing);

        if (playerSpeed) playerSpeed.SetActive(data.showPlayerSpeed);
        if (playerSpeedToggle) playerSpeedToggle.SetIsOnWithoutNotify(data.showPlayerSpeed);

        if (attributesManager) attributesManager.invincibility = data.invincibility;
        if (invincibilityToggle) invincibilityToggle.SetIsOnWithoutNotify(data.invincibility);

        if (saveAfter) SettingsManager.Save();
    }

    public void SetVsync()
    {
        bool enabled = vSyncToggle && vSyncToggle.isOn;
        QualitySettings.vSyncCount = enabled ? 1 : 0;
        if (fpsSlider) fpsSlider.interactable = !enabled;

        SettingsManager.Current.vsync = enabled;
        SettingsManager.Save();
    }

    public void SetFullscreen()
    {
        bool enabled = fullScreenToggle && fullScreenToggle.isOn;
        Screen.fullScreen = enabled;

        SettingsManager.Current.fullscreen = enabled;
        SettingsManager.Save();
    }

    public void SetPostProcessing()
    {
        bool enabled = postProcessToggle && postProcessToggle.isOn;
        if (postProcessing) postProcessing.SetActive(enabled);

        SettingsManager.Current.postProcessing = enabled;
        SettingsManager.Save();
    }

    public void SetPlayerSpeed()
    {
        bool enabled = playerSpeedToggle && playerSpeedToggle.isOn;
        if (playerSpeed) playerSpeed.SetActive(enabled);

        SettingsManager.Current.showPlayerSpeed = enabled;
        SettingsManager.Save();
    }

    public void SetInvinciblity()
    {
        bool enabled = invincibilityToggle && invincibilityToggle.isOn;
        if (attributesManager) attributesManager.invincibility = enabled;

        SettingsManager.Current.invincibility = enabled;
        SettingsManager.Save();
    }

    public void SetFovValue()
    {
        if (!fovSlider) return;
        int fovValue = Mathf.RoundToInt(fovSlider.value);
        ApplyFovRuntime(fovValue);

        SettingsManager.Current.fov = fovValue;
        SettingsManager.Save();
    }

    public void SetSensitivityValue()
    {
        if (!sensSlider) return;
        float sensValue = sensSlider.value;
        ApplySensitivityRuntime(sensValue);

        SettingsManager.Current.sensitivity = sensValue;
        SettingsManager.Save();
    }

    public void SetSFXVolume()
    {
        if (!sfxSlider) return;
        float volume = sfxSlider.value;
        ApplySfxRuntime(volume);

        SettingsManager.Current.sfxVolume = volume;
        SettingsManager.Save();
    }

    public void SetMusicVolume()
    {
        if (!musicSlider) return;
        float volume = musicSlider.value;
        ApplyMusicRuntime(volume);

        SettingsManager.Current.musicVolume = volume;
        SettingsManager.Save();
    }

    public void SetFpsValue()
    {
        if (!fpsSlider) return;
        int fpsValue = Mathf.RoundToInt(fpsSlider.value);
        ApplyFpsRuntime(fpsValue);

        SettingsManager.Current.targetFps = fpsValue;
        SettingsManager.Save();
    }

    public void SetWave(bool updateTextOnly)
    {
        if (!waveSpawner) return;

        if (!updateTextOnly && waveSlider)
            waveSpawner.nextWave = Mathf.RoundToInt(waveSlider.value);

        if (mainMenu && mainMenu._waveText)
            mainMenu._waveText.text = (waveSpawner.nextWave + 1).ToString();
    }

    public void SetQualityLevel(int levelIndex)
    {
        if (levelIndex < 0 || levelIndex >= QualitySettings.names.Length) return;

        QualitySettings.SetQualityLevel(levelIndex, true);
        SettingsManager.Current.qualityLevel = levelIndex;
        SettingsManager.Save();
    }

    private void ApplyFovRuntime(int fovValue)
    {
        if (mainMenu && mainMenu._fovText) mainMenu._fovText.text = fovValue.ToString();
        CameraEffects.SetCachedFov(fovValue);
    }

    private void ApplySensitivityRuntime(float sensValue)
    {
        if (mainMenu && mainMenu._sensText) mainMenu._sensText.text = Mathf.RoundToInt(sensValue).ToString();
        MouseLook.SetCachedSensitivity(sensValue);
    }

    private void ApplySfxRuntime(float volume)
    {
        if (myMixer) myMixer.SetFloat("SFX", Mathf.Log10(Mathf.Max(volume, 0.0001f)) * 20f);
        if (mainMenu && mainMenu._sfxText) mainMenu._sfxText.text = Mathf.RoundToInt(volume * 100f).ToString();
    }

    private void ApplyMusicRuntime(float volume)
    {
        if (myMixer) myMixer.SetFloat("Music", Mathf.Log10(Mathf.Max(volume, 0.0001f)) * 20f);
        if (mainMenu && mainMenu._musicText) mainMenu._musicText.text = Mathf.RoundToInt(volume * 100f).ToString();
    }

    private void ApplyFpsRuntime(int fpsValue)
    {
        if (fpsLock)
            fpsLock.ApplyFrameRate(fpsValue);
        else
            Application.targetFrameRate = fpsValue;

        if (mainMenu && mainMenu._fpsText) mainMenu._fpsText.text = fpsValue.ToString();
    }
}
