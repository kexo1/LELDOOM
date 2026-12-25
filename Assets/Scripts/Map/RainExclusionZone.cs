using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>
/// Zero-physics 3D invisible exclusion box that masks out LELDOOM/PSX Rain particles inside indoor spaces
/// (houses, watchtower cabin, tunnel, trailer). Uses GPU OBB clipping instead of PhysX particle collisions:
/// 0 raycasts, 0 colliders, 0 per-frame CPU work during gameplay, and rain stays visible outside windows!
/// </summary>
[ExecuteAlways]
[NoAutoStaticsCleanup]
public class RainExclusionZone : MonoBehaviour
{
    public const int MaxZones = 24;

    [Tooltip("Local offset of the exclusion box relative to this Transform.")]
    public Vector3 center = Vector3.zero;

    [Tooltip("Local dimensions of the exclusion box (multiplied by Transform scale).")]
    public Vector3 size = Vector3.one;

    [Tooltip("Uncheck ONLY if this exclusion box moves dynamically during gameplay (e.g. a moving vehicle).")]
    public bool staticDuringGameplay = true;

    [Tooltip(
        "If you attach this component to a regular Unity Cube for easy placement, automatically hides its MeshRenderer & Collider in Play Mode."
    )]
    public bool autoHideRendererAndColliderInPlayMode = true;

    [Tooltip("Show subtle cyan outline in Scene View even when not selected.")]
    public bool showWireframeWhenUnselected = true;

    private static readonly List<RainExclusionZone> ActiveZones = new(MaxZones);
    private static readonly Matrix4x4[] MatrixBuffer = new Matrix4x4[MaxZones];
    private static readonly int ExclusionCountID = Shader.PropertyToID("_RainExclusionCount");
    private static readonly int ExclusionMatricesID = Shader.PropertyToID("_RainExclusionWorldToLocal");
    private static bool gpuBufferDirty = true;

