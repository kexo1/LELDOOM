using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Zero-GC hardware GPU-instanced renderer for Unity Terrain trees.
/// Replaces Unity Terrain's native tree draw path (which breaks batching under URP SRP Batcher)
/// with Graphics.RenderMeshInstanced batches (up to 1023 trees per draw call), while keeping
/// TerrainCollider tree colliders and Terrain Brush editing 100% intact.
/// </summary>
[NoAutoStaticsCleanup]
public class PsxInstancedTreeRenderer : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;

    [Header("Target Terrain (Auto-detected if empty)")]
    [SerializeField]
    private Terrain targetTerrain;

    [Header("Culling & LOD")]
    [Tooltip("Maximum draw distance for trees (clamped to Camera farClipPlane + 15m).")]
    [SerializeField]
    private float maxTreeDistance = 155f;

    [Tooltip(
        "Extra safety padding (meters) around each tree's directional shadow projection volume so long low-angle shadows never pop under the player."
    )]
    [SerializeField]
    private float shadowBoundsPadding = 4f;

    [Tooltip(
        "Cast tree shadows using the lowest 3D LOD mesh (merges on-screen + off-screen shadows into 1 batch per tree type, cutting ~75% of tree shadow cost)."
    )]
    [SerializeField]
    private bool useLowestLodForShadows = true;

    [Header("Live Diagnostics (Read-Only)")]
    [SerializeField]
    private int totalTreeCount;

    [SerializeField]
    private int visibleTreeCount;

    [SerializeField]
    private int offscreenShadowTreeCount;

    [SerializeField]
    private int submittedDrawCalls;

    private struct TreeData
    {
        public Matrix4x4 matrix;
        public Vector3 sphereCenter;
        public float sphereRadius;
        public Vector3 shadowCenter;
        public float shadowRadius;
        public float worldLodSize;
        public int prototypeIndex;
    }

    private sealed class LodBatchData
    {
        public Mesh mesh;
        public Material[] materials;
        public float screenRelativeHeight;
        public readonly List<Matrix4x4> visibleLit = new(256);
        public readonly List<Matrix4x4> shadowCasters = new(256);
    }

    private sealed class PrototypeData
    {
        public LodBatchData[] lods;
        public float baseLodSize;
        public Vector3 localSphereCenter;
        public float localSphereRadius;
        public int layer;
    }

    private static bool hookRegistered;

    private TreeData[] trees;
    private PrototypeData[] prototypes;
    private readonly Plane[] frustumPlanes = new Plane[6];
    private readonly Matrix4x4[] submitBuffer = new Matrix4x4[MaxInstancesPerBatch];

    private Bounds terrainWorldBounds;
    private float savedTerrainTreeDistance = -1f;
    private bool tookOverTerrain;
    private Camera cachedCamera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        if (hookRegistered)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            hookRegistered = false;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!hookRegistered)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            hookRegistered = true;
        }

        EnsureInstanceForActiveTerrain();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureInstanceForActiveTerrain();
    }

    private static void EnsureInstanceForActiveTerrain()
    {
        Terrain terrain = Terrain.activeTerrain;
        if (!terrain || !terrain.terrainData || terrain.terrainData.treeInstanceCount == 0)
            return;

        if (FindAnyObjectByType<PsxInstancedTreeRenderer>() != null)
            return;

        GameObject go = new("PsxInstancedTreeRenderer");
        GameObject envGroup = GameObject.Find("--- ENVIRONMENT ---");
        if (envGroup)
            go.transform.SetParent(envGroup.transform, false);

        var renderer = go.AddComponent<PsxInstancedTreeRenderer>();
        renderer.targetTerrain = terrain;
    }

    private void OnEnable()
    {
        if (!Application.isPlaying)
            return;
        RebuildFromTerrain();
    }

    private void OnDisable()
    {
        RestoreTerrainTreeDrawing();
    }

    private void OnDestroy()
    {
        RestoreTerrainTreeDrawing();
    }

    public void RebuildFromTerrain()
    {
        RestoreTerrainTreeDrawing();

        if (!targetTerrain)
            targetTerrain = Terrain.activeTerrain;

        if (!targetTerrain || !targetTerrain.terrainData)
            return;

        TerrainData td = targetTerrain.terrainData;
        TreePrototype[] treeProtos = td.treePrototypes;
        TreeInstance[] instances = td.treeInstances;

        if (treeProtos == null || treeProtos.Length == 0 || instances == null || instances.Length == 0)
            return;

        prototypes = new PrototypeData[treeProtos.Length];
        for (int p = 0; p < treeProtos.Length; p++)
        {
            prototypes[p] = BuildPrototypeData(treeProtos[p].prefab);
        }

        Vector3 terrainPos = targetTerrain.transform.position;
        Vector3 terrainSize = td.size;
        terrainWorldBounds = new Bounds(terrainPos + terrainSize * 0.5f, terrainSize + new Vector3(60f, 80f, 60f));

        // Resolve main shadow-casting Directional Light once to precompute exact directional shadow volumes
        Vector3 lightDir = new Vector3(0.28f, -0.53f, -0.80f).normalized;
        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < sceneLights.Length; i++)
        {
            Light l = sceneLights[i];
            if (l && l.enabled && l.type == LightType.Directional && l.shadows != LightShadows.None)
            {
                lightDir = l.transform.forward;
                break;
            }
        }
        float invLightDown = Mathf.Clamp(1f / Mathf.Max(0.15f, -lightDir.y), 1f, 4.5f);

        List<TreeData> validTrees = new(instances.Length);
        for (int i = 0; i < instances.Length; i++)
        {
            TreeInstance inst = instances[i];
            int pIdx = inst.prototypeIndex;
            if (pIdx < 0 || pIdx >= prototypes.Length || prototypes[pIdx] == null)
                continue;

            PrototypeData proto = prototypes[pIdx];
            Vector3 worldPos = new(
                terrainPos.x + inst.position.x * terrainSize.x,
                terrainPos.y + inst.position.y * terrainSize.y,
                terrainPos.z + inst.position.z * terrainSize.z
            );

            Quaternion rot = Quaternion.Euler(0f, inst.rotation * Mathf.Rad2Deg, 0f);
            Vector3 scale = new(inst.widthScale, inst.heightScale, inst.widthScale);
            Matrix4x4 mtx = Matrix4x4.TRS(worldPos, rot, scale);

            float maxScale = Mathf.Max(Mathf.Abs(inst.widthScale), Mathf.Abs(inst.heightScale));
            Vector3 centerWS = mtx.MultiplyPoint3x4(proto.localSphereCenter);
            float radiusWS = proto.localSphereRadius * maxScale;

            // Project tree top along moonlight ray so long shadows behind the camera NEVER pop under the player,
            // while off-screen trees whose shadows fall away from the camera are tightly culled!
            float approxTreeHeight = Mathf.Max(4f, (centerWS.y - worldPos.y) + radiusWS);
            Vector3 shadowExtrusion = lightDir * (approxTreeHeight * invLightDown);
            Vector3 shadowCenterWS = centerWS + shadowExtrusion * 0.5f;
            float shadowRadiusWS = radiusWS + shadowExtrusion.magnitude * 0.5f + shadowBoundsPadding;

            validTrees.Add(
                new TreeData
                {
                    matrix = mtx,
                    sphereCenter = centerWS,
                    sphereRadius = radiusWS,
                    shadowCenter = shadowCenterWS,
                    shadowRadius = shadowRadiusWS,
                    worldLodSize = proto.baseLodSize * maxScale,
                    prototypeIndex = pIdx,
                }
            );
        }

        trees = validTrees.ToArray();
        totalTreeCount = trees.Length;

        if (totalTreeCount > 0)
        {
            savedTerrainTreeDistance = targetTerrain.treeDistance;
            if (savedTerrainTreeDistance > 1f)
                maxTreeDistance = savedTerrainTreeDistance;

            // Disable Unity Terrain's built-in tree draw path while keeping TerrainCollider tree colliders active.
            targetTerrain.treeDistance = 0f;
            tookOverTerrain = true;
        }
    }

    private void RestoreTerrainTreeDrawing()
    {
        if (tookOverTerrain && targetTerrain && savedTerrainTreeDistance >= 0f)
        {
            targetTerrain.treeDistance = savedTerrainTreeDistance;
        }
        tookOverTerrain = false;
    }

    private static PrototypeData BuildPrototypeData(GameObject prefab)
    {
        if (!prefab)
            return null;

        List<LodBatchData> lodList = new(4);
        Bounds combinedLocalBounds = new(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        float lodSize = 15f;

        if (prefab.TryGetComponent(out LODGroup lodGroup))
        {
            lodSize = Mathf.Max(1f, lodGroup.size);
            LOD[] lods = lodGroup.GetLODs();
            for (int i = 0; i < lods.Length; i++)
            {
                if (lods[i].renderers == null || lods[i].renderers.Length == 0)
                    continue;
                MeshRenderer mr = lods[i].renderers[0] as MeshRenderer;
                if (!mr || !mr.TryGetComponent(out MeshFilter mf) || !mf.sharedMesh)
                    continue;

                Material[] mats = PrepareInstancedMaterials(mr.sharedMaterials);
                if (mats == null || mats.Length == 0)
                    continue;

                lodList.Add(
                    new LodBatchData
                    {
                        mesh = mf.sharedMesh,
                        materials = mats,
                        screenRelativeHeight = lods[i].screenRelativeTransitionHeight,
                    }
                );

                Bounds mb = mf.sharedMesh.bounds;
                if (!hasBounds)
                {
                    combinedLocalBounds = mb;
                    hasBounds = true;
                }
                else
                    combinedLocalBounds.Encapsulate(mb);
            }
        }
        else if (
            prefab.TryGetComponent(out MeshRenderer singleMr)
            && prefab.TryGetComponent(out MeshFilter singleMf)
            && singleMf.sharedMesh
        )
        {
            Material[] mats = PrepareInstancedMaterials(singleMr.sharedMaterials);
            if (mats != null && mats.Length > 0)
            {
                lodList.Add(
                    new LodBatchData
                    {
                        mesh = singleMf.sharedMesh,
                        materials = mats,
                        screenRelativeHeight = 0.01f,
                    }
                );
                combinedLocalBounds = singleMf.sharedMesh.bounds;
                hasBounds = true;
                lodSize = Mathf.Max(1f, combinedLocalBounds.size.magnitude);
            }
        }

        if (lodList.Count == 0)
            return null;

        return new PrototypeData
        {
            lods = lodList.ToArray(),
            baseLodSize = lodSize,
            localSphereCenter = hasBounds ? combinedLocalBounds.center : new Vector3(0f, lodSize * 0.5f, 0f),
            localSphereRadius = hasBounds ? combinedLocalBounds.extents.magnitude : lodSize * 0.55f,
            layer = prefab.layer,
        };
    }

    private static Material[] PrepareInstancedMaterials(Material[] sharedMaterials)
    {
        if (sharedMaterials == null || sharedMaterials.Length == 0)
            return null;
        Material[] result = new Material[sharedMaterials.Length];
        for (int i = 0; i < sharedMaterials.Length; i++)
        {
            Material m = sharedMaterials[i];
            if (m && !m.enableInstancing)
                m.enableInstancing = true;
            result[i] = m;
        }
        return result;
    }

    private void LateUpdate()
    {
        if (!tookOverTerrain || trees == null || trees.Length == 0 || prototypes == null)
            return;

        if (!cachedCamera)
            cachedCamera = SceneCache.PlayerCamera ? SceneCache.PlayerCamera : Camera.main;

        if (!cachedCamera)
            return;

        // Clear per-frame batch lists (zero GC allocations)
        for (int p = 0; p < prototypes.Length; p++)
        {
            PrototypeData proto = prototypes[p];
            if (proto == null)
                continue;
            for (int l = 0; l < proto.lods.Length; l++)
            {
                proto.lods[l].visibleLit.Clear();
                proto.lods[l].shadowCasters.Clear();
            }
        }

        GeometryUtility.CalculateFrustumPlanes(cachedCamera, frustumPlanes);

        Vector3 camPos = cachedCamera.transform.position;
        float effectiveMaxDist = Mathf.Min(maxTreeDistance, cachedCamera.farClipPlane + 15f);
        float maxDistSq = effectiveMaxDist * effectiveMaxDist;

        // Read live URP shadow settings so Low/Medium (shadows off) skip all shadow-only tree draws!
        bool shadowsEnabled = false;
        float shadowDist = 0f;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            shadowsEnabled = urp.supportsMainLightShadows && urp.shadowDistance > 1f;
            shadowDist = urp.shadowDistance;
        }
        float shadowDistSq = shadowsEnabled ? (shadowDist + 8f) * (shadowDist + 8f) : 0f;

        float halfFovTan = Mathf.Tan(cachedCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float lodScaleFactor = QualitySettings.lodBias / Mathf.Max(0.001f, 2f * halfFovTan);

        int visCount = 0;
        int offShadowCount = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly TreeData tree = ref trees[i];

            float dx = tree.sphereCenter.x - camPos.x;
            float dy = tree.sphereCenter.y - camPos.y;
            float dz = tree.sphereCenter.z - camPos.z;
            float distSq = dx * dx + dy * dy + dz * dz;

            if (distSq > maxDistSq)
                continue;

            PrototypeData proto = prototypes[tree.prototypeIndex];
            LodBatchData[] lods = proto.lods;
            int shadowLodIdx = useLowestLodForShadows ? lods.Length - 1 : 0;

            bool inFrustum = TestSphereFrustum(tree.sphereCenter, tree.sphereRadius);
            if (inFrustum)
            {
                float dist = Mathf.Max(1f, Mathf.Sqrt(distSq));
                float relHeight = (tree.worldLodSize * lodScaleFactor) / dist;
                int lodIdx = SelectLodIndex(lods, relHeight);
                if (lodIdx < 0)
                    continue;

                lods[lodIdx].visibleLit.Add(tree.matrix);
                if (shadowsEnabled && distSq <= shadowDistSq)
                {
                    int sLod = useLowestLodForShadows ? shadowLodIdx : lodIdx;
                    lods[sLod].shadowCasters.Add(tree.matrix);
                }

                visCount++;
            }
            else if (shadowsEnabled && distSq <= shadowDistSq)
            {
                // Test the tree's precomputed directional shadow projection volume against the camera frustum.
                // Prevents long moonlight shadows from popping under the player while culling trees whose shadows fall away.
                if (TestSphereFrustum(tree.shadowCenter, tree.shadowRadius))
                {
                    lods[shadowLodIdx].shadowCasters.Add(tree.matrix);
                    offShadowCount++;
                }
            }
        }

        visibleTreeCount = visCount;
        offscreenShadowTreeCount = offShadowCount;

        int drawCalls = 0;
        for (int p = 0; p < prototypes.Length; p++)
        {
            PrototypeData proto = prototypes[p];
            if (proto == null)
                continue;

            for (int l = 0; l < proto.lods.Length; l++)
            {
                LodBatchData lod = proto.lods[l];
                if (lod.visibleLit.Count > 0)
                    drawCalls += SubmitBatches(
                        lod.mesh,
                        lod.materials,
                        proto.layer,
                        lod.visibleLit,
                        ShadowCastingMode.Off
                    );

                if (lod.shadowCasters.Count > 0)
                    drawCalls += SubmitBatches(
                        lod.mesh,
                        lod.materials,
                        proto.layer,
                        lod.shadowCasters,
                        ShadowCastingMode.ShadowsOnly
                    );
            }
        }

        submittedDrawCalls = drawCalls;
    }

    private bool TestSphereFrustum(Vector3 center, float radius)
    {
        for (int i = 0; i < 6; i++)
        {
            if (frustumPlanes[i].GetDistanceToPoint(center) < -radius)
                return false;
        }
        return true;
    }

    private static int SelectLodIndex(LodBatchData[] lods, float relHeight)
    {
        for (int i = 0; i < lods.Length; i++)
        {
            if (relHeight >= lods[i].screenRelativeHeight)
                return i;
        }
        return -1;
    }

    private int SubmitBatches(
        Mesh mesh,
        Material[] materials,
        int layer,
        List<Matrix4x4> matrices,
        ShadowCastingMode shadowMode
    )
    {
        int total = matrices.Count;
        int subMeshCount = Mathf.Min(mesh.subMeshCount, materials.Length);
        int calls = 0;

        for (int offset = 0; offset < total; offset += MaxInstancesPerBatch)
        {
            int count = Mathf.Min(MaxInstancesPerBatch, total - offset);
            matrices.CopyTo(offset, submitBuffer, 0, count);

            for (int sub = 0; sub < subMeshCount; sub++)
            {
                Material mat = materials[sub];
                if (!mat)
                    continue;

                RenderParams rp = new(mat)
                {
                    layer = layer,
                    shadowCastingMode = shadowMode,
                    receiveShadows = shadowMode != ShadowCastingMode.ShadowsOnly,
                    lightProbeUsage = LightProbeUsage.Off,
                    reflectionProbeUsage = ReflectionProbeUsage.Off,
                    worldBounds = terrainWorldBounds,
                };

                Graphics.RenderMeshInstanced(rp, mesh, sub, submitBuffer, count);
                calls++;
            }
        }

        return calls;
    }
}
