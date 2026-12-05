#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Automatically strips unused URP / built-in shader variants during player builds
/// (DOTS/BRG instancing, unused fog modes, dynamic GI, decals/DBuffer, light layers/cookies,
/// additional light shadows, debug display) to slash shader compilation from ~9,000 variants
/// down to only the variants LELDOOM actually renders.
/// </summary>
public sealed class ShaderBuildStripper : IPreprocessShaders
{
    public int callbackOrder => 100;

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
        "DEBUG_DISPLAY",
        "SCREEN_COORD_OVERRIDE"
    };

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (data == null || data.Count == 0) return;

        // Build per-shader LocalKeyword/GlobalKeyword lookup once per snippet
        var keywordsToStrip = new List<ShaderKeyword>(StrippedKeywordNames.Length);
        for (int k = 0; k < StrippedKeywordNames.Length; k++)
        {
            keywordsToStrip.Add(new ShaderKeyword(shader, StrippedKeywordNames[k]));
        }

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
    }
}
#endif
