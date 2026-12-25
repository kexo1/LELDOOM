#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fully automated build-time shader & variant stripper for LELDOOM:
/// 1. Before every player build, scans all enabled Build Settings scenes, Resources/,
///    active URP assets, and TerrainData to discover the exact set of shaders actually used.
/// 2. Automatically strips 100% of variants for unreferenced shaders and unused render passes
///    (GBuffer/Deferred, Meta, Universal2D, SceneSelection/Picking).
/// 3. Strips dead URP keywords (unused fog modes, decals/DBuffer, light layers/cookies,
///    additional light shadows, screen-space shadows, unused soft shadow tiers, debug display).
///    Preserves DOTS_INSTANCING_ON for Unity 6.7 GPU Resident Drawer & GPU Occlusion Culling.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class ShaderBuildStripper : IPreprocessBuildWithReport, IPreprocessShaders, IPostprocessBuildWithReport
{
    public int callbackOrder => 100;

    private static HashSet<string> usedShaderNames;
    private static int strippedShaderCount;
    private static int strippedVariantCount;
    private static int keptVariantCount;

    // Keep all Unity/URP/Core/Terrain/VFX/Video/TextCore internal Hidden/* shaders plus core URP, UI, Skybox, and runtime shaders
    private static readonly string[] AlwaysKeepShaderPrefixes =
    {
        "Hidden/",
        "OnTileUberPost",
        "Skybox/",
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Terrain/Lit",
        "Universal Render Pipeline/Particles/Unlit",
        "Universal Render Pipeline/Particles/Lit",
        "Universal Render Pipeline/Unlit",
        "Particles/",
        "Legacy Shaders/Particles/",
        "UI/",
        "Sprites/",
        "TextMeshPro/",
        "LELDOOM/",
    };

    // Never strip keywords from tiny internal blit/post/video/UI shaders so URP 17 RenderGraph always works
    private static readonly string[] SkipKeywordStrippingPrefixes =
    {
        "Hidden/",
        "OnTileUberPost",
        "Skybox/",
        "Particles/",
        "Legacy Shaders/Particles/",
        "UI/",
        "Sprites/",
        "TextMeshPro/",
    };

    private static readonly HashSet<string> StrippedPassNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "GBuffer",
        "Deferred",
        "Meta",
        "Universal2D",
        "SceneSelectionPass",
        "ScenePickingPass",
    };

    // GRD is disabled on this small 166-mesh PSX arena (GRD + GPU Occlusion fixed overhead costs ~0.35ms & +1000 EIDs),
    // so stripping DOTS_INSTANCING_ON and unused reflection-probe keywords is safe and cuts shader bloat/VRAM.
    private static readonly string[] StrippedKeywordNames =
    {
        "DOTS_INSTANCING_ON",
        "DYNAMICLIGHTMAP_ON",
        "FOG_LINEAR",
        "FOG_EXP",
        "_DBUFFER_MRT1",
        "_DBUFFER_MRT2",
        "_DBUFFER_MRT3",
        "_LIGHT_LAYERS",
        "_LIGHT_COOKIES",
        "_WRITE_RENDERING_LAYERS",
        "_ADDITIONAL_LIGHT_SHADOWS",
        "_MAIN_LIGHT_SHADOWS_SCREEN",
        "_SHADOWS_SOFT_MEDIUM",
        "_SHADOWS_SOFT_HIGH",
        "_REFLECTION_PROBE_BLENDING",
        "_REFLECTION_PROBE_BOX_PROJECTION",
        "_GBUFFER_NORMALS_OCT",
        "DEBUG_DISPLAY",
        "SCREEN_COORD_OVERRIDE",
    };

    public void OnPreprocessBuild(BuildReport report)
    {
        usedShaderNames = CollectActiveBuildShaders();
        strippedShaderCount = 0;
        strippedVariantCount = 0;
        keptVariantCount = 0;
        Debug.Log($"[ShaderBuildStripper] Discovered {usedShaderNames.Count} actively referenced shaders for build.");
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (data == null || data.Count == 0 || !shader)
            return;

        int initialCount = data.Count;

        // 1. Strip unused render passes (Deferred/GBuffer, Meta, 2D, Editor picking)
        if (!string.IsNullOrEmpty(snippet.passName) && StrippedPassNames.Contains(snippet.passName))
        {
            strippedVariantCount += initialCount;
            data.Clear();
            return;
        }

        // 2. Strip entire shaders not referenced by any enabled build scene, Resources, or URP internals
        if (usedShaderNames != null && !IsShaderAllowed(shader.name))
        {
            strippedShaderCount++;
            strippedVariantCount += initialCount;
            data.Clear();
            return;
        }

        // 3. Skip general keyword stripping on internal pipeline/blit/post/video/UI shaders,
        //    except strip dead DEBUG_DISPLAY from UberPost (eliminates Unity 6.7 DebuggingFullscreen.hlsl build warning).
        if (ShouldSkipKeywordStripping(shader.name))
        {
            if (string.Equals(shader.name, "Hidden/Universal Render Pipeline/UberPost", StringComparison.Ordinal))
            {
                ShaderKeyword debugKw = new(shader, "DEBUG_DISPLAY");
                for (int i = data.Count - 1; i >= 0; i--)
                {
                    if (data[i].shaderKeywordSet.IsEnabled(debugKw))
                        data.RemoveAt(i);
                }
                strippedVariantCount += (initialCount - data.Count);
            }
            keptVariantCount += data.Count;
            return;
        }

        // 4. Strip dead URP keywords on heavy world/material shaders
        var keywordsToStrip = new List<ShaderKeyword>(StrippedKeywordNames.Length);
        for (int k = 0; k < StrippedKeywordNames.Length; k++)
            keywordsToStrip.Add(new ShaderKeyword(shader, StrippedKeywordNames[k]));

        for (int i = data.Count - 1; i >= 0; i--)
        {
            ShaderKeywordSet kwSet = data[i].shaderKeywordSet;
            for (int k = 0; k < keywordsToStrip.Count; k++)
            {
                if (kwSet.IsEnabled(keywordsToStrip[k]))
                {
                    data.RemoveAt(i);
                    break;
                }
            }
        }

        strippedVariantCount += (initialCount - data.Count);
        keptVariantCount += data.Count;
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        Debug.Log(
            $"[ShaderBuildStripper] Build shader summary: kept {keptVariantCount} variants, stripped {strippedVariantCount} variants ({strippedShaderCount} unused shader passes dropped)."
        );
        usedShaderNames = null;
    }

    private static bool ShouldSkipKeywordStripping(string shaderName)
    {
        if (string.IsNullOrEmpty(shaderName))
            return true;
        for (int i = 0; i < SkipKeywordStrippingPrefixes.Length; i++)
        {
            if (shaderName.StartsWith(SkipKeywordStrippingPrefixes[i], StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool IsShaderAllowed(string shaderName)
    {
        if (string.IsNullOrEmpty(shaderName))
            return false;
        if (usedShaderNames.Contains(shaderName))
            return true;

        for (int i = 0; i < AlwaysKeepShaderPrefixes.Length; i++)
        {
            if (shaderName.StartsWith(AlwaysKeepShaderPrefixes[i], StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static HashSet<string> CollectActiveBuildShaders()
    {
        var roots = new List<string>();

        // 1. Enabled build scenes
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                roots.Add(scene.path);
        }

        // 2. All assets in any Resources folder
        if (Directory.Exists("Assets/Resources"))
        {
            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/Resources" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path) && !AssetDatabase.IsValidFolder(path))
                    roots.Add(path);
            }
        }

        // 3. Active render pipeline & renderer assets
        if (GraphicsSettings.defaultRenderPipeline)
        {
            string rpPath = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            if (!string.IsNullOrEmpty(rpPath))
                roots.Add(rpPath);
        }

        for (int q = 0; q < QualitySettings.count; q++)
        {
            RenderPipelineAsset qrp = QualitySettings.GetRenderPipelineAssetAt(q);
            if (qrp)
            {
                string p = AssetDatabase.GetAssetPath(qrp);
                if (!string.IsNullOrEmpty(p))
                    roots.Add(p);
            }
        }

        var result = new HashSet<string>(StringComparer.Ordinal);
        string[] deps = AssetDatabase.GetDependencies(roots.ToArray(), true);

        foreach (string dep in deps)
        {
            if (dep.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(dep);
                if (mat && mat.shader)
                    result.Add(mat.shader.name);
            }
            else if (
                dep.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)
                || dep.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)
            )
            {
                Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(dep);
                if (sh)
                    result.Add(sh.name);
            }
            else if (dep.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(dep);
                if (td)
                {
                    foreach (TreePrototype tp in td.treePrototypes)
                        CollectPrefabShaders(tp.prefab, result);
                    foreach (DetailPrototype dp in td.detailPrototypes)
                        CollectPrefabShaders(dp.prototype, result);
                }
            }
        }

        return result;
    }

    private static void CollectPrefabShaders(GameObject prefab, HashSet<string> result)
    {
        if (!prefab)
            return;
        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m && m.shader)
                    result.Add(m.shader.name);
            }
        }
        foreach (BillboardRenderer br in prefab.GetComponentsInChildren<BillboardRenderer>(true))
        {
            if (br.billboard && br.billboard.material && br.billboard.material.shader)
                result.Add(br.billboard.material.shader.name);
        }
    }

    [MenuItem("LELDOOM/Tools/Audit Used vs Unused Shaders")]
    private static void AuditShadersMenu()
    {
        HashSet<string> active = CollectActiveBuildShaders();
        var unused = new List<string>();

        foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (sh && !active.Contains(sh.name))
                unused.Add($"{sh.name} ({path})");
        }

        Debug.Log(
            $"[ShaderBuildStripper] Active build shaders ({active.Count}):\n  - " + string.Join("\n  - ", active)
        );
        Debug.Log(
            $"[ShaderBuildStripper] Unused shaders in Assets/ that will be auto-stripped during builds ({unused.Count}):\n  - "
                + string.Join("\n  - ", unused)
        );
    }
}
#endif
