using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

public static class LogoBuildModeMenu
{
    public const string DefineSymbol = "USE_NEW_LOGO";
    public const string OriginalLogoPath = "Assets/GameAssets/Menu/LELDOOM_Fire.webm";
    public const string NewLogoPath = "Assets/GameAssets/Menu/LELDOOM_Fire_Proto.webm";

    private const string ToggleMenuPath = "LELDOOM/Logo Mode/Use New Logo";

    private static NamedBuildTarget ActiveTarget =>
        NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);

    public static bool IsNewLogoEnabled()
    {
        PlayerSettings.GetScriptingDefineSymbols(ActiveTarget, out string[] defines);
        for (int i = 0; i < defines.Length; i++)
        {
            if (defines[i] == DefineSymbol)
                return true;
        }
        return false;
    }

    [MenuItem(ToggleMenuPath)]
    private static void ToggleNewLogo()
    {
        var target = ActiveTarget;
        PlayerSettings.GetScriptingDefineSymbols(target, out string[] existing);
        var list = new List<string>(existing);

        bool enabling = !list.Remove(DefineSymbol);
        if (enabling)
            list.Add(DefineSymbol);

        PlayerSettings.SetScriptingDefineSymbols(target, list.ToArray());
        Debug.Log(
            $"[LELDOOM] Logo Mode set to: {(enabling ? "NEW LOGO (local build)" : "ORIGINAL LOGO (itch.io/public build)")}"
        );
    }

    [MenuItem(ToggleMenuPath, true)]
    private static bool ValidateToggleNewLogo()
    {
        Menu.SetChecked(ToggleMenuPath, IsNewLogoEnabled());
        return true;
    }
}

/// Swaps the Main Menu VideoPlayer clip in the built scene copy based on USE_NEW_LOGO.
/// When disabled (default), only the original LELDOOM_Fire.webm is referenced and bundled into builds.
public class LogoBuildSceneProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null)
            return; // Skip Play Mode; MainMenu.Awake handles Editor Play Mode
        if (scene.name != "Main Menu")
            return;

        bool useNew = LogoBuildModeMenu.IsNewLogoEnabled();
        string clipPath = useNew ? LogoBuildModeMenu.NewLogoPath : LogoBuildModeMenu.OriginalLogoPath;
        VideoClip clip = AssetDatabase.LoadAssetAtPath<VideoClip>(clipPath);

        if (clip == null)
        {
            Debug.LogWarning($"[LELDOOM] Could not load menu logo clip at {clipPath}. Keeping scene default.");
            return;
        }

        foreach (var root in scene.GetRootGameObjects())
        {
            var players = root.GetComponentsInChildren<VideoPlayer>(true);
            for (int i = 0; i < players.Length; i++)
            {
                players[i].clip = clip;
                EditorUtility.SetDirty(players[i]);
            }
        }
    }
}
