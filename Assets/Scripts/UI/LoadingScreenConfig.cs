using TMPro;
using UnityEngine;

/// <summary>
/// Tiny configuration asset (kept in Assets/Resources/LoadingScreenConfig.asset) holding references
/// to the pre-built ShaderVariantCollection and HUD font used by SceneLoader during scene transitions.
/// </summary>
public class LoadingScreenConfig : ScriptableObject
{
    public ShaderVariantCollection shaderWarmupCollection;
    public TMP_FontAsset hudFont;
}
