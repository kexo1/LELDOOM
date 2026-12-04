using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        Screen.fullScreen = data.fullscreen;
    }

    private void Start()
    {
        if (settings)
            settings.ApplyAllSettings();
    }

    public void PlayGame()
    {
        SceneManager.LoadScene("Arena");
    }

    public void QuitGame()
    {
        SettingsManager.Save();
        Application.Quit();
    }
}