    public static int ActiveZoneCount => ActiveZones.Count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveZones.Clear();
        gpuBufferDirty = true;
    }

    private void OnEnable()
    {
        if (Application.isPlaying && autoHideRendererAndColliderInPlayMode)
        {
            if (TryGetComponent(out Renderer rend) && rend.enabled)
                rend.enabled = false;
            if (TryGetComponent(out Collider col) && col.enabled)
                col.enabled = false;
        }

        if (!ActiveZones.Contains(this))
            ActiveZones.Add(this);

        transform.hasChanged = false;
        MarkDirtyAndUpload();
    }

    private void OnDisable()
    {
        ActiveZones.Remove(this);
        MarkDirtyAndUpload();
    }

    private void OnValidate()
    {
        size.x = Mathf.Max(0.05f, size.x);
        size.y = Mathf.Max(0.05f, size.y);
        size.z = Mathf.Max(0.05f, size.z);
        MarkDirtyAndUpload();
    }

    private void LateUpdate()
    {
        // Zero per-frame CPU cost in Play Mode for static building boxes!
        if (Application.isPlaying && staticDuringGameplay)
        {
            if (gpuBufferDirty)
                UploadAllZonesToGPU();
            return;
        }

        if (transform.hasChanged)
        {
            transform.hasChanged = false;
            gpuBufferDirty = true;
        }

        if (gpuBufferDirty)
            UploadAllZonesToGPU();
    }

    public Matrix4x4 ComputeWorldToUnitBoxMatrix()
    {
        Vector3 safeSize = new(Mathf.Max(0.05f, size.x), Mathf.Max(0.05f, size.y), Mathf.Max(0.05f, size.z));

        // Unit box in local space is [-0.5 .. +0.5] on each axis
        Matrix4x4 localBoxToTransform = Matrix4x4.TRS(center, Quaternion.identity, safeSize);
        Matrix4x4 unitBoxToWorld = transform.localToWorldMatrix * localBoxToTransform;
        return unitBoxToWorld.inverse;
    }

    public static void MarkDirtyAndUpload()
    {
        gpuBufferDirty = true;
        UploadAllZonesToGPU();
    }

    public static void UploadAllZonesToGPU()
    {
        gpuBufferDirty = false;
        int count = 0;

        for (int i = 0; i < ActiveZones.Count && count < MaxZones; i++)
        {
            RainExclusionZone z = ActiveZones[i];
            if (!z || !z.isActiveAndEnabled)
                continue;

            // Guard against any previously saved oversized "RainZone_Trailer" (Trailer is the whole map container)
            if (
                z.gameObject.name == "RainZone_Trailer"
                && (z.size.x > MaxAutoFitDimension || z.size.z > MaxAutoFitDimension)
            )
                continue;

            MatrixBuffer[count++] = z.ComputeWorldToUnitBoxMatrix();
        }

        // Use SetGlobalFloat (NOT SetGlobalInt, which uploads float bits in Unity and mismatches HLSL `int` on DX11!)
        Shader.SetGlobalFloat(ExclusionCountID, count);
        if (count > 0)
            Shader.SetGlobalMatrixArray(ExclusionMatricesID, MatrixBuffer);
    }

    /// <summary>
    /// Automatically creates & fits oriented 3D RainExclusionZone boxes for Arena's indoor structures
    /// (House1, House2, Metal_Tower_Cabin, Tunnel, Trailer/Home_01).
    /// When forceRebuild is false, preserves any existing valid zones and repairs/adds any missing ones
    /// (including empty shells left without a RainExclusionZone component).
    /// </summary>
    public static GameObject EnsureArenaZonesExist(bool forceRebuild = false)
    {
        GameObject container = GameObject.Find("RainExclusionZones");
        if (!container)
        {
            container = new GameObject("RainExclusionZones");
            GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
            if (lightingGroup)
                container.transform.SetParent(lightingGroup.transform, false);
        }
        else if (forceRebuild)
        {
            for (int i = container.transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = container.transform.GetChild(i).gameObject;
                if (Application.isPlaying)
                    Destroy(child);
                else
                    DestroyImmediate(child);
            }
        }

        // Fit tight oriented 3D exclusion boxes to each enclosed indoor shelter shell in Arena.
        // All 5 targets have their own building-shell MeshRenderer/MeshCollider (includeChildren: false avoids
        // dragging in outdoor yard props like cars/lights/jump pads).
        // Slight horizontal inset (-0.08m) keeps outdoor rain visible right outside windows, while +0.25m vertical
        // roof padding stops angled wind-blown rain streaks from poking through ceilings/cabin roofs.
        EnsureFittedZone(
            container.transform,
            "House1",
            "RainZone_House1",
            new Vector3(-0.08f, 0.25f, -0.08f),
            forceRebuild
        );
        EnsureFittedZone(
            container.transform,
            "House2",
            "RainZone_House2",
            new Vector3(-0.08f, 0.25f, -0.08f),
            forceRebuild
        );
        EnsureFittedZone(
            container.transform,
            "Metal_Tower_Cabin",
            "RainZone_MetalTowerCabin",
            new Vector3(-0.06f, 0.35f, -0.06f),
            forceRebuild
        );
        EnsureFittedZone(
            container.transform,
            "Tunnel",
            "RainZone_Tunnel",
            new Vector3(-0.10f, 0.15f, -0.10f),
            forceRebuild
        );
        EnsureFittedZone(
            container.transform,
            "Trailer/Home_01",
            "RainZone_TrailerHome",
            new Vector3(-0.08f, 0.25f, -0.08f),
            forceRebuild
        );

        MarkDirtyAndUpload();
        return container;
    }

    private const float MaxAutoFitDimension = 26f;

    private static RainExclusionZone EnsureFittedZone(
        Transform parent,
        string targetObjectName,
        string zoneName,
        Vector3 sizePadding,
        bool forceRebuild
    )
    {
        Transform existingChild = parent.Find(zoneName);
        if (!forceRebuild && existingChild && existingChild.TryGetComponent(out RainExclusionZone existingZone))
        {
            // Keep user-adjusted or already-valid zone untouched
            Vector3 effSize = Vector3.Scale(existingZone.size, existingChild.lossyScale);
            if (
                Mathf.Abs(effSize.x) > 0.25f
                && Mathf.Abs(effSize.y) > 0.25f
                && Mathf.Abs(effSize.z) > 0.25f
                && Mathf.Abs(effSize.x) <= MaxAutoFitDimension
                && Mathf.Abs(effSize.z) <= MaxAutoFitDimension
            )
                return existingZone;
        }

        return TryCreateFittedZone(parent, targetObjectName, zoneName, sizePadding, includeChildren: false);
    }

    private static RainExclusionZone TryCreateFittedZone(
        Transform parent,
        string targetObjectName,
        string zoneName,
        Vector3 sizePadding,
        bool includeChildren
    )
    {
        GameObject target = GameObject.Find(targetObjectName);
        if (!target || !target.activeInHierarchy)
            return null;

        // If root (e.g. House1 / House2) is a container that also holds outdoor yard props (Car, etc.),
        // prefer its direct child shell mesh of the same name if root has no MeshRenderer itself.
        if (!targetObjectName.Contains("/") && !target.TryGetComponent<MeshRenderer>(out _))
        {
            Transform directShellChild = target.transform.Find(targetObjectName);
            if (directShellChild && directShellChild.TryGetComponent<MeshRenderer>(out _))
            {
                target = directShellChild.gameObject;
                includeChildren = false;
            }
        }

        if (
            !TryComputeOrientedLocalBounds(
                target.transform,
                includeChildren,
                out Vector3 localCenter,
                out Vector3 localSize
            )
        )
            return null;

        // Align rotation with the building's world rotation; put exact meter size into localScale with size=(1,1,1)
        Vector3 worldCenter = target.transform.TransformPoint(localCenter);
        Vector3 lossy = target.transform.lossyScale;
        Vector3 worldSize = new(
            Mathf.Max(0.5f, Mathf.Abs(localSize.x * lossy.x) + sizePadding.x),
            Mathf.Max(0.5f, Mathf.Abs(localSize.y * lossy.y) + sizePadding.y),
            Mathf.Max(0.5f, Mathf.Abs(localSize.z * lossy.z) + sizePadding.z)
        );

        // Safety guard BEFORE creating/reusing any GameObject so failed targets never leave empty shells!
        if (worldSize.x > MaxAutoFitDimension || worldSize.y > MaxAutoFitDimension || worldSize.z > MaxAutoFitDimension)
            return null;

        Transform existingChild = parent.Find(zoneName);
        GameObject zoneGo = existingChild ? existingChild.gameObject : new GameObject(zoneName);
        zoneGo.transform.SetParent(parent, false);

        zoneGo.transform.SetPositionAndRotation(worldCenter, target.transform.rotation);
        zoneGo.transform.localScale = worldSize;

        if (!zoneGo.TryGetComponent(out RainExclusionZone zone))
            zone = zoneGo.AddComponent<RainExclusionZone>();

        zone.center = Vector3.zero;
        zone.size = Vector3.one;
        zone.staticDuringGameplay = true;
        return zone;
    }

    private static bool TryComputeOrientedLocalBounds(
        Transform root,
        bool includeChildren,
        out Vector3 localCenter,
        out Vector3 localSize
    )
    {
        localCenter = Vector3.zero;
        localSize = Vector3.zero;

        if (!includeChildren)
        {
            // IMPORTANT: In Play Mode, Static Batching replaces MeshFilter.sharedMesh with
            // "Combined Mesh (root: scene)" spanning the entire map! Always skip combined meshes
            // and fall back to MeshCollider.sharedMesh or MeshRenderer.localBounds (never combined!).
            if (
                root.TryGetComponent(out MeshFilter mf)
                && mf.sharedMesh
                && !mf.sharedMesh.name.StartsWith("Combined Mesh")
            )
            {
                Bounds b = mf.sharedMesh.bounds;
                localCenter = b.center;
                localSize = b.size;
                return localSize.sqrMagnitude > 0.01f;
            }
            if (root.TryGetComponent(out MeshCollider mc) && mc.sharedMesh)
            {
                Bounds b = mc.sharedMesh.bounds;
                localCenter = b.center;
                localSize = b.size;
                return localSize.sqrMagnitude > 0.01f;
            }
            if (root.TryGetComponent(out MeshRenderer mr))
            {
                Bounds lb = mr.localBounds;
                if (lb.size.sqrMagnitude > 0.01f)
                {
                    localCenter = lb.center;
                    localSize = lb.size;
                    return true;
                }
            }
            if (root.TryGetComponent(out BoxCollider bc))
            {
                localCenter = bc.center;
                localSize = bc.size;
                return localSize.sqrMagnitude > 0.01f;
            }
            return false;
        }

        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(false);
        if (filters == null || filters.Length == 0)
            return false;

        Vector3 min = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool any = false;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter f = filters[i];
            if (!f)
                continue;
            if (f.TryGetComponent(out MeshRenderer mr) && !mr.enabled)
                continue;

            Bounds mb;
            if (f.sharedMesh && !f.sharedMesh.name.StartsWith("Combined Mesh"))
                mb = f.sharedMesh.bounds;
            else if (f.TryGetComponent(out MeshCollider childMc) && childMc.sharedMesh)
                mb = childMc.sharedMesh.bounds;
            else if (mr && mr.localBounds.size.sqrMagnitude > 0.01f)
                mb = mr.localBounds;
            else
                continue;

            Vector3 c = mb.center;
            Vector3 e = mb.extents;

            // Transform all 8 corners of each child mesh AABB into `root` local space for a fast, exact OBB!
            for (int cx = -1; cx <= 1; cx += 2)
            {
                for (int cy = -1; cy <= 1; cy += 2)
                {
                    for (int cz = -1; cz <= 1; cz += 2)
                    {
                        Vector3 cornerLocal = c + new Vector3(e.x * cx, e.y * cy, e.z * cz);
                        Vector3 cornerWorld = f.transform.TransformPoint(cornerLocal);
                        Vector3 cornerInRoot = root.InverseTransformPoint(cornerWorld);
                        min = Vector3.Min(min, cornerInRoot);
                        max = Vector3.Max(max, cornerInRoot);
                        any = true;
                    }
                }
            }
        }

        if (!any)
            return false;

        localCenter = (min + max) * 0.5f;
        localSize = max - min;
        return localSize.sqrMagnitude > 0.01f;
    }

    private void OnDrawGizmos()
    {
        if (!showWireframeWhenUnselected)
            return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.15f, 0.88f, 1.0f, 0.35f);
        Gizmos.DrawWireCube(center, size);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.10f, 0.85f, 1.0f, 0.16f);
        Gizmos.DrawCube(center, size);
        Gizmos.color = new Color(0.25f, 0.96f, 1.0f, 0.95f);
        Gizmos.DrawWireCube(center, size);
    }
}
