using TMPro;
using UnityEngine;

public class MainMenu : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Settings settings;

    [Header("TextMesh")]
    public TMP_Text _musicText;
    public TMP_Text _sfxText;
    public TMP_Text _fpsText;
    public TMP_Text _fovText;
    public TMP_Text _sensText;
    public TMP_Text _waveText;

    private void Awake()
    {
        Time.timeScale = 1f;
        GameSettingsData data = SettingsManager.Current;

        if (data.qualityLevel >= 0 && data.qualityLevel < QualitySettings.names.Length)
            QualitySettings.SetQualityLevel(data.qualityLevel, true);
        QualitySettings.vSyncCount = data.vsync ? 1 : 0;

        Screen.fullScreenMode = data.displayMode switch
        {
            0 => FullScreenMode.ExclusiveFullScreen,
            2 => FullScreenMode.Windowed,
            _ => FullScreenMode.FullScreenWindow
        };
    }

    private void Start()
    {
        if (settings)
            settings.ApplyAllSettings();
    }

    public void PlayGame()
    {
        SceneLoader.LoadScene("Arena");
    }

    public void QuitGame()
    {
        SettingsManager.Save();
        Application.Quit();
    }
}
