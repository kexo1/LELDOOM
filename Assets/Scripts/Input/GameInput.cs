using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Thin runtime accessor over Assets/Resources/InputSystem_Actions.inputactions.
/// Edit bindings visually in Unity's Input Actions Editor (Assets/Resources/InputSystem_Actions.inputactions).
/// </summary>
[NoAutoStaticsCleanup]
public static class GameInput
{
    private const float LegacyMouseAxisScale = 0.1f; // Matches legacy Mouse X/Y sensitivity (0.1)

    private static InputActionAsset asset;
    private static InputActionMap playerMap;
    private static InputAction moveAction;
    private static InputAction lookAction;
    private static InputAction fireAction;
    private static InputAction scopeAction;
    private static InputAction reloadAction;
    private static InputAction jumpAction;
    private static InputAction slideAction;
    private static InputAction interactAction;
    private static InputAction pauseAction;
    private static InputAction scrollAction;
    private static InputAction[] weaponSlotActions;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState() => Dispose();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        EnsureLoaded();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.quitting -= Dispose;
        Application.quitting += Dispose;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitAfterSceneLoad() => EnsureUIInputModule();

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureUIInputModule();

    private static void EnsureLoaded()
    {
        if (playerMap != null)
            return;

        asset = Resources.Load<InputActionAsset>("InputSystem_Actions");
        if (!asset)
        {
            Debug.LogError("[GameInput] Missing Assets/Resources/InputSystem_Actions.inputactions!");
            return;
        }

        playerMap = asset.FindActionMap("Player", true);
        moveAction = playerMap.FindAction("Move", true);
        lookAction = playerMap.FindAction("Look", true);
        fireAction = playerMap.FindAction("Fire", true);
        scopeAction = playerMap.FindAction("Scope", true);
        reloadAction = playerMap.FindAction("Reload", true);
        jumpAction = playerMap.FindAction("Jump", true);
        slideAction = playerMap.FindAction("Slide", true);
        interactAction = playerMap.FindAction("Interact", true);
        pauseAction = playerMap.FindAction("Pause", true);
        scrollAction = playerMap.FindAction("WeaponScroll", true);

        weaponSlotActions = new InputAction[9];
        for (int i = 0; i < 9; i++)
            weaponSlotActions[i] = playerMap.FindAction($"Weapon{i + 1}");

        playerMap.Enable();
    }

    private static void Dispose()
    {
        playerMap?.Disable();
        playerMap = null;
        asset = null;
    }

    private static void EnsureUIInputModule()
    {
        EventSystem es = EventSystem.current ? EventSystem.current : Object.FindAnyObjectByType<EventSystem>();
        if (!es)
            return;

        if (es.TryGetComponent<StandaloneInputModule>(out var legacy))
            Object.Destroy(legacy);

        if (!es.TryGetComponent<InputSystemUIInputModule>(out var uiModule))
            uiModule = es.gameObject.AddComponent<InputSystemUIInputModule>();

        if (!uiModule.actionsAsset || !uiModule.leftClick || !uiModule.point)
        {
            uiModule.AssignDefaultActions();
            if (uiModule.actionsAsset != null)
                uiModule.actionsAsset.Enable();
            // Cycle enabled state so InputSystemUIInputModule hooks action callbacks cleanly
            uiModule.enabled = false;
            uiModule.enabled = true;
        }
    }

    public static Vector2 Move
    {
        get
        {
            EnsureLoaded();
            return moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
        }
    }
    public static Vector2 LookDelta
    {
        get
        {
            EnsureLoaded();
            return lookAction != null ? lookAction.ReadValue<Vector2>() * LegacyMouseAxisScale : Vector2.zero;
        }
    }
    public static bool FirePressed
    {
        get
        {
            EnsureLoaded();
            return fireAction != null && fireAction.WasPressedThisFrame();
        }
    }
    public static bool FireHeld
    {
        get
        {
            EnsureLoaded();
            return fireAction != null && fireAction.IsPressed();
        }
    }
    public static bool ScopeHeld
    {
        get
        {
            EnsureLoaded();
            return scopeAction != null && scopeAction.IsPressed();
        }
    }
    public static bool ReloadReleased
    {
        get
        {
            EnsureLoaded();
            return reloadAction != null && reloadAction.WasReleasedThisFrame();
        }
    }
    public static bool JumpPressed
    {
        get
        {
            EnsureLoaded();
            return jumpAction != null && jumpAction.WasPressedThisFrame();
        }
    }
    public static bool SlidePressed
    {
        get
        {
            EnsureLoaded();
            return slideAction != null && slideAction.WasPressedThisFrame();
        }
    }
    public static bool SlideReleased
    {
        get
        {
            EnsureLoaded();
            return slideAction != null && slideAction.WasReleasedThisFrame();
        }
    }
    public static bool InteractPressed
    {
        get
        {
            EnsureLoaded();
            return interactAction != null && interactAction.WasPressedThisFrame();
        }
    }
    public static bool PausePressed
    {
        get
        {
            EnsureLoaded();
            return pauseAction != null && pauseAction.WasPressedThisFrame();
        }
    }
    public static bool ToggleConsolePressed => Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame;
    public static bool ToggleHudPressed => Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame;
    public static float WeaponScroll
    {
        get
        {
            EnsureLoaded();
            return scrollAction != null ? scrollAction.ReadValue<float>() : 0f;
        }
    }
    public static Vector2 PointerPosition => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;

    public static bool WasWeaponSlotPressed(int index)
    {
        EnsureLoaded();
        if (weaponSlotActions == null || index < 0 || index >= weaponSlotActions.Length)
            return false;
        InputAction action = weaponSlotActions[index];
        return action != null && action.WasPressedThisFrame();
    }
}
