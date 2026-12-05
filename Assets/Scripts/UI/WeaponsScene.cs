using UnityEngine;

public class WeaponsScene : MonoBehaviour
{
    public float jumpForce = 10.0f;
    public float randomRotationRange = 30.0f;
    private Camera mainCamera;

    private void Start()
    {
        mainCamera = Camera.main;
    }

    void Update()
    {
        if (GameInput.FirePressed)
        {
            if (!mainCamera) mainCamera = Camera.main;
            if (!mainCamera) return;

            if (Physics.Raycast(mainCamera.ScreenPointToRay(GameInput.PointerPosition), out RaycastHit hit, 20.0f))
            {
                if (hit.collider.gameObject.layer == 8)
                {
                    Rigidbody otherRb = hit.collider.gameObject.GetComponentInParent<Rigidbody>();
                    if (otherRb)
                    {
                        otherRb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
                        otherRb.AddTorque(Random.insideUnitSphere * randomRotationRange);
                    }
                }
            }
        }
    }
}