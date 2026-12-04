using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using Image = UnityEngine.UI.Image;

public class WeaponManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform weaponHolder;
    [SerializeField] private Transform playerCameraPos;
    [SerializeField] private Transform swayHolder;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Camera overlayCamera;
    [SerializeField] private Image crosshairImage;
    [SerializeField] private Recoil recoilScript;
    [SerializeField] private PlayerMovement pm;
    [FormerlySerializedAs("backround")]
    [SerializeField] private GameObject background;
    [SerializeField] private GameObject interactionUI;
    [SerializeField] private GameObject informableUI;
    public Weapon heldWeapon;

    [Header("Sway")]
    [SerializeField] private float swaySize;
    [SerializeField] private float swayRotationSize;
    [SerializeField] private float swayMovementRotationSize;
    [SerializeField] private float swaySmooth;

    [Header("ViewBobbing")]
    [SerializeField] private float bobEffectIntensity;
    private float sinTime;
    private float currentBobY;

    [Header("Fov")]
    public float scopedFov;
    public float fovSmooth;

    public TMP_Text ammoText;
    public static bool IsScoping { get; private set; }

    private const float MaxSwayOffset = 0.08f;
    private const float MaxSwayAngle = 6f;

    private bool justStartedMoving;
    private float horizontalInput;
    private float verticalInput;
    private Vector3 swayPosOffset;
    private float swayRotZ;
    private float currentMoveTiltX;

    private void OnDisable()
    {
        IsScoping = false;
    }

    private void Update()
    {
        if (Time.timeScale == 0f || !heldWeapon) return;

        horizontalInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");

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

        bool showCrosshair = !heldWeapon.scoping
            && (!interactionUI || !interactionUI.activeSelf)
            && (!informableUI || !informableUI.activeSelf);

        if (crosshairImage && crosshairImage.gameObject.activeSelf != showCrosshair)
            crosshairImage.gameObject.SetActive(showCrosshair);

        float fovDamp = 1f - Mathf.Exp(-fovSmooth * dt);
        if (heldWeapon.scoping)
        {
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, scopedFov, fovDamp);
            overlayCamera.fieldOfView = Mathf.Lerp(overlayCamera.fieldOfView, scopedFov, fovDamp);
        }
        else
        {
            overlayCamera.fieldOfView = Mathf.Lerp(overlayCamera.fieldOfView, playerCamera.fieldOfView, fovDamp);
        }
    }

    private void ViewBobbing(float dt)
    {
        bool canBob = !heldWeapon.scoping && pm.isGrounded && !pm.sliding;
        bool isMoving = (horizontalInput * horizontalInput + verticalInput * verticalInput) > 0f;

        float targetBobY = 0f;
        if (canBob && isMoving)
        {
            if (!justStartedMoving)
            {
                sinTime = 0f;
                justStartedMoving = true;
            }

            // Direct bounded bob amplitude (never accumulated per frame -> identical at 60 FPS and 500 FPS)
            sinTime += dt * (pm.moveSpeed * 0.5f);
            targetBobY = -Mathf.Abs(bobEffectIntensity * 1.5f * Mathf.Sin(sinTime));
        }
        else
        {
            justStartedMoving = false;
        }

        float bobDamp = 1f - Mathf.Exp(-12f * dt);
        currentBobY = Mathf.Lerp(currentBobY, targetBobY, bobDamp);
    }

    private void SwayHolderUpdate(float dt)
    {
        // Input.GetAxisRaw is already a per-frame mouse delta, so sway impulse is framerate-independent
        float mouseX = -Input.GetAxisRaw("Mouse X");
        float mouseY = -Input.GetAxisRaw("Mouse Y");

        swayPosOffset.x = Mathf.Clamp(swayPosOffset.x + mouseX * swaySize, -MaxSwayOffset, MaxSwayOffset);
        swayPosOffset.y = Mathf.Clamp(swayPosOffset.y + mouseY * swaySize, -MaxSwayOffset, MaxSwayOffset);
        swayRotZ = Mathf.Clamp(swayRotZ + mouseX * swayRotationSize, -MaxSwayAngle, MaxSwayAngle);

        float targetTiltX = !heldWeapon.scoping ? horizontalInput * swayMovementRotationSize * 12f : 0f;
        float tiltDamp = 1f - Mathf.Exp(-6f * dt);
        currentMoveTiltX = Mathf.Lerp(currentMoveTiltX, targetTiltX, tiltDamp);
    }

    private void ApplyAllTransforms(float dt)
    {
        // Exact exponential damping: mathematically identical regardless of framerate
        float swayDamp = 1f - Mathf.Exp(-swaySmooth * dt);
        swayPosOffset = Vector3.Lerp(swayPosOffset, Vector3.zero, swayDamp);
        swayRotZ = Mathf.Lerp(swayRotZ, 0f, swayDamp);

        Vector3 combinedPos = new(swayPosOffset.x, swayPosOffset.y + currentBobY, swayPosOffset.z);
        swayHolder.SetLocalPositionAndRotation(combinedPos, Quaternion.Euler(0f, 0f, swayRotZ));

        heldWeapon.transform.localRotation = Quaternion.Euler(currentMoveTiltX, 0f, 0f);
    }
}
