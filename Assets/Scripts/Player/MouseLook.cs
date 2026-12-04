using UnityEngine;

public class MouseLook : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform orientation;
    
    float xRotation;
    float yRotation;
    private static float cachedSensitivity = 200f;
    private static bool hasCachedSensitivity = false;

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
            cachedSensitivity = PlayerPrefs.GetFloat("sensValue", 200f);
            hasCachedSensitivity = true;
        }
    }

    private const float MouseSensitivityScale = 0.004f;

    private void Update()
    {   
        if (Time.timeScale == 0f) return;

        // Input.GetAxisRaw("Mouse X/Y") is already a per-frame delta; multiplying by Time.deltaTime
        // makes aim speed jump/stutter whenever FPS fluctuates. Use a fixed scale instead.
        float mouseX = Input.GetAxisRaw("Mouse X") * cachedSensitivity * MouseSensitivityScale;
        float mouseY = Input.GetAxisRaw("Mouse Y") * cachedSensitivity * MouseSensitivityScale;

        yRotation += mouseX;
        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -85f, 85);

        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0);
        orientation.rotation = Quaternion.Euler(0, yRotation, 0);
    }
}
