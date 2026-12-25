using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

public class PlayerMovement : MonoBehaviour
{
    #region References
    [Header("References")]
    [SerializeField]
    private Transform orientation;

    [SerializeField]
    private Transform cameraHolder;

    [SerializeField]
    private CapsuleCollider capsuleCollider;
    public Rigidbody rigidBody;

    [SerializeField]
    private TMP_Text playerSpeed;

    [SerializeField]
    private AudioManager audioManager;

    [SerializeField]
    private AttributesManager playerHealth;

    [SerializeField]
    private PlayerScript playerScript;
    #endregion

    #region Movement Settings
    [Header("Movement")]
    public float walkSpeed = 12f;

    [SerializeField]
    private float maxSlideSlopeSpeed = 30f;

    [SerializeField]
    private float crouchSpeed = 3f;

    [SerializeField]
    private float playerPredictionTime = 1.5f;
    public float desiredMoveSpeed;
    public float speedChangeMultiplier = 1.5f;
    public float slopeIncreaseMultiplier = 2.5f;
    #endregion

    #region Jumping & Bunny-Hop Settings
    [Header("Jumping & Bunny-Hop")]
    public float jumpForce = 10f;

    [SerializeField]
    private float jumpPadMultiplier = 2.8f;

    [SerializeField]
    private float jumpCooldown = 0.25f;

    [SerializeField]
    private float airMultiplier = 0.7f;

    [SerializeField]
    private float groundTimer = 0.2f;

    [SerializeField]
    private float jumpBufferTime = 0.2f;

    [FormerlySerializedAs("jumpStrike")]
    [SerializeField]
    private int bunnyHopStacks;
    public int maxJumpStrikes = 4;

    private const float MinBunnyHopSpeedSqr = 11f * 11f;
    private const float BunnyHopBufferWindow = 0.2f;
    private const float BunnyHopGraceDuration = 0.8f;

    private float coyoteTimeCounter;
    private float jumpBufferCounter;
    private float bunnyHopGraceTimer;
    private float jumpCooldownTimer;
    #endregion

    #region Sliding Settings
    [Header("Sliding")]
    public float slideSpeed = 15f;
    public float slideForce = 200f;
    public float slideTimer;

    [SerializeField]
    private bool autoDetectCeiling = true;

    [SerializeField]
    private float crouchSmooth = 20f;

    [SerializeField]
    private float maxSlideTime = 0.75f;

    [SerializeField]
    private float slideCooldown = 0.15f;

    private const float MinSlideStartSpeedSqr = 10f * 10f;
    private const float MinSlideMaintainSpeedSqr = 2f * 2f;
    private const float MinDownhillSlopeAngle = 5f;
    private const float MinDownhillVelocityY = -0.6f;
    private const float MinDownhillAlignment = 0.25f;

    private Vector3 slideInputDirection;
    private float standingHeight;
    private float crouchHeight;
    private float heightTarget;
    private float cameraHeightTarget;
    private float slideCooldownTimer;
    private readonly int ceilingLayerMask = ~(1 << 3 | 1 << 9 | 1 << 10);
    #endregion

    #region Ground & Slope Settings
    [Header("Ground Check")]
    [SerializeField]
    private float groundDrag = 7f;

    [SerializeField]
    private float playerHeight = 2f;

    [SerializeField]
    private LayerMask whatIsGround;
    public bool isGrounded;

    [Header("Slope Handling")]
    [SerializeField]
    private float maxSlopeAngle = 40f;
    #endregion

    #region Runtime State & Enemy Data
    [Header("Debug")]
    public bool sliding;
    public bool underCeiling;
    public bool isFalling;
    public bool noclip;
    public MovementState state;
    public float moveSpeed = 12f;
    public Vector3 moveDirection;

    [Header("Enemy Data")]
    public bool playerPrediction;
    public Vector3 groundPosition;

