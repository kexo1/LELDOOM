using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Holds references to original static MeshRenderers disabled when building per-zone
/// PSX-atlased static batches so they can be restored cleanly in 1 click.
/// Zero runtime cost (no Unity lifecycle callbacks).
/// </summary>
public sealed class StaticBatchManifest : MonoBehaviour
{
    public List<MeshRenderer> disabledOriginalRenderers = new();
}
