using UnityEngine;

public class Recoil : MonoBehaviour
{
    public Weapon heldWeapon;

    private Vector3 currentRotation;
    private Vector3 targetRotation;
    private float recoveryDelayTimer;

    private const float MaxPitchUp = -45f;
    private const float MaxPitchDown = 15f;
    private const float MaxYaw = 25f;
    private const float MaxRoll = 12f;
    private const float RecoveryDelayAfterShot = 0.08f;

    public static Recoil ActiveInstance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveInstance = null;
    }

    private void OnEnable()
    {
        ActiveInstance = this;
    }

    private void OnDisable()
    {
        if (ActiveInstance == this)
            ActiveInstance = null;
    }

    private void Update()
    {
        if (!heldWeapon || Time.timeScale == 0f) return;

        float dt = Time.deltaTime;

        if (recoveryDelayTimer > 0f)
        {
            recoveryDelayTimer -= dt;
        }
        else
        {
            float returnDamp = 1f - Mathf.Exp(-heldWeapon.returnSpeed * dt);
            targetRotation = Vector3.Lerp(targetRotation, Vector3.zero, returnDamp);
        }

        // Use component-wise Vector3.Lerp for Euler angles (Vector3.Slerp treats them as 3D direction vectors and breaks across sign flips)
        float snapDamp = 1f - Mathf.Exp(-heldWeapon.snapiness * dt);
        currentRotation = Vector3.Lerp(currentRotation, targetRotation, snapDamp);
        transform.localRotation = Quaternion.Euler(currentRotation);
    }

    /// <summary>
    /// Absorbs counter-steering mouse input into the active recoil offset and reduces the passed
    /// mouse deltas by the absorbed amount so total aim rotation stays exact 1:1 with mouse movement.
    /// </summary>
    public void CompensateWithMouseDelta(ref float deltaYaw, ref float deltaPitch)
    {
        // Pulling mouse down (deltaPitch > 0) counteracts upward recoil (targetRotation.x < 0)
        if (deltaPitch > 0f && targetRotation.x < 0f)
        {
            float absorbed = Mathf.Min(deltaPitch, -targetRotation.x);
            targetRotation.x += absorbed;
            currentRotation.x = Mathf.Min(currentRotation.x + absorbed, 0f);
            deltaPitch -= absorbed;
        }
        else if (deltaPitch < 0f && targetRotation.x > 0f)
        {
            float absorbed = Mathf.Min(-deltaPitch, targetRotation.x);
            targetRotation.x -= absorbed;
            currentRotation.x = Mathf.Max(currentRotation.x - absorbed, 0f);
            deltaPitch += absorbed;
        }

        // Pulling mouse opposite horizontal recoil counteracts yaw kick
        if (deltaYaw > 0f && targetRotation.y < 0f)
        {
            float absorbed = Mathf.Min(deltaYaw, -targetRotation.y);
            targetRotation.y += absorbed;
            currentRotation.y = Mathf.Min(currentRotation.y + absorbed, 0f);
            deltaYaw -= absorbed;
        }
        else if (deltaYaw < 0f && targetRotation.y > 0f)
        {
            float absorbed = Mathf.Min(-deltaYaw, targetRotation.y);
            targetRotation.y -= absorbed;
            currentRotation.y = Mathf.Max(currentRotation.y - absorbed, 0f);
            deltaYaw += absorbed;
        }
    }

    public void RecoilFire()
    {
        if (!heldWeapon) return;

        Vector3 kick = heldWeapon.scoping
            ? new Vector3(
                heldWeapon.aimRecoilX,
                Random.Range(-heldWeapon.aimRecoilY, heldWeapon.aimRecoilY),
                Random.Range(-heldWeapon.aimRecoilZ, heldWeapon.aimRecoilZ))
            : new Vector3(
                heldWeapon.recoilX,
                Random.Range(-heldWeapon.recoilY, heldWeapon.recoilY),
                Random.Range(-heldWeapon.recoilZ, heldWeapon.recoilZ));

        targetRotation += kick;
        targetRotation.x = Mathf.Clamp(targetRotation.x, MaxPitchUp, MaxPitchDown);
        targetRotation.y = Mathf.Clamp(targetRotation.y, -MaxYaw, MaxYaw);
        targetRotation.z = Mathf.Clamp(targetRotation.z, -MaxRoll, MaxRoll);

        recoveryDelayTimer = RecoveryDelayAfterShot;
    }
}
