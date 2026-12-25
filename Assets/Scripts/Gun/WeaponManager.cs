using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Serialization;
using Image = UnityEngine.UI.Image;

[NoAutoStaticsCleanup]
public class WeaponManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private Transform swayHolder;

    [SerializeField]
    private Camera playerCamera;

    [SerializeField]
    private Camera overlayCamera;

    [SerializeField]
    private Image crosshairImage;

    [SerializeField]
    private PlayerMovement pm;

    [FormerlySerializedAs("backround")]
    [SerializeField]
    private GameObject background;

    [SerializeField]
    private GameObject interactionUI;

    [SerializeField]
    private GameObject informableUI;
    public Weapon heldWeapon;

    [Header("Sway")]
    [SerializeField]
    private float swaySize;

    [SerializeField]
    private float swayRotationSize;

    [SerializeField]
    private float swayMovementRotationSize;

    [SerializeField]
    private float swaySmooth;

    [Header("ViewBobbing")]
    [SerializeField]
    private float bobEffectIntensity;
    private float sinTime;
    private float currentBobX;
    private float currentBobY;

    [Header("Fov")]
    public float scopedFov;
    public float fovSmooth;

    [SerializeField]
    private float viewmodelMaxFov = 86f;

    public TMP_Text ammoText;
    public static bool IsScoping { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState() => IsScoping = false;

    private const float MaxSwayOffset = 0.25f;
    private const float MaxSwayAngle = 18f;

    private bool justStartedMoving;
    private float horizontalInput;
    private float verticalInput;

    // Two-stage spring-like sway (target -> smoothed current) for silky feel at any FPS
    private Vector3 targetSwayPos;
    private Vector3 currentSwayPos;
    private float targetSwayRotZ;
    private float currentSwayRotZ;
    private float currentMoveTiltX;

    private void OnEnable()
    {
        if (overlayCamera && playerCamera)
            overlayCamera.fieldOfView = Mathf.Min(playerCamera.fieldOfView, viewmodelMaxFov);
    }

    private void OnDisable()
    {
        IsScoping = false;
    }

    private void Update()
    {
        if (Time.timeScale == 0f || !heldWeapon)
            return;

        Vector2 move = GameInput.Move;
        horizontalInput = move.x;
        verticalInput = move.y;

        if (!background || !background.activeInHierarchy)
        {
            float dt = Time.deltaTime;
            ViewBobbing(dt);
            SwayHolderUpdate(dt);
            ApplyAllTransforms(dt);
            WeaponScoping(dt);
        }
    }

    private void WeaponScoping(float dt)
    {
        IsScoping = heldWeapon.scoping;

        bool showCrosshair =
            !heldWeapon.scoping
            && (!interactionUI || !interactionUI.activeSelf)
            && (!informableUI || !informableUI.activeSelf);

        if (crosshairImage && crosshairImage.gameObject.activeSelf != showCrosshair)
            crosshairImage.gameObject.SetActive(showCrosshair);

        float fovDamp = 1f - Mathf.Exp(-fovSmooth * dt);
        if (heldWeapon.scoping)
        {
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, scopedFov, fovDamp);
            overlayCamera.fieldOfView = Mathf.Lerp(
                overlayCamera.fieldOfView,
                Mathf.Min(scopedFov, viewmodelMaxFov),
                fovDamp
            );
        }
        else
        {
            float targetViewmodelFov = Mathf.Min(playerCamera.fieldOfView, viewmodelMaxFov);
            overlayCamera.fieldOfView = Mathf.Lerp(overlayCamera.fieldOfView, targetViewmodelFov, fovDamp);
        }
    }

    private void ViewBobbing(float dt)
    {
        bool canBob = !heldWeapon.scoping && pm.isGrounded && !pm.sliding;
        bool isMoving = (horizontalInput * horizontalInput + verticalInput * verticalInput) > 0f;

        float targetBobX = 0f;
        float targetBobY = 0f;
        if (canBob && isMoving)
        {
            if (!justStartedMoving)
            {
                sinTime = 0f;
                justStartedMoving = true;
            }

            // Pronounced, framerate-independent figure-8 weapon bobbing (identical at 60 FPS and 500 FPS)
            sinTime += dt * (pm.moveSpeed * 0.6f);
            targetBobY = -Mathf.Abs(bobEffectIntensity * 6.0f * Mathf.Sin(sinTime));
            targetBobX = bobEffectIntensity * 2.4f * Mathf.Cos(sinTime);
        }
        else
        {
            justStartedMoving = false;
        }

        float bobDamp = 1f - Mathf.Exp(-12f * dt);
        currentBobX = Mathf.Lerp(currentBobX, targetBobX, bobDamp);
        currentBobY = Mathf.Lerp(currentBobY, targetBobY, bobDamp);
    }

    private void SwayHolderUpdate(float dt)
    {
        Vector2 look = GameInput.LookDelta;
        float mouseX = -look.x;
        float mouseY = -look.y;

        targetSwayPos.x = Mathf.Clamp(targetSwayPos.x + mouseX * swaySize, -MaxSwayOffset, MaxSwayOffset);
        targetSwayPos.y = Mathf.Clamp(targetSwayPos.y + mouseY * swaySize, -MaxSwayOffset, MaxSwayOffset);
        targetSwayRotZ = Mathf.Clamp(targetSwayRotZ + mouseX * swayRotationSize, -MaxSwayAngle, MaxSwayAngle);

        float targetTiltX = !heldWeapon.scoping ? horizontalInput * swayMovementRotationSize * 12f : 0f;
        float tiltDamp = 1f - Mathf.Exp(-6f * dt);
        currentMoveTiltX = Mathf.Lerp(currentMoveTiltX, targetTiltX, tiltDamp);
    }

    private void ApplyAllTransforms(float dt)
    {
        // Decay target sway smoothly back to center, and smoothly follow with current sway
        float returnDamp = 1f - Mathf.Exp(-swaySmooth * dt);
        float followDamp = 1f - Mathf.Exp(-(swaySmooth * 1.8f) * dt);

        targetSwayPos = Vector3.Lerp(targetSwayPos, Vector3.zero, returnDamp);
        targetSwayRotZ = Mathf.Lerp(targetSwayRotZ, 0f, returnDamp);

        currentSwayPos = Vector3.Lerp(currentSwayPos, targetSwayPos, followDamp);
        currentSwayRotZ = Mathf.Lerp(currentSwayRotZ, targetSwayRotZ, followDamp);

        Vector3 combinedPos = new(currentSwayPos.x + currentBobX, currentSwayPos.y + currentBobY, currentSwayPos.z);
        swayHolder.SetLocalPositionAndRotation(combinedPos, Quaternion.Euler(0f, 0f, currentSwayRotZ));

        heldWeapon.transform.localRotation = Quaternion.Euler(currentMoveTiltX, 0f, 0f);
    }
}
