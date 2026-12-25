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

    [SerializeField]
    private GameObject pauseMenu;

    [FormerlySerializedAs("backround")]
    [SerializeField]
    private GameObject background;

    [SerializeField]
    private GameObject optionsMenu;

    [SerializeField]
    private GameObject youDiedText;

    [SerializeField]
    private GameObject respawnButton;

    [SerializeField]
    private GameObject playerObject;

    [SerializeField]
    private GameObject youSurvived;

    [SerializeField]
    private GameObject timePlayed;

    [SerializeField]
    private GameObject uiElements;

    [FormerlySerializedAs("postProccesing")]
    [SerializeField]
    private Volume postProcessing;

    [SerializeField]
    private TMP_Text _timePlayedText;

    [SerializeField]
    private AttributesManager attributesManager;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private Button optionsButton;

    private int healthValue;
    private bool playerDied;
    private bool playerSurvived;
    private bool hudHidden;
    private Canvas[] hudCanvases;
    private Vignette cachedVignette;
    private Image damageFlashImage;
    private float hurtFlashAlpha;

    private const float HurtFlashFadeSpeed = 1.15f;

    void Start()
    {
        Time.timeScale = 1;
        healthValue = playerObject.GetComponent<AttributesManager>().health;
        _healthText.SetText("{0}", attributesManager.health);

        if (uiElements)
            hudCanvases = uiElements.GetComponentsInChildren<Canvas>(true);

        EnsureDamageFlashOverlay();
        FpsCounterHUD.SetHudHidden(false);

        if (postProcessing && postProcessing.profile)
            postProcessing.profile.TryGet(out cachedVignette);

        UpdateVignette();
    }

    private void EnsureDamageFlashOverlay()
    {
        if (damageFlashImage)
            return;

        Transform canvasRoot = uiElements ? uiElements.transform.parent : transform.parent;
        if (!canvasRoot)
            return;

        var overlayObj = new GameObject(
            "DamageFlashOverlay",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image)
        );
        overlayObj.transform.SetParent(canvasRoot, false);
        overlayObj.transform.SetSiblingIndex(0);

        RectTransform rt = overlayObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        damageFlashImage = overlayObj.GetComponent<Image>();
        damageFlashImage.color = new Color(0.75f, 0.03f, 0.03f, 0f);
        damageFlashImage.raycastTarget = false;
        damageFlashImage.enabled = false;
    }

    private void OnDestroy()
    {
        FpsCounterHUD.SetHudHidden(false);
    }

    public void Health_Update(int health)
    {
        int damageTaken = healthValue - health;
        _healthText.SetText("{0}", health);
        healthValue = health;

        if (damageTaken > 0 && health > 0)
            TriggerHurtFlash(damageTaken);

        UpdateVignette();
    }

    private void TriggerHurtFlash(int damageTaken)
    {
        EnsureDamageFlashOverlay();
        float targetAlpha = Mathf.Clamp(0.20f + damageTaken * 0.008f, 0.24f, 0.44f);
        hurtFlashAlpha = Mathf.Max(hurtFlashAlpha, targetAlpha);

        if (damageFlashImage)
        {
            damageFlashImage.color = new Color(0.75f, 0.03f, 0.03f, hurtFlashAlpha);
            damageFlashImage.enabled = true;
        }
    }

    private void UpdateHurtFlash(float dt)
    {
        if (hurtFlashAlpha <= 0f)
            return;

        hurtFlashAlpha = Mathf.MoveTowards(hurtFlashAlpha, 0f, dt * HurtFlashFadeSpeed);

        if (damageFlashImage)
        {
            if (hurtFlashAlpha > 0.001f)
            {
                damageFlashImage.color = new Color(0.75f, 0.03f, 0.03f, hurtFlashAlpha);
                damageFlashImage.enabled = true;
            }
            else
            {
                hurtFlashAlpha = 0f;
                damageFlashImage.enabled = false;
            }
        }

        UpdateVignette();
    }

    private void ClearHurtFlash()
    {
        hurtFlashAlpha = 0f;
        if (damageFlashImage)
            damageFlashImage.enabled = false;
    }

    private void UpdateVignette()
    {
        if (!cachedVignette)
            return;

        cachedVignette.active = SettingsManager.Current.vignette;
        if (!cachedVignette.active)
            return;

        Color baseColor;
        float baseIntensity;
        if (healthValue <= 30)
        {
            baseColor = Color.red;
            baseIntensity = Mathf.Lerp(0.6f, 0.1f, Mathf.InverseLerp(0, 30, healthValue));
        }
        else
        {
            baseColor = Color.black;
            baseIntensity = 0.3f;
        }

        if (hurtFlashAlpha > 0.001f)
        {
            float t = Mathf.Clamp01(hurtFlashAlpha / 0.35f);
            cachedVignette.color.value = Color.Lerp(baseColor, Color.red, t);
            cachedVignette.intensity.value = Mathf.Max(baseIntensity, Mathf.Lerp(baseIntensity, 0.52f, t));
        }
        else
        {
            cachedVignette.color.value = baseColor;
            cachedVignette.intensity.value = baseIntensity;
        }
    }

    public bool IsHudHidden => hudHidden;
    public bool IsMenuBlocking => playerDied || playerSurvived || (background && background.activeInHierarchy);

    void Update()
    {
        if (Time.timeScale > 0f)
            UpdateHurtFlash(Time.deltaTime);

        if (!DevConsole.SuppressMenuInput)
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
        }

        if (healthValue <= 0 && !playerDied)
        {
            playerDied = true;
            DevConsole.CloseIfOpen();
            _healthText.text = "0";
            DeathMenu();
        }
    }

    public void SetHudHidden(bool hidden)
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
        ClearHurtFlash();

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
        ClearHurtFlash();
        uiElements.SetActive(false);
        optionsMenu.SetActive(false);
        background.SetActive(true);
        pauseMenu.SetActive(true);

        // This button forgets it's state so after you close options menu,
        // and repopen menu, the button has colour like it's pressed. I have no clue
        // why it is the only button which does that.

        if (
            EventSystem.current
            && optionsButton
            && EventSystem.current.currentSelectedGameObject == optionsButton.gameObject
        )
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
        ClearHurtFlash();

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
