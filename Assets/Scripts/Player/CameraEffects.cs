using UnityEngine;

public class CameraEffects : MonoBehaviour
{   
    [Header("References")]
    [SerializeField] private Transform orientation;
    [SerializeField] private Transform cameraHolder;
    [SerializeField] private Rigidbody rigidBody;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private ParticleSystem speedEffect;

    [Header("Fov Settings")]
    [SerializeField] private float fovMultiplier;

    [Header("Camera Settings")]
    [SerializeField] private float cameraRotationSize;
    [SerializeField] private float cameraHeightTarget;

    [Header("Speed Effect")]
    [SerializeField] private float EmissionMultiplier;
    [SerializeField] private float EmissionBase;
    private float horizontalInput;
    private static float cachedFovBase = 90f;
    private static bool hasCachedFov = false;

    public static void SetCachedFov(float value)
    {
        cachedFovBase = value;
        hasCachedFov = true;
    }

    private void Start()
    {
        if (!hasCachedFov)
        {
            cachedFovBase = PlayerPrefs.GetInt("fovValue", 90);
            hasCachedFov = true;
        }
    }

    private void Update()
    {   
        if (Time.timeScale == 0f) return;

        horizontalInput = Input.GetAxisRaw("Horizontal");

        SpeedEffect();
        CameraRotation();
        FixCameraClipping();
    }

    private void SpeedEffect()
    {
        float rbSpeed = rigidBody.linearVelocity.magnitude;
        speedEffect.transform.SetPositionAndRotation(playerCamera.transform.position + playerCamera.transform.forward * 1.3f, playerCamera.transform.rotation);
        var emission = speedEffect.emission;
        
        if (rbSpeed > 16f)
        {
            float currentRate = emission.rateOverTime.constant;
            emission.rateOverTime = Mathf.Lerp(currentRate, EmissionBase + Mathf.Sqrt(rbSpeed - 16f) * EmissionMultiplier, 10f * Time.deltaTime);
            if (!WeaponManager.IsScoping)
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, cachedFovBase + Mathf.Sqrt(rbSpeed - 16f) * fovMultiplier, 10f * Time.deltaTime);
        }
        else
        {
            emission.rateOverTime = 0f;
            if (!WeaponManager.IsScoping)
                playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, cachedFovBase, 10f * Time.deltaTime);
        }
    }   

    private void CameraRotation()
    {
        playerCamera.transform.localRotation = Quaternion.Slerp(playerCamera.transform.localRotation, Quaternion.identity, 5f * Time.deltaTime);
        playerCamera.transform.localRotation *= Quaternion.Euler(new Vector3(0 , 0, -1 * horizontalInput * cameraRotationSize * Time.deltaTime * 60f));
    }

    private void FixCameraClipping()
    {
        cameraHolder.localPosition = Vector3.Lerp(cameraHolder.localPosition, new Vector3(0, cameraHeightTarget, 0), Time.deltaTime * 4);

        if (rigidBody.linearVelocity.y < -0.1f)
            cameraHeightTarget = 0.6f;
        else
            cameraHeightTarget = 0.3f;

    }
}
