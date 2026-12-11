using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class PlayerUI : MonoBehaviour
{
    public TMP_Text _healthText;
    [SerializeField] private GameObject pauseMenu;
    [FormerlySerializedAs("backround")]
    [SerializeField] private GameObject background;
    [SerializeField] private GameObject optionsMenu;
    [SerializeField] private GameObject youDiedText;
    [SerializeField] private GameObject respawnButton;
    [SerializeField] private GameObject playerObject;
    [SerializeField] private GameObject youSurvived;
    [SerializeField] private GameObject timePlayed;
    [SerializeField] private GameObject uiElements;
    [FormerlySerializedAs("postProccesing")]
    [SerializeField] private Volume postProcessing;
    [SerializeField] private TMP_Text _timePlayedText;
    [SerializeField] private AttributesManager attributesManager;
    [SerializeField] private AudioManager audioManager;
    [SerializeField] private Button optionsButton;
    
    private int healthValue;
    private bool playerDied;
    private bool playerSurvived;
    private bool hudHidden;
    private Canvas[] hudCanvases;
    private Vignette cachedVignette;

    void Start()
    {
        Time.timeScale = 1;
        healthValue = playerObject.GetComponent<AttributesManager>().health;
        _healthText.SetText("{0}", attributesManager.health);

        if (uiElements)
            hudCanvases = uiElements.GetComponentsInChildren<Canvas>(true);

        FpsCounterHUD.SetHudHidden(false);

        if (postProcessing && postProcessing.profile)
            postProcessing.profile.TryGet(out cachedVignette);

        UpdateVignette();
    }

    private void OnDestroy()
    {
        FpsCounterHUD.SetHudHidden(false);
    }

    public void Health_Update(int health)
    {
        _healthText.SetText("{0}", health);
        healthValue = health;
        UpdateVignette();
    }

    private void UpdateVignette()
    {
        if (!cachedVignette) return;

        cachedVignette.active = SettingsManager.Current.vignette;
        if (!cachedVignette.active) return;

        if (healthValue <= 30)
        {
            cachedVignette.color.value = Color.red;
            cachedVignette.intensity.value = Mathf.Lerp(0.6f, 0.1f, Mathf.InverseLerp(0, 30, healthValue));
        }
        else
        {
            cachedVignette.color.value = Color.black;
            cachedVignette.intensity.value = 0.3f;
        }
    }

    void Update()
    {
        if (GameInput.ToggleHudPressed && !playerDied && !playerSurvived && !background.activeInHierarchy)
            SetHudHidden(!hudHidden);

        if (GameInput.PausePressed && !playerDied && !playerSurvived)
        {
            if (background.activeInHierarchy)
                Resume();
            else
                Pause();
        }

        if (healthValue <= 0 && !playerDied)
        {
            playerDied = true;
            _healthText.text = "0";
            DeathMenu();
        }
    }

    private void SetHudHidden(bool hidden)
    {
        hudHidden = hidden;

        if (uiElements)
        {
            if (hudCanvases == null || hudCanvases.Length == 0)
                hudCanvases = uiElements.GetComponentsInChildren<Canvas>(true);

            for (int i = 0; i < hudCanvases.Length; i++)
            {
                if (hudCanvases[i])
                    hudCanvases[i].enabled = !hudHidden;
            }
        }

        FpsCounterHUD.SetHudHidden(hudHidden);
    }

    private void DeathMenu()
    {
        Time.timeScale = 0;

        uiElements.SetActive(false);
        optionsMenu.SetActive(false);
        background.SetActive(true);
        pauseMenu.SetActive(true);
        youDiedText.SetActive(true);
        respawnButton.SetActive(true);

        audioManager.StopMusic();
        audioManager.PlayDeathMusic();

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void Pause()
    {
        Time.timeScale = 0;
        uiElements.SetActive(false);
        optionsMenu.SetActive(false);
        background.SetActive(true);
        pauseMenu.SetActive(true);

        // This button forgets it's state so after you close options menu, 
        // and repopen menu, the button has colour like it's pressed. I have no clue
        // why it is the only button which does that.

        if (EventSystem.current && optionsButton && EventSystem.current.currentSelectedGameObject == optionsButton.gameObject)
            EventSystem.current.SetSelectedGameObject(null);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public void MainMenu()
    {
        Time.timeScale = 1;
        SceneLoader.LoadScene("Main Menu");
    }

    public void Respawn()
    {
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
        Time.timeScale = 1;
        SceneLoader.LoadScene("Arena");
    }

    public void WinScreen(string time)
    {
        Time.timeScale = 0;

        uiElements.SetActive(false);
        optionsMenu.SetActive(false);
        background.SetActive(true);
        pauseMenu.SetActive(true);
        youSurvived.SetActive(true);
        timePlayed.SetActive(true);

        playerSurvived = true;
        _timePlayedText.text = time;
        audioManager.StopMusic();
        audioManager.PlayWinMusic();

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void Resume()
    {
        Time.timeScale = 1;
        uiElements.SetActive(true);
        SetHudHidden(hudHidden);
        optionsMenu.SetActive(false);
        background.SetActive(false);
        pauseMenu.SetActive(false);

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    public void QuitGame()
    {
        SettingsManager.Save();
        Application.Quit();
    }
}
