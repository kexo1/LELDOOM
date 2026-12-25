using UnityEngine;

public class SpeedPickUp : PickupBase
{
    [SerializeField]
    private float effectTime;

    [SerializeField]
    private float speedEffectSpeed;

    [SerializeField]
    private float speedEffectJumpForce;

    [SerializeField]
    private Sprite piwoImage;

    [SerializeField]
    private GameObject piwoIndicator;

    private PlayerMovement playerMovement;
    private AudioManager audioManager;
    private GameObject parent;

    private void Start()
    {
        playerMovement = SceneCache.PlayerMovement;
        audioManager = SceneCache.AudioManager;
        parent = transform.parent ? transform.parent.gameObject : gameObject;
    }

    protected override bool TryConsume(Collider playerCollider)
    {
        if (!playerMovement)
            return false;

        PiwoBuffHUD hud = PiwoBuffHUD.EnsureInitialized(piwoIndicator);
        if (hud)
        {
            if (hud.IsBuffActive(PiwoBuffType.Speed))
            {
                // Refresh timer without overwriting the saved base walkSpeed/jumpForce
                hud.ActivateOrRefreshBuff(PiwoBuffType.Speed, piwoImage, effectTime, null);
            }
            else
            {
                float savedWalkSpeed = playerMovement.walkSpeed;
                float savedJumpForce = playerMovement.jumpForce;
                PlayerMovement capturedPm = playerMovement;

                playerMovement.walkSpeed = speedEffectSpeed;
                playerMovement.desiredMoveSpeed = speedEffectSpeed;
                playerMovement.jumpForce = speedEffectJumpForce;

                hud.ActivateOrRefreshBuff(PiwoBuffType.Speed, piwoImage, effectTime, () =>
                {
                    if (capturedPm)
                    {
                        capturedPm.walkSpeed = savedWalkSpeed;
                        capturedPm.jumpForce = savedJumpForce;
                    }
                });
            }
        }

        if (audioManager)
            audioManager.PlaySFX(audioManager.healthPickupSound);

        Destroy(parent);
        return true;
    }
}