    private float lastDirection;
    private float lastDirectionTimer;
    private float horizontalInput;
    private float verticalInput;

    // Cached ground & slope data (1 raycast per frame instead of 6+)
    private bool isOnSlope;
    private Vector3 slopeNormal = Vector3.up;
    private float slopeAngle;
    private bool exitingSlope;

    // Zero-GC smooth speed transition
    private float lastDesiredMoveSpeed;
    private bool isLerpingSpeed;
    private float speedLerpStart;
    private float speedLerpElapsed;
    private float speedLerpDuration;

    private int lastDisplayedSpeedTenths = -1;

    public enum MovementState
    {
        walking,
        air,
        underCeiling,
        sliding,
    }
    #endregion

    private void Start()
    {
        standingHeight = capsuleCollider.height;
        crouchHeight = standingHeight * 0.5f;
        heightTarget = standingHeight;
        if (cameraHolder)
            cameraHeightTarget = cameraHolder.localPosition.y;
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        float dt = Time.deltaTime;

        if (noclip)
        {
            UpdateNoclipMovement(dt);
            UpdateSpeedHUD();
            return;
        }

        UpdateCooldowns(dt);
        CheckGroundAndSlope(dt);
        ReadInput(dt);
        UpdateState(dt);
        UpdateSpeedLerp(dt);
        UpdateColliderAndCeiling(dt);
        ClampHorizontalVelocity();
        UpdateSpeedHUD();
    }

    private void FixedUpdate()
    {
        if (Time.timeScale == 0f || noclip)
            return;

        if (sliding)
            UpdateSlidePhysics(Time.fixedDeltaTime);

        MovePlayer();
    }

    public void SetNoclip(bool enabled)
    {
        noclip = enabled;
        sliding = false;
        underCeiling = false;

        if (capsuleCollider)
            capsuleCollider.enabled = !enabled;

        if (rigidBody)
        {
            rigidBody.linearVelocity = Vector3.zero;
            rigidBody.isKinematic = enabled;
            rigidBody.useGravity = !enabled;
        }
    }

