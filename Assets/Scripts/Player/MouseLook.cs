using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[NoAutoStaticsCleanup]
public class MouseLook : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private Transform orientation;

    private float xRotation;
    private float yRotation;
    private static float cachedSensitivity = 500f;
    private static bool hasCachedSensitivity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        cachedSensitivity = 500f;
        hasCachedSensitivity = false;
    }

    private const float MouseSensitivityScale = 0.004f;

    public static void SetCachedSensitivity(float value)
    {
        cachedSensitivity = value;
        hasCachedSensitivity = true;
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (!hasCachedSensitivity)
        {
            cachedSensitivity = SettingsManager.Current.sensitivity;
            hasCachedSensitivity = true;
        }
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        // GameInput.LookDelta is already scaled 1:1 with legacy Mouse X/Y sensitivity
        Vector2 look = GameInput.LookDelta;
        float deltaYaw = look.x * cachedSensitivity * MouseSensitivityScale;
        float deltaPitch = -look.y * cachedSensitivity * MouseSensitivityScale;

        // Let Recoil absorb counter-steering 1:1 so pulling down/sideways controls spray without double-pulling
        if (Recoil.ActiveInstance)
            Recoil.ActiveInstance.CompensateWithMouseDelta(ref deltaYaw, ref deltaPitch);

        yRotation += deltaYaw;
        xRotation = Mathf.Clamp(xRotation + deltaPitch, -85f, 85f);

        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0f);
        orientation.rotation = Quaternion.Euler(0f, yRotation, 0f);
    }
}
