using TMPro;
using UnityEngine;

public class PlayerInteraction : MonoBehaviour
{
    public Camera mainCam;
    public float interactionDistance = 2f;

    public GameObject interactionUI;
    public GameObject informableUI;

    [SerializeField]
    private GameObject pauseMenu;
    public TMP_Text interactionText;
    public TMP_Text informableText;

    private const float RaycastInterval = 0.05f; // 20 Hz hover check (18x fewer raycasts at 350 FPS)

    private float nextRaycastTime;
    private Collider currentCollider;
    private IInteractable currentInteractable;
    private IInformable currentInformable;
    private string lastInteractionDesc;
    private string lastInformableDesc;
    private bool interactionVisible;
    private bool informableVisible;

    private void Start()
    {
        if (interactionUI)
            interactionVisible = interactionUI.activeSelf;
        if (informableUI)
            informableVisible = informableUI.activeSelf;
    }

    private void Update()
    {
        if (Time.timeScale == 0f || (pauseMenu && pauseMenu.activeSelf))
        {
            ClearHover();
            return;
        }

        // Check Interact input every frame on cached interactable so input is never missed
        if (currentInteractable != null && GameInput.InteractPressed)
        {
            currentInteractable.Interact();
            RefreshHoverDescriptions();
        }

        if (Time.time < nextRaycastTime)
            return;
        nextRaycastTime = Time.time + RaycastInterval;

        UpdateHoverTarget();
    }

    private void UpdateHoverTarget()
    {
        if (!mainCam)
            return;

        Transform camTransform = mainCam.transform;
        if (Physics.Raycast(camTransform.position, camTransform.forward, out RaycastHit hit, interactionDistance))
        {
            if (hit.collider != currentCollider)
            {
                currentCollider = hit.collider;
                currentInteractable = currentCollider.TryGetComponent<IInteractable>(out var interactable)
                    ? interactable
                    : null;
                currentInformable = currentCollider.TryGetComponent<IInformable>(out var informable)
                    ? informable
                    : null;
                RefreshHoverDescriptions();
            }
            else if (currentInteractable != null || currentInformable != null)
            {
                // Keep description in sync if player swapped weapons while looking at a weapon upgrade
                RefreshHoverDescriptions();
            }

            SetInteractionVisible(currentInteractable != null);
            SetInformableVisible(currentInformable != null);
        }
        else
        {
            ClearHover();
        }
    }

    private void RefreshHoverDescriptions()
    {
        if (currentInteractable != null && interactionText)
        {
            string desc = currentInteractable.GetDescription();
            if (desc != lastInteractionDesc)
            {
                lastInteractionDesc = desc;
                interactionText.text = desc;
            }
        }

        if (currentInformable != null && informableText)
        {
            string desc = currentInformable.GetDescription();
            if (desc != lastInformableDesc)
            {
                lastInformableDesc = desc;
                informableText.text = desc;
            }
        }
    }

    private void ClearHover()
    {
        currentCollider = null;
        currentInteractable = null;
        currentInformable = null;
        SetInteractionVisible(false);
        SetInformableVisible(false);
    }

    private void SetInteractionVisible(bool visible)
    {
        if (interactionVisible == visible)
            return;
        interactionVisible = visible;
        if (interactionUI)
            interactionUI.SetActive(visible);
    }

    private void SetInformableVisible(bool visible)
    {
        if (informableVisible == visible)
            return;
        informableVisible = visible;
        if (informableUI)
            informableUI.SetActive(visible);
    }
}
