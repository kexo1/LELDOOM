using System;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[Serializable]
public class GameSettingsData
{
    // 0 = Exclusive Fullscreen (default: lowest latency & bypasses Windows DWM), 1 = Borderless Window, 2 = Windowed
    public int displayMode = 0;
    public int resolutionWidth;
    public int resolutionHeight;
    public bool vsync;
    public bool hdrOutput;
    public int hdrPaperWhiteNits = 200;
    public bool vignette = true;
    public bool chromaticAberration = true;
    public bool bloom = true;
    public bool showFpsCounter;
    public bool showPlayerSpeed;
    public bool enableDevConsole;
    public bool invincibility;
    public float masterVolume = 1f;
    public float musicVolume = 0.5f;
    public float sfxVolume = 0.5f;
    public int targetFps = 120;
    public int fov = 90;
    public float sensitivity = 500f;
    public int qualityLevel = -1;

    // 0 = Off, 1 = FXAA, 2 = SMAA (default), 3 = MSAA 2x, 4 = MSAA 4x
    public int antiAliasing = 2;
}

[NoAutoStaticsCleanup]
public static class SettingsManager
{
    private const string FileName = "settings.json";
    private static GameSettingsData current;
    private static bool loaded;

    public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    public static GameSettingsData Current
    {
        get
        {
            if (!loaded)
                Load();
            return current;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        loaded = false;
    }

    public static void Load()
    {
        loaded = true;
        string path = FilePath;

        if (File.Exists(path))
        {
            try
            {
                string json = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    current = JsonUtility.FromJson<GameSettingsData>(json);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LELDOOM] Failed to load {path}, restoring defaults: {ex.Message}");
                current = null;
            }
        }

        if (current == null)
        {
            current = new GameSettingsData();
            Save();
        }
        else
        {
            Sanitize(current);
        }
    }

    public static void Save()
    {
        if (current == null)
            return;
        Sanitize(current);

        try
        {
            string dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = JsonUtility.ToJson(current, true);
            string tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, json);

            if (File.Exists(FilePath))
                File.Replace(tempPath, FilePath, null);
            else
                File.Move(tempPath, FilePath);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LELDOOM] Failed to save settings to {FilePath}: {ex.Message}");
        }
    }

    private static void Sanitize(GameSettingsData data)
    {
        data.displayMode = Mathf.Clamp(data.displayMode, 0, 2);
        if (data.resolutionWidth < 640 || data.resolutionHeight < 360)
        {
            data.resolutionWidth = 0;
            data.resolutionHeight = 0;
        }
        data.masterVolume = Mathf.Clamp(data.masterVolume, 0.0001f, 1f);
        data.musicVolume = Mathf.Clamp(data.musicVolume, 0.0001f, 1f);
        data.sfxVolume = Mathf.Clamp(data.sfxVolume, 0.0001f, 1f);
        data.targetFps = Mathf.Clamp(data.targetFps, 30, 1000);
        data.fov = Mathf.Clamp(data.fov, 60, 120);
        data.sensitivity = Mathf.Clamp(data.sensitivity, 1f, 1000f);
        data.antiAliasing = Mathf.Clamp(data.antiAliasing, 0, 4);
        if (data.hdrPaperWhiteNits <= 0)
            data.hdrPaperWhiteNits = 200;
        data.hdrPaperWhiteNits = Mathf.Clamp(data.hdrPaperWhiteNits, 80, 400);
    }
}