    private void UpdateNoclipMovement(float dt)
    {
        Vector2 move = GameInput.Move;
        Transform camTr = cameraHolder ? cameraHolder : orientation;
        Vector3 forward = camTr ? camTr.forward : transform.forward;
        Vector3 right = orientation ? orientation.right : transform.right;

        float vertical = 0f;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.spaceKey.isPressed)
                vertical += 1f;
            if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed)
                vertical -= 1f;
        }

        Vector3 dir = forward * move.y + right * move.x + Vector3.up * vertical;
        if (dir.sqrMagnitude > 1f)
            dir.Normalize();

        float boost = (kb != null && kb.leftShiftKey.isPressed) ? 2.5f : 1.5f;
        transform.position += dir * (walkSpeed * boost * dt);
        groundPosition = transform.position;
    }

    #region Input & Timers
    private void UpdateCooldowns(float dt)
    {
        if (jumpCooldownTimer > 0f)
        {
            jumpCooldownTimer -= dt;
            if (jumpCooldownTimer <= 0f)
                exitingSlope = false;
        }

        if (slideCooldownTimer > 0f)
            slideCooldownTimer -= dt;
    }

    private void ReadInput(float dt)
    {
        Vector2 move = GameInput.Move;
        horizontalInput = move.x;
        verticalInput = move.y;

        UpdateJumpBufferAndBunnyHop(dt);
        TryExecuteJump();
        UpdateSlideInput();
        UpdateEnemyPrediction(dt);
    }

    private void UpdateJumpBufferAndBunnyHop(float dt)
    {
        bool canPressJump = jumpCooldownTimer <= 0f && !underCeiling;
        if (GameInput.JumpPressed && canPressJump)
        {
            jumpBufferCounter = jumpBufferTime;
            bunnyHopGraceTimer = BunnyHopGraceDuration;
            return;
        }

        if (jumpBufferCounter > 0f)
            jumpBufferCounter -= dt;

        if (bunnyHopGraceTimer > 0f)
        {
            bunnyHopGraceTimer -= dt;
            if (bunnyHopGraceTimer <= 0f)
                ResetBunnyHopChain();
        }
    }

    private void TryExecuteJump()
    {
        if (jumpBufferCounter <= 0f || coyoteTimeCounter <= 0f)
            return;

        if (sliding)
            StopSlide();

        UpdateBunnyHopChainOnJump();
        ExecuteJump();

        jumpBufferCounter = 0f;
        coyoteTimeCounter = 0f;
        jumpCooldownTimer = jumpCooldown;
    }

    private void UpdateBunnyHopChainOnJump()
    {
        // Reward timed jumps on flat ground while carrying momentum
        bool withinWindow = jumpBufferCounter < BunnyHopBufferWindow;
        bool carryingSpeed = rigidBody.linearVelocity.sqrMagnitude > MinBunnyHopSpeedSqr;

        if (withinWindow && !isOnSlope && carryingSpeed)
        {
            if (bunnyHopStacks < maxJumpStrikes)
                bunnyHopStacks++;
        }
        else
        {
            ResetBunnyHopChain();
        }
    }

    private void ResetBunnyHopChain()
    {
        bunnyHopStacks = 0;
    }

    private void ExecuteJump()
    {
        exitingSlope = true;
        Vector3 vel = rigidBody.linearVelocity;
        rigidBody.linearVelocity = new Vector3(vel.x, 0f, vel.z);
        rigidBody.AddForce(transform.up * jumpForce, ForceMode.Impulse);
    }

    private void UpdateSlideInput()
    {
        if (
            GameInput.SlidePressed
            && !sliding
            && slideCooldownTimer <= 0f
            && rigidBody.linearVelocity.sqrMagnitude > MinSlideStartSpeedSqr
        )
            StartSlide();

        if (GameInput.SlideReleased && sliding)
            StopSlide();

        // Stop sliding if player hits a wall or slows to a crawl
        if (sliding && rigidBody.linearVelocity.sqrMagnitude < MinSlideMaintainSpeedSqr)
            StopSlide();
    }

    private void UpdateEnemyPrediction(float dt)
    {
        lastDirectionTimer += dt;

        if (horizontalInput != lastDirection || GameInput.JumpPressed || (slideTimer > 0f && sliding))
        {
            lastDirection = horizontalInput;
            lastDirectionTimer = 0f;
        }

        playerPrediction = lastDirectionTimer > playerPredictionTime;
    }
    #endregion

    #region Ground & Slope Detection
    private void CheckGroundAndSlope(float dt)
    {
        float groundCheckDist = capsuleCollider.height * 0.5f + 0.4f;
        float slopeCheckDist = playerHeight * 0.5f + 0.3f;

        if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 500f, whatIsGround))
        {
            groundPosition = hit.point;
            isGrounded = hit.distance <= groundCheckDist;

            if (hit.distance <= slopeCheckDist)
            {
                slopeNormal = hit.normal;
                slopeAngle = Vector3.Angle(Vector3.up, slopeNormal);
                isOnSlope = slopeAngle > 0.5f && slopeAngle < maxSlopeAngle;
            }
            else
            {
                isOnSlope = false;
                slopeNormal = Vector3.up;
                slopeAngle = 0f;
            }
        }
        else
        {
            isGrounded = false;
            isOnSlope = false;
            slopeNormal = Vector3.up;
            slopeAngle = 0f;
        }

        if (isGrounded && jumpCooldownTimer <= 0f)
        {
            if (isFalling && audioManager && !audioManager.SFXSource.isPlaying && !sliding)
            {
                audioManager.PlaySFX(audioManager.landSound);
                isFalling = false;
            }

            rigidBody.linearDamping = groundDrag;
            coyoteTimeCounter = groundTimer;
        }
        else
        {
            isFalling = true;
            coyoteTimeCounter -= dt;
            rigidBody.linearDamping = 0f;
        }
    }

    public bool OnSlope() => isOnSlope;

    public Vector3 GetSlopeMoveDirection(Vector3 direction)
    {
        return Vector3.ProjectOnPlane(direction, slopeNormal).normalized;
    }

    private bool IsSlidingDownhill()
    {
        if (!isOnSlope || slopeAngle < MinDownhillSlopeAngle)
            return false;

        Vector3 vel = rigidBody.linearVelocity;
        if (vel.y >= MinDownhillVelocityY)
            return false;

        Vector3 downhillDir = Vector3.ProjectOnPlane(Vector3.down, slopeNormal).normalized;
        return Vector3.Dot(vel.normalized, downhillDir) > MinDownhillAlignment;
    }
    #endregion

    #region State & Speed Control
    private void UpdateState(float dt)
    {
        if (sliding)
        {
            state = MovementState.sliding;
            if (IsSlidingDownhill())
                desiredMoveSpeed = maxSlideSlopeSpeed;
            else if (slideTimer > 0f)
                desiredMoveSpeed = slideSpeed;
            else
                desiredMoveSpeed = 0f;
        }
        else if (underCeiling)
        {
            state = MovementState.underCeiling;
            desiredMoveSpeed = crouchSpeed;
            moveSpeed = crouchSpeed;
            isLerpingSpeed = false;
            ResetBunnyHopChain();
        }
        else if (isGrounded)
        {
            state = MovementState.walking;
            desiredMoveSpeed = walkSpeed + bunnyHopStacks;
        }
        else
        {
            state = MovementState.air;
            capsuleCollider.height = rigidBody.linearVelocity.y < -0.1f ? standingHeight : crouchHeight;
        }

        CheckMoveSpeedTransition();
    }

    private void CheckMoveSpeedTransition()
    {
        if (Mathf.Abs(desiredMoveSpeed - lastDesiredMoveSpeed) > 4f && moveSpeed != 0f)
        {
            speedLerpStart = moveSpeed;
            speedLerpDuration = Mathf.Abs(desiredMoveSpeed - moveSpeed);
            speedLerpElapsed = 0f;
            isLerpingSpeed = speedLerpDuration > 0.001f;
        }
        else if (!isLerpingSpeed)
        {
            moveSpeed = desiredMoveSpeed;
        }

        lastDesiredMoveSpeed = desiredMoveSpeed;
    }

    private void UpdateSpeedLerp(float dt)
    {
        if (!isLerpingSpeed)
            return;

        float rate = speedChangeMultiplier;
        if (isOnSlope)
        {
            float slopeFactor = 1f + (slopeAngle / 90f);
            rate *= slopeIncreaseMultiplier * slopeFactor;
        }
        else if (sliding)
        {
            rate *= 4f;
        }

        speedLerpElapsed += dt * rate;
        if (speedLerpElapsed >= speedLerpDuration)
        {
            moveSpeed = desiredMoveSpeed;
            isLerpingSpeed = false;
        }
        else
        {
            moveSpeed = Mathf.Lerp(speedLerpStart, desiredMoveSpeed, speedLerpElapsed / speedLerpDuration);
        }
    }

    private void MovePlayer()
    {
        moveDirection = orientation.forward * verticalInput + orientation.right * horizontalInput;
        Vector3 flatDir = moveDirection.sqrMagnitude > 0.0001f ? moveDirection.normalized : Vector3.zero;

        if (sliding)
        {
            if (IsSlidingDownhill())
            {
                Vector3 downhillDir = Vector3.ProjectOnPlane(Vector3.down, slopeNormal).normalized;
                Vector3 slideDir =
                    flatDir != Vector3.zero
                        ? (GetSlopeMoveDirection(flatDir) * 0.4f + downhillDir * 0.6f).normalized
                        : downhillDir;
                rigidBody.AddForce(slideDir * slideForce, ForceMode.Force);
            }
            else if (isGrounded && slideTimer > 0f)
            {
                Vector3 activeDir = flatDir != Vector3.zero ? flatDir : slideInputDirection;
                if (isOnSlope && !exitingSlope)
                    rigidBody.AddForce(GetSlopeMoveDirection(activeDir) * slideForce, ForceMode.Force);
                else
                    rigidBody.AddForce(activeDir * slideForce, ForceMode.Force);
            }
            // When slideTimer <= 0 and not moving downhill (e.g., strafing A/D across a slope), apply no force so drag stops the slide.
        }
        else if (isOnSlope && !exitingSlope)
        {
            rigidBody.AddForce(10f * moveSpeed * GetSlopeMoveDirection(moveDirection), ForceMode.Force);
            if (rigidBody.linearVelocity.y > 0f)
                rigidBody.AddForce(Vector3.down * 80f, ForceMode.Force);
        }
        else if (isGrounded)
        {
            rigidBody.AddForce(10f * moveSpeed * flatDir, ForceMode.Force);
        }
        else
        {
            rigidBody.AddForce(10f * airMultiplier * moveSpeed * flatDir, ForceMode.Force);
        }

        rigidBody.useGravity = !isOnSlope || sliding;
    }

    private void ClampHorizontalVelocity()
    {
        if (isOnSlope && !exitingSlope)
        {
            Vector3 vel = rigidBody.linearVelocity;
            if (vel.sqrMagnitude > moveSpeed * moveSpeed)
                rigidBody.linearVelocity = vel.normalized * moveSpeed;
        }
        else
        {
            Vector3 vel = rigidBody.linearVelocity;
            Vector3 flatVel = new(vel.x, 0f, vel.z);

            if (flatVel.sqrMagnitude > moveSpeed * moveSpeed)
            {
                Vector3 limitedVel = flatVel.normalized * moveSpeed;
                rigidBody.linearVelocity = new Vector3(limitedVel.x, vel.y, limitedVel.z);
            }
        }
    }
    #endregion

    #region Sliding & Ceiling Detection
    private void StartSlide()
    {
        sliding = true;
        heightTarget = crouchHeight;
        cameraHeightTarget = heightTarget * 0.3f;

        if (isGrounded && audioManager)
            audioManager.PlaySFX(audioManager.slideSound);

        rigidBody.AddForce(Vector3.down * 5f, ForceMode.Impulse);

        Vector3 dir = orientation.forward * verticalInput + orientation.right * horizontalInput;
        slideInputDirection = dir.sqrMagnitude > 0.0001f ? dir.normalized : orientation.forward;
        slideTimer = maxSlideTime;
    }

    private void UpdateSlidePhysics(float fixedDt)
    {
        if (!IsSlidingDownhill())
            slideTimer -= fixedDt;
    }

    public void StopSlide()
    {
        if (!sliding)
            return;

        sliding = false;
        slideCooldownTimer = slideCooldown;

        if (moveSpeed < walkSpeed)
            ForceResetWalkSpeed();

        if (IsCeilingBlockingStand())
        {
            underCeiling = true;
            heightTarget = crouchHeight;
            cameraHeightTarget = heightTarget * 0.3f;
            return;
        }

        underCeiling = false;
        heightTarget = standingHeight;
        cameraHeightTarget = heightTarget * 0.3f;
    }

    private void UpdateColliderAndCeiling(float dt)
    {
        if (autoDetectCeiling)
        {
            bool blocked = IsCeilingBlockingStand();
            if (blocked)
            {
                if (!sliding)
                    underCeiling = true;

                heightTarget = crouchHeight;
                cameraHeightTarget = heightTarget * 0.3f;
            }
            else if (underCeiling)
            {
                underCeiling = false;
                if (!sliding)
                {
                    ForceResetWalkSpeed();
                    heightTarget = standingHeight;
                    cameraHeightTarget = heightTarget * 0.3f;
                }
            }
            else if (!sliding)
            {
                heightTarget = standingHeight;
                cameraHeightTarget = heightTarget * 0.3f;
            }
        }

        if (!isGrounded && !underCeiling)
            return;

        float damp = 1f - Mathf.Exp(-crouchSmooth * dt);
        capsuleCollider.height = Mathf.Lerp(capsuleCollider.height, heightTarget, damp);

        if (cameraHolder)
        {
            Vector3 targetCamPos = new(0f, cameraHeightTarget, 0f);
            cameraHolder.localPosition = Vector3.Lerp(cameraHolder.localPosition, targetCamPos, damp);
        }
    }

    private bool IsCeilingBlockingStand()
    {
        float radius = capsuleCollider.radius * 0.72f;
        Vector3 feetPosition = transform.position - Vector3.up * (capsuleCollider.height * 0.5f);

        // Start inside crouched torso; end so the TOP of the sphere reaches standingHeight - 0.04m (never above head!)
        float startY = Mathf.Max(radius + 0.05f, crouchHeight - radius);
        float maxTopY = standingHeight - 0.04f;
        float castDistance = Mathf.Max(0.05f, (maxTopY - radius) - startY);

        return Physics.SphereCast(
            feetPosition + Vector3.up * startY,
            radius,
            Vector3.up,
            out _,
            castDistance,
            ceilingLayerMask,
            QueryTriggerInteraction.Ignore
        );
    }

    private void ForceResetWalkSpeed()
    {
        isLerpingSpeed = false;
        desiredMoveSpeed = walkSpeed;
        moveSpeed = walkSpeed;
    }

    private void OnCollisionEnter(Collision other)
    {
        if (other.gameObject.CompareTag("JumpPad"))
        {
            exitingSlope = true;
            jumpCooldownTimer = jumpCooldown;

            Vector3 launchDirection = other.contactCount > 0 ? other.GetContact(0).normal : Vector3.up;
            rigidBody.linearVelocity = Vector3.zero;
            rigidBody.AddForce(jumpPadMultiplier * jumpForce * launchDirection, ForceMode.Impulse);

            if (audioManager)
                audioManager.PlaySFX(audioManager.jumpPadSound);

            return;
        }

        CombatCollisionHelper.TryHandleSlideEnemyImpact(
            other,
            sliding,
            moveSpeed,
            walkSpeed,
            audioManager,
            playerHealth,
            playerScript
        );

        Rigidbody propRb = other.rigidbody;
        if (propRb && !propRb.isKinematic && !other.gameObject.CompareTag("Enemy"))
        {
            Vector3 pushDir = other.transform.position - transform.position;
            pushDir.y = 0f;
            pushDir =
                pushDir.sqrMagnitude > 0.0001f
                    ? pushDir.normalized
                    : (orientation ? orientation.forward : transform.forward);

            float massScale = Mathf.Clamp(1.0f / Mathf.Max(0.45f, propRb.mass), 0.12f, 1.15f);
            float kickSpeed = Mathf.Clamp(rigidBody.linearVelocity.magnitude * 0.25f, 0.7f, 3.0f) * massScale;
            Vector3 kick = (pushDir + Vector3.up * 0.12f).normalized * kickSpeed;
            propRb.AddForce(kick, ForceMode.VelocityChange);
        }
    }
    #endregion

    private void UpdateSpeedHUD()
    {
        if (!playerSpeed || !playerSpeed.gameObject.activeInHierarchy)
            return;

        int speedTenths = Mathf.RoundToInt(rigidBody.linearVelocity.magnitude * 10f);
        if (speedTenths != lastDisplayedSpeedTenths)
        {
            lastDisplayedSpeedTenths = speedTenths;
            playerSpeed.SetText("{0:1}", speedTenths * 0.1f);
        }
    }
}
