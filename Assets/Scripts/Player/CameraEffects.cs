using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[NoAutoStaticsCleanup]
public class CameraEffects : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private Transform cameraHolder;

    [SerializeField]
    private Rigidbody rigidBody;

    [SerializeField]
    private Camera playerCamera;

    [SerializeField]
    private ParticleSystem speedEffect;

    [Header("Fov Settings")]
    [SerializeField]
    private float fovMultiplier;

    [Header("Camera Settings")]
    [SerializeField]
    private float cameraRotationSize;

    [SerializeField]
    private float cameraHeightTarget;

    [Header("Speed Effect")]
    [SerializeField]
    private float EmissionMultiplier;

    [SerializeField]
    private float EmissionBase;

    private PlayerMovement playerMovement;
    private float horizontalInput;
    private float currentRollZ;
    private static float cachedFovBase = 90f;
    private static bool hasCachedFov;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        cachedFovBase = 90f;
        hasCachedFov = false;
    }

    public static void SetCachedFov(float value)
    {
        cachedFovBase = value;
        hasCachedFov = true;
    }

    private void Start()
    {
        playerMovement = SceneCache.PlayerMovement;
        if (playerCamera && playerCamera.nearClipPlane > 0.05f)
            playerCamera.nearClipPlane = 0.05f;

        if (!hasCachedFov)
        {
            cachedFovBase = SettingsManager.Current.fov;
            hasCachedFov = true;
        }
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        float dt = Time.deltaTime;
        horizontalInput = GameInput.Move.x;

        UpdateSpeedEffect(dt);
        UpdateCameraTilt(dt);
        UpdateCameraHeight(dt);
    }

    private void UpdateSpeedEffect(float dt)
    {
        float rbSpeed = rigidBody.linearVelocity.magnitude;
        speedEffect.transform.SetPositionAndRotation(
            playerCamera.transform.position + playerCamera.transform.forward * 1.3f,
            playerCamera.transform.rotation
        );

        var emission = speedEffect.emission;
        float damp = 1f - Mathf.Exp(-10f * dt);

        if (rbSpeed > 16f)
        {
            float speedDelta = Mathf.Sqrt(rbSpeed - 16f);
            float currentRate = emission.rateOverTime.constant;
            emission.rateOverTime = Mathf.Lerp(currentRate, EmissionBase + speedDelta * EmissionMultiplier, damp);

            if (!WeaponManager.IsScoping)
                playerCamera.fieldOfView = Mathf.Lerp(
                    playerCamera.fieldOfView,
                    cachedFovBase + speedDelta * fovMultiplier,
                    damp
                );
        }
        else
        {
            emission.rateOverTime = 0f;
            if (!WeaponManager.IsScoping)
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, cachedFovBase, damp);
        }
    }

    private void UpdateCameraTilt(float dt)
    {
        // Noticeable, framerate-independent strafe roll when moving A or D
        float targetRollZ = -horizontalInput * cameraRotationSize * 26f;
        float damp = 1f - Mathf.Exp(-9f * dt);
        currentRollZ = Mathf.Lerp(currentRollZ, targetRollZ, damp);
        playerCamera.transform.localRotation = Quaternion.Euler(0f, 0f, currentRollZ);
    }

    private void UpdateCameraHeight(float dt)
    {
        // Let PlayerMovement control cameraHolder height while sliding or under a ceiling
        if (playerMovement && (playerMovement.sliding || playerMovement.underCeiling))
            return;

        cameraHeightTarget = rigidBody.linearVelocity.y < -0.1f ? 0.6f : 0.3f;
        float damp = 1f - Mathf.Exp(-4f * dt);
        cameraHolder.localPosition = Vector3.Lerp(
            cameraHolder.localPosition,
            new Vector3(0f, cameraHeightTarget, 0f),
            damp
        );
    }
}
