using TMPro;
using UnityEngine;
#if UNITY_EDITOR && USE_NEW_LOGO
using UnityEditor;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
#endif

public class MainMenu : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private Settings settings;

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

#if UNITY_EDITOR && USE_NEW_LOGO
        ApplyEditorNewLogoOverride();
#endif
    }

#if UNITY_EDITOR && USE_NEW_LOGO
    private static void ApplyEditorNewLogoOverride()
    {
        if (SceneManager.GetActiveScene().name != "Main Menu")
            return;

        VideoClip newClip = AssetDatabase.LoadAssetAtPath<VideoClip>("Assets/GameAssets/Menu/LELDOOM_Fire_Proto.webm");
        if (!newClip)
            return;

        VideoPlayer[] players = FindObjectsByType<VideoPlayer>(FindObjectsInactive.Include);
        for (int i = 0; i < players.Length; i++)
        {
            players[i].clip = newClip;
            if (players[i].isPlaying)
                players[i].Play();
        }
    }
#endif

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
