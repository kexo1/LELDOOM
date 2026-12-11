using UnityEngine;

public class FpsLock : MonoBehaviour
{
    public int frameRate;

    private void Start()
    {
        ApplyFrameRate(SettingsManager.Current.targetFps);
    }

    public void ApplyFrameRate(int fps)
    {
        frameRate = fps;
        Application.targetFrameRate = fps >= 1000 ? -1 : fps;
    }
}
