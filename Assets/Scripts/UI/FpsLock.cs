using UnityEngine;

public class FpsLock : MonoBehaviour
{
    public int frameRate;
    
    private void Start()
    {
        int savedFps = PlayerPrefs.GetInt("fpsValue", frameRate > 0 ? frameRate : -1);
        ApplyFrameRate(savedFps);
    }

    public void ApplyFrameRate(int fps)
    {
        frameRate = fps;
        Application.targetFrameRate = frameRate;
    }
}
