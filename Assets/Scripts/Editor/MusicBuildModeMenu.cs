using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MusicBuildModeMenu
{
    public const string DefineSymbol = "USE_LICENSED_MUSIC";
    public const string LicensedFolder = "Assets/GameAssets/Sounds/Music/Licensed";
    public const string LicensedPackPath = LicensedFolder + "/LicensedMusicPack.asset";

    private const string ToggleMenuPath = "LELDOOM/Music Mode/Use Licensed Music";
    private const string CreatePackMenuPath = "LELDOOM/Music Mode/Create or Select Licensed Music Pack";

    private static NamedBuildTarget ActiveTarget =>
        NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);

    public static bool IsLicensedEnabled()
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
    private static void ToggleLicensedMusic()
    {
        var target = ActiveTarget;
        PlayerSettings.GetScriptingDefineSymbols(target, out string[] existing);
        var list = new List<string>(existing);

        bool enabling = !list.Remove(DefineSymbol);
        if (enabling)
            list.Add(DefineSymbol);

        PlayerSettings.SetScriptingDefineSymbols(target, list.ToArray());
        Debug.Log(
            $"[LELDOOM] Music Mode set to: {(enabling ? "LICENSED (local build)" : "UNLICENSED (public/GitHub build)")}"
        );
    }

    [MenuItem(ToggleMenuPath, true)]
    private static bool ValidateToggleLicensedMusic()
    {
        Menu.SetChecked(ToggleMenuPath, IsLicensedEnabled());
        return true;
    }

    [MenuItem(CreatePackMenuPath)]
    private static void CreateOrSelectLicensedPack()
    {
        if (!Directory.Exists(LicensedFolder))
        {
            Directory.CreateDirectory(LicensedFolder);
            AssetDatabase.Refresh();
        }

        var pack = AssetDatabase.LoadAssetAtPath<MusicPack>(LicensedPackPath);
        if (pack == null)
        {
            pack = ScriptableObject.CreateInstance<MusicPack>();
            AssetDatabase.CreateAsset(pack, LicensedPackPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LELDOOM] Created {LicensedPackPath} (gitignored). Assign your licensed audio clips there.");
        }

        Selection.activeObject = pack;
        EditorGUIUtility.PingObject(pack);
    }
}

/// Injects LicensedMusicPack into AudioManager only in the built scene copy when USE_LICENSED_MUSIC is enabled.
/// When disabled, ensures no licensed audio clips are referenced or bundled into public builds.
public class MusicBuildSceneProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null)
            return; // Skip Play Mode; AudioManager.Awake handles Editor Play Mode

        bool useLicensed = MusicBuildModeMenu.IsLicensedEnabled();
        MusicPack pack = useLicensed
            ? AssetDatabase.LoadAssetAtPath<MusicPack>(MusicBuildModeMenu.LicensedPackPath)
            : null;

        if (useLicensed && pack == null)
        {
            Debug.LogWarning(
                $"[LELDOOM] USE_LICENSED_MUSIC is enabled, but {MusicBuildModeMenu.LicensedPackPath} was not found. Falling back to unlicensed tracks."
            );
        }

        foreach (var root in scene.GetRootGameObjects())
        {
            var managers = root.GetComponentsInChildren<AudioManager>(true);
            for (int i = 0; i < managers.Length; i++)
            {
                managers[i].SetBuildLicensedPack(pack);
                EditorUtility.SetDirty(managers[i]);
            }
        }
    }
}
