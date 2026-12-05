using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds a ShaderVariantCollection from all materials used in the project's build scenes & GameAssets,
/// and saves a tiny Resources/LoadingScreenConfig.asset so SceneLoader can progressively pre-compile
/// shaders during the loading screen (eliminating runtime first-shot/first-enemy shader hitches).
/// </summary>
public static class ShaderWarmupBuilder
{
    private const string ShaderCollectionPath = "Assets/GameAssets/Shaders/LELDOOM_ShaderWarmup.shadervariants";
    private const string ConfigAssetPath = "Assets/Resources/LoadingScreenConfig.asset";

    private static readonly PassType[] CommonPassTypes =
    {
        PassType.ScriptableRenderPipeline,
        PassType.ScriptableRenderPipelineDefaultUnlit,
        PassType.ShadowCaster,
        PassType.Normal
    };

    [MenuItem("LELDOOM/Tools/Build Shader Warmup Collection")]
    public static void BuildWarmupCollection()
    {
        EnsureFolderExists("Assets/GameAssets/Shaders");
        EnsureFolderExists("Assets/Resources");

        ShaderVariantCollection collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(ShaderCollectionPath);
        if (!collection)
        {
            collection = new ShaderVariantCollection();
            AssetDatabase.CreateAsset(collection, ShaderCollectionPath);
        }
        else
        {
            collection.Clear();
        }

        // Gather all materials referenced by Build Settings scenes + GameAssets prefabs/materials
        var scenePaths = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                scenePaths.Add(scene.path);
        }

        string[] depPaths = AssetDatabase.GetDependencies(scenePaths.ToArray(), true);
        var materialPaths = new HashSet<string>();

        foreach (string dep in depPaths)
        {
            if (dep.EndsWith(".mat"))
                materialPaths.Add(dep);
        }

        // Also include weapon/enemy/particle materials in GameAssets
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/GameAssets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path))
                materialPaths.Add(path);
        }

        int addedVariants = 0;
        int matCount = 0;

        foreach (string matPath in materialPaths)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat || !mat.shader) continue;

            // Skip Editor-only or hidden internal shaders
            string shaderName = mat.shader.name;
            if (shaderName.StartsWith("Hidden/") || shaderName.StartsWith("Editor/"))
                continue;

            matCount++;
            string[] keywords = mat.shaderKeywords;

            foreach (PassType passType in CommonPassTypes)
            {
                try
                {
                    var variant = new ShaderVariantCollection.ShaderVariant(mat.shader, passType, keywords);
                    if (collection.Add(variant))
                        addedVariants++;
                }
                catch
                {
                    // PassType/keyword combo not present in this shader; skip cleanly
                }
            }
        }

        EditorUtility.SetDirty(collection);

        // Create/update tiny Resources/LoadingScreenConfig.asset
        LoadingScreenConfig config = AssetDatabase.LoadAssetAtPath<LoadingScreenConfig>(ConfigAssetPath);
        if (!config)
        {
            config = ScriptableObject.CreateInstance<LoadingScreenConfig>();
            AssetDatabase.CreateAsset(config, ConfigAssetPath);
        }

        config.shaderWarmupCollection = collection;
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/GameAssets/Menu/Grimes Blood.asset");
        if (menuFont)
        {
            config.hudFont = menuFont;
        }
        else if (!config.hudFont)
        {
            string[] fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
            if (fontGuids.Length > 0)
                config.hudFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));
        }

        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string summary = $"Built Shader Warmup Collection from {matCount} material(s): {collection.shaderCount} shader(s), {collection.variantCount} variant(s) ({addedVariants} added).\n\nSaved to {ShaderCollectionPath} and linked in {ConfigAssetPath}.";
        Debug.Log($"[LELDOOM] {summary.Replace('\n', ' ')}");
        EditorUtility.DisplayDialog("Shader Warmup Collection Ready", summary, "OK");
    }

    private static void EnsureFolderExists(string assetFolder)
    {
        string[] parts = assetFolder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
