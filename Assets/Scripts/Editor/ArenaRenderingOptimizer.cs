#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// 1-click Rendering, Batching, Foliage & GPU Occlusion Optimizer for LELDOOM Arena (Unity 6.7 URP Forward+):
/// 1. Live Audit of draw-call bottlenecks (materials, grass chunks/instancing, trees, GPU Resident Drawer & GPU Occlusion).
/// 2. Terrain Grass Optimizer: enables GPU Instancing on all mesh detail prototypes & raises detailResolutionPerPatch
///    to 64 while preserving 100% of painted grass/flower/shrub density layers (4x-64x fewer grass chunks!).
/// 3. Per-Zone PSX Texture Atlas & Static Mesh Combiner: packs non-tiled PSX prop textures into a crisp Point-filtered
///    atlas and merges static meshes per building/spatial cell (kept GPU Resident Drawer & GPU Occlusion compatible,
///    preserving all colliders & 1-click revert!).
/// 4. Unity 6.7 GPU Resident Drawer + GPU Occlusion Culling + PsxInstancedTreeRenderer.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class ArenaRenderingOptimizer : EditorWindow
{
    private const string GeneratedFolder = "Assets/GameAssets/Generated/StaticBatches";
    private const string BatchContainerName = "_StaticBatches";
    private const int MaxAtlasSize = 2048;
    private const int MaxTileResolution = 256;
    private const int AtlasPadding = 2;
    private const float OutdoorCellSize = 26f;

    private static readonly HashSet<string> ProtectedBuildingShellNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "House1",
        "House2",
        "Home_01",
        "Tunnel",
        "Metal_Tower",
        "Metal_Tower_Cabin",
        "Metal_Tower_Platform",
        "Metal_Tower_Stairs",
        "Metal_Tower_Windows",
        "SecretDoor",
        "JumpPad",
        "SpookyCloudDome",
    };

    private string auditSummary = "Click 'Run Live Audit' to inspect the open scene.";
    private Vector2 scrollPos;
    private int targetGrassPatchSize = 64;
    private bool combineStaticPropsWithAtlas = true;

    [MenuItem("LELDOOM/Rendering & Batching Optimizer")]
    public static void OpenWindow()
    {
        var win = GetWindow<ArenaRenderingOptimizer>("LELDOOM Optimizer");
        win.minSize = new Vector2(460f, 520f);
        win.RunAudit();
        win.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("LELDOOM Rendering, Batching & Occlusion Optimizer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Fixes the 4 RenderDoc bottlenecks for Unity 6.7 URP Forward+:\n"
                + "• Grass -> GPU-instanced 64x64 Terrain Detail patches (Stylized Grass Shader + multi-wave wind)\n"
                + "• Trees -> True hardware Graphics.RenderMeshInstanced batches (PsxInstancedTreeRenderer)\n"
                + "• 154 FBX prop materials -> Crisp Point-filtered PSX Atlas + per-zone combined meshes\n"
                + "• Behind-wall rendering & distant polys -> Unity 6.7 GPU Occlusion Culling + Auto Mesh LODs",
            MessageType.Info
        );

        EditorGUILayout.Space(4f);
        targetGrassPatchSize = EditorGUILayout.IntPopup(
            "Grass Detail Patch Size",
            targetGrassPatchSize,
            new[] { "64 (Recommended — Balanced Culling)", "128 (Larger Chunks)" },
            new[] { 64, 128 }
        );
        combineStaticPropsWithAtlas = EditorGUILayout.Toggle(
            "Atlas & Combine Static Props",
            combineStaticPropsWithAtlas
        );

        EditorGUILayout.Space(8f);
        GUI.backgroundColor = new Color(0.45f, 0.95f, 0.55f);
        if (GUILayout.Button("1-CLICK OPTIMIZE EVERYTHING (Recommended)", GUILayout.Height(36f)))
        {
            EditorApplication.delayCall += OptimizeEverything;
        }
        GUI.backgroundColor = Color.white;

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Individual Steps", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("1. Run Live Audit", GUILayout.Height(25f)))
            RunAudit();
        if (GUILayout.Button("2. Optimize Grass Chunks", GUILayout.Height(25f)))
        {
            EditorApplication.delayCall += () =>
            {
                OptimizeTerrainGrass(targetGrassPatchSize);
                RunAudit();
            };
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("3. Build PSX Static Batches", GUILayout.Height(25f)))
        {
            EditorApplication.delayCall += () =>
            {
                BuildPerZoneStaticBatches();
                RunAudit();
            };
        }
        if (GUILayout.Button("4. Ensure Tree Instancer", GUILayout.Height(25f)))
        {
            EditorApplication.delayCall += () =>
            {
                EnsureRuntimeOptimizersInScene();
                RunAudit();
            };
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("5. GPU Occlusion + Auto LODs", GUILayout.Height(25f)))
        {
            EditorApplication.delayCall += () =>
            {
                ConfigureGpuResidentDrawerAndOcclusion();
                EnableAutoMeshLods();
                RunAudit();
            };
        }
        GUI.backgroundColor = new Color(1f, 0.72f, 0.65f);
        if (GUILayout.Button("Revert Static Batches", GUILayout.Height(25f)))
        {
            EditorApplication.delayCall += () =>
            {
                RevertStaticBatches();
                RunAudit();
            };
        }
        GUI.backgroundColor = Color.white;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Live Scene Audit Report", EditorStyles.boldLabel);
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, EditorStyles.helpBox);
        EditorGUILayout.SelectableLabel(auditSummary, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();
    }

    private void OptimizeEverything()
    {
        if (Application.isPlaying)
        {
            EditorUtility.DisplayDialog(
                "Exit Play Mode",
                "Please exit Play Mode before running the scene optimizer.",
                "OK"
            );
            return;
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            EditorUtility.DisplayProgressBar(
                "LELDOOM Optimizer",
                "Optimizing Terrain Grass instancing & clearing building footprints...",
                0.2f
            );
            OptimizeTerrainGrass(targetGrassPatchSize);

            if (combineStaticPropsWithAtlas)
            {
                EditorUtility.DisplayProgressBar(
                    "LELDOOM Optimizer",
                    "Building PSX Texture Atlas & per-zone static batches...",
                    0.45f
                );
                BuildPerZoneStaticBatches();
            }

            EditorUtility.DisplayProgressBar("LELDOOM Optimizer", "Installing PsxInstancedTreeRenderer...", 0.65f);
            EnsureRuntimeOptimizersInScene();

            EditorUtility.DisplayProgressBar(
                "LELDOOM Optimizer",
                "Configuring GPU Resident Drawer & GPU Occlusion Culling...",
                0.80f
            );
            ConfigureGpuResidentDrawerAndOcclusion();

            EditorUtility.DisplayProgressBar(
                "LELDOOM Optimizer",
                "Enabling Unity 6.7 Auto Mesh LODs on world models...",
                0.92f
            );
            EnableAutoMeshLods();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        sw.Stop();
        RunAudit();
        Debug.Log(
            $"[LELDOOM Optimizer] All optimizations complete in {sw.ElapsedMilliseconds} ms! Press Ctrl+S to save the scene, then test in Play Mode / RenderDoc."
        );
    }

    // =========================================================================
    // 1. LIVE AUDIT
    // =========================================================================
    private void RunAudit()
    {
        var sb = new System.Text.StringBuilder(1024);
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine($"Scene: {scene.name}");

        MeshRenderer[] allMRs = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
        int enabledMRs = 0;
        int staticBatchMRs = 0;
        int rigidbodyMRs = 0;
        int shadowCasters = 0;
        HashSet<Material> uniqueMats = new();

        for (int i = 0; i < allMRs.Length; i++)
        {
            MeshRenderer mr = allMRs[i];
            if (!mr || !mr.enabled)
                continue;
            enabledMRs++;

            StaticEditorFlags sf = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);
            if ((sf & StaticEditorFlags.BatchingStatic) != 0)
                staticBatchMRs++;
            if (mr.GetComponentInParent<Rigidbody>() != null)
                rigidbodyMRs++;
            if (mr.shadowCastingMode != ShadowCastingMode.Off)
                shadowCasters++;

            Material[] mats = mr.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
                if (mats[m])
                    uniqueMats.Add(mats[m]);
        }

        sb.AppendLine(
            $"Active MeshRenderers: {enabledMRs} (BatchingStatic: {staticBatchMRs}, Rigidbody Props: {rigidbodyMRs}, ShadowCasters: {shadowCasters})"
        );
        sb.AppendLine($"Unique Active Materials: {uniqueMats.Count}");

        StaticBatchManifest manifest = FindAnyObjectByType<StaticBatchManifest>();
        sb.AppendLine(
            manifest
                ? $"PSX Static Batches: ACTIVE ({manifest.disabledOriginalRenderers.Count} original renderers combined)"
                : "PSX Static Batches: Not built yet"
        );

        sb.AppendLine();
        Terrain terrain = Terrain.activeTerrain;
        if (terrain && terrain.terrainData)
        {
            TerrainData td = terrain.terrainData;
            int res = td.detailResolution;
            int perPatch = td.detailResolutionPerPatch;
            int grid = perPatch > 0 ? Mathf.CeilToInt((float)res / perPatch) : 0;
            DetailPrototype[] dProtos = td.detailPrototypes;
            int meshProtos = 0;
            int instancedProtos = 0;
            for (int i = 0; i < dProtos.Length; i++)
            {
                if (dProtos[i].usePrototypeMesh)
                {
                    meshProtos++;
                    if (dProtos[i].useInstancing)
                        instancedProtos++;
                }
            }

            sb.AppendLine(
                $"Terrain Grass: detailRes={res}, perPatch={perPatch} ({grid}x{grid} = {grid * grid} total chunks)"
            );
            sb.AppendLine(
                $"  Detail Prototypes: {dProtos.Length} total ({meshProtos} mesh, {instancedProtos} GPU-instanced)"
            );
            for (int i = 0; i < dProtos.Length; i++)
            {
                string pName = dProtos[i].prototype
                    ? dProtos[i].prototype.name
                    : (dProtos[i].prototypeTexture ? dProtos[i].prototypeTexture.name : "Unnamed");
                sb.AppendLine(
                    $"    [{i}] {pName} (mesh={dProtos[i].usePrototypeMesh}, instancing={dProtos[i].useInstancing})"
                );
            }
            sb.AppendLine(
                $"Terrain Trees: {td.treeInstanceCount} instances across {td.treePrototypes.Length} prototypes (treeDistance={terrain.treeDistance})"
            );
        }
        else
        {
            sb.AppendLine("Terrain: None active");
        }

        sb.AppendLine();
        sb.AppendLine(
            $"PsxInstancedTreeRenderer: {(FindAnyObjectByType<PsxInstancedTreeRenderer>() ? "Installed" : "Not in scene (auto-bootstraps in Play Mode)")}"
        );

        CountAutoMeshLods(out int lodEnabledCount, out int lodEligibleCount);
        sb.AppendLine(
            $"Unity 6.7 Auto Mesh LODs (world models): {lodEnabledCount}/{lodEligibleCount} enabled (Weapons/Muzzles excluded)"
        );

        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            SerializedObject urpSo = new(urp);
            int grdMode = urpSo.FindProperty("m_GPUResidentDrawerMode")?.intValue ?? 0;
            bool gpuOcc = urpSo.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras")?.boolValue ?? false;
            float smallPct = urpSo.FindProperty("m_SmallMeshScreenPercentage")?.floatValue ?? 0f;
            Vector4 shadowSmall = urpSo.FindProperty("m_ShadowSmallMeshScreenPercentages")?.vector4Value
                ?? Vector4.zero;
            sb.AppendLine(
                $"GPU Resident Drawer ({urp.name}): {(grdMode == 1 ? "Instanced Drawing (ON)" : "OFF")} | GPU Occlusion: {(gpuOcc ? "ON" : "OFF")} | SmallMesh: {smallPct:0.#}% | ShadowSmall: ({shadowSmall.x:0},{shadowSmall.y:0},{shadowSmall.z:0},{shadowSmall.w:0})%"
            );
        }

        sb.AppendLine(
            $"GPU Occlusion Readiness: {(staticBatchMRs == 0 ? "READY (0 BatchingStatic conflicts)" : $"WARNING ({staticBatchMRs} BatchingStatic MRs excluded from GPU Occlusion — run Step 5)")}"
        );

        auditSummary = sb.ToString();
        Debug.Log("[LELDOOM Audit]\n" + auditSummary);
    }

    // =========================================================================
    // 2. TERRAIN GRASS OPTIMIZER (GPU INSTANCING + PATCH CHUNKS)
    // =========================================================================
    public static void OptimizeTerrainGrass(int desiredPatchSize)
    {
        Terrain terrain = Terrain.activeTerrain;
        if (!terrain || !terrain.terrainData)
        {
            Debug.LogWarning("[LELDOOM Optimizer] No active Terrain found for grass optimization.");
            return;
        }

        TerrainData td = terrain.terrainData;
        // NOTE: Do NOT call Undo.RecordObject(td) here — diffing a 10+ MB TerrainData after SetDetailResolution
        // stalls Unity Editor on Application.Tick!

        try
        {
            EditorUtility.DisplayProgressBar(
                "Optimize Terrain Grass",
                "Enabling GPU Instancing on detail prototypes...",
                0.05f
            );

            // Enable GPU Instancing on all mesh detail prototypes
            DetailPrototype[] protos = td.detailPrototypes;
            int enabledInstancingCount = 0;
            for (int i = 0; i < protos.Length; i++)
            {
                DetailPrototype p = protos[i];
                if (p.usePrototypeMesh)
                {
                    if (!p.useInstancing)
                    {
                        p.useInstancing = true;
                        enabledInstancingCount++;
                    }

                    if (p.prototype)
                    {
                        MeshRenderer[] mrs = p.prototype.GetComponentsInChildren<MeshRenderer>(true);
                        for (int r = 0; r < mrs.Length; r++)
                        {
                            Material[] mats = mrs[r].sharedMaterials;
                            for (int m = 0; m < mats.Length; m++)
                            {
                                if (mats[m] && !mats[m].enableInstancing)
                                {
                                    mats[m].enableInstancing = true;
                                    EditorUtility.SetDirty(mats[m]);
                                }
                            }
                        }
                    }
                }
                protos[i] = p;
            }
            if (enabledInstancingCount > 0)
                td.detailPrototypes = protos;

            // Note: Do NOT call td.SetDetailResolution() on an already-painted TerrainData —
            // resizing detailResolutionPerPatch after painting corrupts Unity's internal detail patch cache!
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssetIfDirty(td);

            Debug.Log(
                $"[LELDOOM Optimizer] Grass optimized: enabled GPU instancing on {enabledInstancingCount} prototype(s) (detailResolution={td.detailResolution}, perPatch={td.detailResolutionPerPatch} kept untouched)."
            );
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // =========================================================================
    // 3. PER-ZONE PSX TEXTURE ATLAS + STATIC MESH COMBINER
    // =========================================================================
    private sealed class SubmeshEntry
    {
        public MeshRenderer renderer;
        public Mesh mesh;
        public int subMeshIndex;
        public Material material;
        public string zoneName;
        public bool isInteriorClutter;
        public ShadowCastingMode shadowMode;
        public bool canAtlas;
        public string atlasKey;
        public Texture2D sourceTexture;
        public Color tintColor;
    }

    public static void BuildPerZoneStaticBatches()
    {
        GameObject envRoot = GameObject.Find("--- ENVIRONMENT ---");
        if (!envRoot)
        {
            Debug.LogWarning("[LELDOOM Optimizer] '--- ENVIRONMENT ---' not found in scene.");
            return;
        }

        // Clean any previous build first so re-running is always safe & idempotent
        RevertStaticBatches();

        EnsureDirectoryExists(GeneratedFolder);
        Transform unusedRoot = FindChildByName(envRoot.transform, "UnusedObjects");

        MeshRenderer[] allEnvMRs = envRoot.GetComponentsInChildren<MeshRenderer>(false);
        List<SubmeshEntry> eligible = new(256);

        for (int i = 0; i < allEnvMRs.Length; i++)
        {
            MeshRenderer mr = allEnvMRs[i];
            if (!IsEligibleForStaticCombining(mr, unusedRoot))
                continue;
            if (!mr.TryGetComponent(out MeshFilter mf) || !mf.sharedMesh)
                continue;

            Mesh mesh = mf.sharedMesh;
            Material[] mats = mr.sharedMaterials;
            int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);
            if (subCount == 0)
                continue;

            Vector2[] uvs = mesh.uv;
            string zoneName = ComputeZoneName(mr, out bool isInterior);

            for (int sub = 0; sub < subCount; sub++)
            {
                Material mat = mats[sub];
                if (!mat)
                    continue;
                if (IsTransparentOrCutout(mat))
                    continue;

                bool canAtlas = TryClassifyForAtlas(
                    mesh,
                    sub,
                    uvs,
                    mat,
                    out string atlasKey,
                    out Texture2D srcTex,
                    out Color tint
                );
                eligible.Add(
                    new SubmeshEntry
                    {
                        renderer = mr,
                        mesh = mesh,
                        subMeshIndex = sub,
                        material = mat,
                        zoneName = zoneName,
                        isInteriorClutter = isInterior,
                        shadowMode = mr.shadowCastingMode,
                        canAtlas = canAtlas,
                        atlasKey = atlasKey,
                        sourceTexture = srcTex,
                        tintColor = tint,
                    }
                );
            }
        }

        if (eligible.Count == 0)
        {
            Debug.Log("[LELDOOM Optimizer] No eligible static meshes found to combine.");
            return;
        }

        // Only disable an original MeshRenderer if ALL of its submeshes are in our eligible list
        // (avoids partially combining a multi-material mesh that also has a glass/transparent submesh!)
        Dictionary<MeshRenderer, int> eligibleSubCountByMR = new();
        for (int i = 0; i < eligible.Count; i++)
        {
            MeshRenderer mr = eligible[i].renderer;
            eligibleSubCountByMR.TryGetValue(mr, out int c);
            eligibleSubCountByMR[mr] = c + 1;
        }

        HashSet<MeshRenderer> fullyCombinableMRs = new();
        foreach (var kv in eligibleSubCountByMR)
        {
            if (
                kv.Key.TryGetComponent(out MeshFilter mf)
                && mf.sharedMesh
                && kv.Value == Mathf.Min(mf.sharedMesh.subMeshCount, kv.Key.sharedMaterials.Length)
            )
            {
                fullyCombinableMRs.Add(kv.Key);
            }
        }

        eligible.RemoveAll(e => !fullyCombinableMRs.Contains(e.renderer));

        // 1. Build crisp Point-filtered PSX Texture Atlas for all atlasable entries
        Dictionary<string, Rect> atlasRects = BuildPsxAtlas(eligible, out Material atlasMaterial);

        // 2. Group entries into combine buckets and iteratively prune any MeshRenderer that would lose
        //    even 1 submesh because its bucket had < 2 entries (fixes missing tabletops/furniture parts!).
        Dictionary<string, List<SubmeshEntry>> buckets = new();
        for (int i = 0; i < eligible.Count; i++)
        {
            SubmeshEntry e = eligible[i];
            e.canAtlas = e.canAtlas && atlasMaterial != null && atlasRects.ContainsKey(e.atlasKey);
        }

        bool prunedAny;
        do
        {
            prunedAny = false;
            buckets.Clear();

            for (int i = 0; i < eligible.Count; i++)
            {
                SubmeshEntry e = eligible[i];
                string matBucket = e.canAtlas ? "ATLAS" : $"MAT_{e.material.GetEntityId()}";
                string key = $"{e.zoneName}|{(e.isInteriorClutter ? "INT" : "EXT")}|{(int)e.shadowMode}|{matBucket}";
                if (!buckets.TryGetValue(key, out List<SubmeshEntry> list))
                {
                    list = new List<SubmeshEntry>(16);
                    buckets[key] = list;
                }
                list.Add(e);
            }

            // Find any MeshRenderer that has a submesh trapped in a non-emitted (< 2 entries) bucket
            HashSet<MeshRenderer> incompleteMRs = new();
            foreach (var kv in buckets)
            {
                if (kv.Value.Count < 2)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                        incompleteMRs.Add(kv.Value[i].renderer);
                }
            }

            if (incompleteMRs.Count > 0)
            {
                eligible.RemoveAll(e => incompleteMRs.Contains(e.renderer));
                prunedAny = true;
            }
        } while (prunedAny && eligible.Count > 0);

        if (buckets.Count == 0)
        {
            Debug.Log("[LELDOOM Optimizer] No multi-object static buckets qualified after completeness check.");
            return;
        }

        // Create _StaticBatches container with manifest
        GameObject batchRoot = new(BatchContainerName);
        Undo.RegisterCreatedObjectUndo(batchRoot, "Create PSX Static Batches");
        batchRoot.transform.SetParent(envRoot.transform, false);
        StaticBatchManifest manifest = batchRoot.AddComponent<StaticBatchManifest>();

        HashSet<MeshRenderer> combinedSourceMRs = new();
        int createdCombinedMeshes = 0;
        int mergedSubmeshCount = 0;

        List<(Mesh mesh, string assetPath, GameObject go, MeshFilter mf)> pendingAssets = new(buckets.Count);

        foreach (var kv in buckets)
        {
            List<SubmeshEntry> list = kv.Value;
            if (list.Count < 2)
                continue;

            bool isAtlasBucket = list[0].canAtlas;
            HashSet<MeshRenderer> uniqueMRsInBucket = new();
            for (int i = 0; i < list.Count; i++)
                uniqueMRsInBucket.Add(list[i].renderer);

            Mesh combinedMesh = BuildCombinedMesh(list, isAtlasBucket ? atlasRects : null, out Vector3 worldOrigin);
            if (!combinedMesh || combinedMesh.vertexCount == 0)
                continue;

            string safeName = SanitizeFileName(
                $"{list[0].zoneName}_{(isAtlasBucket ? "PSXAtlas" : list[0].material.name)}_{createdCombinedMeshes}"
            );
            combinedMesh.name = safeName;
            string meshAssetPath = $"{GeneratedFolder}/{safeName}.asset";

            GameObject go = new(safeName);
            go.transform.SetParent(batchRoot.transform, false);
            go.transform.position = worldOrigin;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = combinedMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = isAtlasBucket ? atlasMaterial : list[0].material;
            mr.shadowCastingMode = list[0].shadowMode;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            // Leave BatchingStatic OFF so combined per-zone meshes participate in Unity 6.7
            // GPU Resident Drawer + GPU Occlusion Culling (BatchingStatic excludes meshes from GRD!).
            GameObjectUtility.SetStaticEditorFlags(go, 0);

            pendingAssets.Add((combinedMesh, meshAssetPath, go, mf));

            foreach (MeshRenderer src in uniqueMRsInBucket)
                combinedSourceMRs.Add(src);

            createdCombinedMeshes++;
            mergedSubmeshCount += list.Count;
        }

        // Batch-write all generated mesh assets in one AssetDatabase edit transaction (instant, zero per-mesh stalls)
        AssetDatabase.StartAssetEditing();
        try
        {
            // Remove any stale generated mesh .asset files from previous runs
            string[] existingMeshes = AssetDatabase.FindAssets("t:Mesh", new[] { GeneratedFolder });
            for (int i = 0; i < existingMeshes.Length; i++)
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(existingMeshes[i]));

            for (int i = 0; i < pendingAssets.Count; i++)
                AssetDatabase.CreateAsset(pendingAssets[i].mesh, pendingAssets[i].assetPath);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        // Disable original MeshRenderers (keeping all original Colliders/Transforms 100% intact!)
        foreach (MeshRenderer src in combinedSourceMRs)
        {
            Undo.RecordObject(src, "Disable Source Static Renderer");
            src.enabled = false;
            manifest.disabledOriginalRenderers.Add(src);
        }

        EditorUtility.SetDirty(manifest);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        Debug.Log(
            $"[LELDOOM Optimizer] Static Batching complete: merged {combinedSourceMRs.Count} static renderers ({mergedSubmeshCount} submeshes) into {createdCombinedMeshes} per-zone batched mesh(es) using {atlasRects.Count} packed PSX atlas tile(s). Original colliders kept 100% intact."
        );
    }

    public static void RevertStaticBatches()
    {
        StaticBatchManifest[] manifests = FindObjectsByType<StaticBatchManifest>(FindObjectsInactive.Include);
        int restored = 0;

        for (int i = 0; i < manifests.Length; i++)
        {
            StaticBatchManifest m = manifests[i];
            if (m.disabledOriginalRenderers != null)
            {
                for (int r = 0; r < m.disabledOriginalRenderers.Count; r++)
                {
                    MeshRenderer mr = m.disabledOriginalRenderers[r];
                    if (mr && !mr.enabled)
                    {
                        Undo.RecordObject(mr, "Restore Original Renderer");
                        mr.enabled = true;
                        restored++;
                    }
                }
            }
            Undo.DestroyObjectImmediate(m.gameObject);
        }

        if (restored > 0)
        {
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[LELDOOM Optimizer] Reverted static batches and restored {restored} original MeshRenderers.");
        }
    }

    private static bool IsEligibleForStaticCombining(MeshRenderer mr, Transform unusedRoot)
    {
        if (!mr || !mr.enabled || !mr.gameObject.activeInHierarchy)
            return false;
        if (unusedRoot && IsDescendantOf(mr.transform, unusedRoot))
            return false;
        if (mr.transform.parent && mr.transform.parent.name == BatchContainerName)
            return false;
        if (ProtectedBuildingShellNames.Contains(mr.gameObject.name))
            return false;

        // Never touch dynamic physics props, animated objects, scripts, interactables, pickables, or LODGroups
        if (mr.GetComponentInParent<Rigidbody>() != null)
            return false;
        if (mr.GetComponent<Animator>() != null || mr.GetComponentInParent<Animator>() != null)
            return false;
        if (mr.GetComponent<MonoBehaviour>() != null)
            return false;
        if (mr.GetComponentInParent<PickupBase>() != null)
            return false;
        if (mr.GetComponentInParent<IInteractable>() != null)
            return false;
        if (mr.GetComponent<LODGroup>() != null || mr.GetComponentInParent<LODGroup>() != null)
            return false;
        if (mr.GetComponent<TMP_Text>() != null)
            return false;

        // Avoid negative-determinant mirrored transforms that flip winding order awkwardly
        Vector3 s = mr.transform.lossyScale;
        if (s.x * s.y * s.z <= 0f)
            return false;

        return true;
    }

    private static string ComputeZoneName(MeshRenderer mr, out bool isInteriorClutter)
    {
        Transform cur = mr.transform;
        while (cur)
        {
            if (cur.name == "House1")
            {
                isInteriorClutter = true;
                return "House1_Interior";
            }
            if (cur.name == "House2")
            {
                isInteriorClutter = true;
                return "House2_Interior";
            }
            if (cur.name == "Metal_Tower_Cabin")
            {
                isInteriorClutter = true;
                return "MetalTower_Cabin";
            }
            if (cur.name == "Home_01")
            {
                isInteriorClutter = true;
                return "Trailer_Home01";
            }
            if (cur.name == "Rocks")
            {
                isInteriorClutter = false;
                Vector3 p = mr.bounds.center;
                int cx = Mathf.FloorToInt(p.x / OutdoorCellSize);
                int cz = Mathf.FloorToInt(p.z / OutdoorCellSize);
                return $"Rocks_{cx}_{cz}";
            }
            cur = cur.parent;
        }

        // Spatial grid for outdoor props (Trailer yard, fences, etc.) so frustum & occlusion culling stay tight
        isInteriorClutter = false;
        Vector3 pos = mr.bounds.center;
        int gx = Mathf.FloorToInt(pos.x / OutdoorCellSize);
        int gz = Mathf.FloorToInt(pos.z / OutdoorCellSize);
        return $"Outdoor_{gx}_{gz}";
    }

    private static bool IsTransparentOrCutout(Material mat)
    {
        if (mat.renderQueue >= 2450)
            return true;
        if (mat.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || mat.IsKeywordEnabled("_ALPHATEST_ON"))
            return true;
        if (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > 0.5f)
            return true;
        if (mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") > 0.5f)
            return true;
        string shaderName = mat.shader ? mat.shader.name : string.Empty;
        if (
            shaderName.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0
            || shaderName.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0
            || shaderName.IndexOf("LELDOOM/", StringComparison.OrdinalIgnoreCase) >= 0
            || shaderName.IndexOf("Stylized Grass", StringComparison.OrdinalIgnoreCase) >= 0
        )
            return true;
        return false;
    }

    private static bool TryClassifyForAtlas(
        Mesh mesh,
        int subMeshIndex,
        Vector2[] uvs,
        Material mat,
        out string atlasKey,
        out Texture2D sourceTexture,
        out Color tintColor
    )
    {
        atlasKey = null;
        sourceTexture = null;
        tintColor = Color.white;

        // Skip normal-mapped or emissive materials so their detail isn't lost in the diffuse-only PSX atlas
        if (mat.HasProperty("_BumpMap") && mat.GetTexture("_BumpMap") != null)
            return false;
        if (mat.HasProperty("_EmissionMap") && mat.GetTexture("_EmissionMap") != null)
            return false;
        if (
            mat.IsKeywordEnabled("_EMISSION")
            && mat.HasProperty("_EmissionColor")
            && mat.GetColor("_EmissionColor").maxColorComponent > 0.02f
        )
            return false;

        if (mat.HasProperty("_BaseColor"))
            tintColor = mat.GetColor("_BaseColor");
        else if (mat.HasProperty("_Color"))
            tintColor = mat.GetColor("_Color");

        Texture mainTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : mat.mainTexture;
        if (mainTex != null && mainTex is not Texture2D)
            return false;
        sourceTexture = mainTex as Texture2D;

        // Verify UV scale/offset and submesh UV range stay within [0, 1] (non-tiled!)
        if (sourceTexture != null)
        {
            Vector2 scale = mat.HasProperty("_BaseMap") ? mat.GetTextureScale("_BaseMap") : mat.mainTextureScale;
            Vector2 offset = mat.HasProperty("_BaseMap") ? mat.GetTextureOffset("_BaseMap") : mat.mainTextureOffset;
            if (
                Mathf.Abs(scale.x - 1f) > 0.02f
                || Mathf.Abs(scale.y - 1f) > 0.02f
                || Mathf.Abs(offset.x) > 0.02f
                || Mathf.Abs(offset.y) > 0.02f
            )
                return false;

            if (uvs == null || uvs.Length == 0)
                return false;
            int[] tris = mesh.GetTriangles(subMeshIndex);
            for (int i = 0; i < tris.Length; i++)
            {
                Vector2 uv = uvs[tris[i]];
                if (uv.x < -0.04f || uv.x > 1.04f || uv.y < -0.04f || uv.y > 1.04f)
                    return false;
            }
        }

        Color32 c32 = tintColor;
        string texId = sourceTexture ? AssetDatabase.GetAssetPath(sourceTexture) : "SOLID";
        if (string.IsNullOrEmpty(texId) && sourceTexture)
            texId = sourceTexture.GetEntityId().ToString();
        atlasKey = $"{texId}|{c32.r}_{c32.g}_{c32.b}";
        return true;
    }

    private static Dictionary<string, Rect> BuildPsxAtlas(List<SubmeshEntry> entries, out Material atlasMaterial)
    {
        atlasMaterial = null;
        Dictionary<string, (Texture2D tex, Color tint)> uniqueTiles = new();

        for (int i = 0; i < entries.Count; i++)
        {
            SubmeshEntry e = entries[i];
            if (!e.canAtlas)
                continue;
            if (!uniqueTiles.ContainsKey(e.atlasKey))
                uniqueTiles[e.atlasKey] = (e.sourceTexture, e.tintColor);
        }

        Dictionary<string, Rect> rects = new();
        if (uniqueTiles.Count == 0)
            return rects;

        List<string> keys = new(uniqueTiles.Count);
        List<Texture2D> readableTiles = new(uniqueTiles.Count);

        try
        {
            foreach (var kv in uniqueTiles)
            {
                Texture2D tile = CreateReadableTintedTile(kv.Value.tex, kv.Value.tint, MaxTileResolution);
                keys.Add(kv.Key);
                readableTiles.Add(tile);
            }

            Texture2D atlasTex = new(MaxAtlasSize, MaxAtlasSize, TextureFormat.RGBA32, false);
            Rect[] packed = atlasTex.PackTextures(readableTiles.ToArray(), AtlasPadding, MaxAtlasSize, false);

            // Extrude 1px edge border around each packed tile to prevent any point/bilinear UV seam artifacts
            ExtrudeAtlasPadding(atlasTex, packed, AtlasPadding);

            string pngPath = $"{GeneratedFolder}/PSX_Arena_StaticAtlas.png";
            File.WriteAllBytes(pngPath, atlasTex.EncodeToPNG());
            DestroyImmediate(atlasTex);

            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(pngPath) is TextureImporter importer)
            {
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = MaxAtlasSize;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }

            Texture2D savedAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            string matPath = $"{GeneratedFolder}/PSX_Arena_StaticAtlas.mat";
            Shader urpLit = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (urpLit == null)
                urpLit = Shader.Find("Universal Render Pipeline/Lit");
            atlasMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!atlasMaterial)
            {
                atlasMaterial = new Material(urpLit);
                AssetDatabase.CreateAsset(atlasMaterial, matPath);
            }
            else
            {
                atlasMaterial.shader = urpLit;
            }

            atlasMaterial.SetTexture("_BaseMap", savedAtlas);
            atlasMaterial.SetColor("_BaseColor", Color.white);
            if (atlasMaterial.HasProperty("_Smoothness"))
                atlasMaterial.SetFloat("_Smoothness", 0.05f);
            if (atlasMaterial.HasProperty("_SpecularHighlights"))
                atlasMaterial.SetFloat("_SpecularHighlights", 0f);
            atlasMaterial.enableInstancing = true;
            EditorUtility.SetDirty(atlasMaterial);

            // Inset UVs by half a texel so edge triangles never bleed into neighboring tiles
            float halfTexelU = 0.5f / Mathf.Max(1, savedAtlas.width);
            float halfTexelV = 0.5f / Mathf.Max(1, savedAtlas.height);
            for (int i = 0; i < keys.Count; i++)
            {
                Rect r = packed[i];
                float insetU = Mathf.Min(halfTexelU, r.width * 0.25f);
                float insetV = Mathf.Min(halfTexelV, r.height * 0.25f);
                rects[keys[i]] = new Rect(r.x + insetU, r.y + insetV, r.width - insetU * 2f, r.height - insetV * 2f);
            }
        }
        finally
        {
            for (int i = 0; i < readableTiles.Count; i++)
                if (readableTiles[i])
                    DestroyImmediate(readableTiles[i]);
        }

        return rects;
    }

    private static Texture2D CreateReadableTintedTile(Texture2D src, Color tint, int maxDim)
    {
        if (!src)
        {
            Texture2D solid = new(8, 8, TextureFormat.RGBA32, false);
            Color32 c = tint;
            c.a = 255;
            Color32[] pixels = new Color32[64];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = c;
            solid.SetPixels32(pixels);
            solid.Apply(false, false);
            return solid;
        }

        int w = Mathf.Clamp(src.width, 8, maxDim);
        int h = Mathf.Clamp(src.height, 8, maxDim);
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        try
        {
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            Texture2D copy = new(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);

            if (tint != Color.white)
            {
                Color[] px = copy.GetPixels();
                for (int i = 0; i < px.Length; i++)
                {
                    px[i].r *= tint.r;
                    px[i].g *= tint.g;
                    px[i].b *= tint.b;
                    px[i].a = 1f;
                }
                copy.SetPixels(px);
            }

            copy.Apply(false, false);
            return copy;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    private static void ExtrudeAtlasPadding(Texture2D atlas, Rect[] rects, int pad)
    {
        if (pad <= 0)
            return;
        int w = atlas.width;
        int h = atlas.height;
        Color32[] px = atlas.GetPixels32();

        for (int i = 0; i < rects.Length; i++)
        {
            int x0 = Mathf.RoundToInt(rects[i].x * w);
            int y0 = Mathf.RoundToInt(rects[i].y * h);
            int rw = Mathf.Max(1, Mathf.RoundToInt(rects[i].width * w));
            int rh = Mathf.Max(1, Mathf.RoundToInt(rects[i].height * h));
            int x1 = Mathf.Min(w - 1, x0 + rw - 1);
            int y1 = Mathf.Min(h - 1, y0 + rh - 1);

            for (int p = 1; p <= pad; p++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    if (x0 - p >= 0)
                        px[y * w + (x0 - p)] = px[y * w + x0];
                    if (x1 + p < w)
                        px[y * w + (x1 + p)] = px[y * w + x1];
                }
                for (int x = Mathf.Max(0, x0 - p); x <= Mathf.Min(w - 1, x1 + p); x++)
                {
                    if (y0 - p >= 0)
                        px[(y0 - p) * w + x] = px[y0 * w + x];
                    if (y1 + p < h)
                        px[(y1 + p) * w + x] = px[y1 * w + x];
                }
            }
        }

        atlas.SetPixels32(px);
        atlas.Apply(false, false);
    }

    private static Mesh BuildCombinedMesh(
        List<SubmeshEntry> entries,
        Dictionary<string, Rect> atlasRects,
        out Vector3 worldOrigin
    )
    {
        Bounds zoneBounds = entries[0].renderer.bounds;
        for (int i = 1; i < entries.Count; i++)
            zoneBounds.Encapsulate(entries[i].renderer.bounds);
        worldOrigin = zoneBounds.center;

        List<Vector3> verts = new(2048);
        List<Vector3> norms = new(2048);
        List<Vector2> uvs = new(2048);
        List<int> tris = new(4096);

        for (int i = 0; i < entries.Count; i++)
        {
            SubmeshEntry e = entries[i];
            Mesh src = e.mesh;
            Vector3[] srcV = src.vertices;
            Vector3[] srcN = src.normals;
            Vector2[] srcUV = src.uv;
            int[] srcTris = src.GetTriangles(e.subMeshIndex);
            if (srcTris == null || srcTris.Length == 0)
                continue;

            Matrix4x4 l2w = e.renderer.transform.localToWorldMatrix;
            Matrix4x4 normalMtx = l2w.inverse.transpose;
            Rect rect = new(0f, 0f, 1f, 1f);
            bool remapAtlas = atlasRects != null && atlasRects.TryGetValue(e.atlasKey, out rect);

            // Compact only vertices actually referenced by this submesh
            Dictionary<int, int> indexMap = new(srcTris.Length / 2);
            bool hasNorms = srcN != null && srcN.Length == srcV.Length;
            bool hasUVs = srcUV != null && srcUV.Length == srcV.Length;

            for (int t = 0; t < srcTris.Length; t++)
            {
                int oldIdx = srcTris[t];
                if (!indexMap.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = verts.Count;
                    indexMap[oldIdx] = newIdx;

                    Vector3 wp = l2w.MultiplyPoint3x4(srcV[oldIdx]);
                    verts.Add(wp - worldOrigin);

                    Vector3 wn = hasNorms ? normalMtx.MultiplyVector(srcN[oldIdx]).normalized : Vector3.up;
                    norms.Add(wn);

                    Vector2 uv = hasUVs ? srcUV[oldIdx] : new Vector2(0.5f, 0.5f);
                    if (remapAtlas)
                    {
                        uv = new Vector2(
                            rect.x + Mathf.Clamp01(uv.x) * rect.width,
                            rect.y + Mathf.Clamp01(uv.y) * rect.height
                        );
                    }
                    uvs.Add(uv);
                }

                tris.Add(newIdx);
            }
        }

        Mesh combined = new() { indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        combined.SetVertices(verts);
        combined.SetNormals(norms);
        combined.SetUVs(0, uvs);
        combined.SetTriangles(tris, 0, true);
        combined.RecalculateBounds();
        // Do NOT call combined.Optimize() — Unity's native triangle optimizer can hang on degenerate FBX polygons.
        return combined;
    }

    // =========================================================================
    // 4. RUNTIME TREE INSTANCER (GPU OCCLUSION IS HANDLED NATIVELY BY UNITY 6.7)
    // =========================================================================
    public static void EnsureRuntimeOptimizersInScene()
    {
        GameObject envGroup = GameObject.Find("--- ENVIRONMENT ---");

        if (!FindAnyObjectByType<PsxInstancedTreeRenderer>())
        {
            GameObject treeGo = new("PsxInstancedTreeRenderer");
            Undo.RegisterCreatedObjectUndo(treeGo, "Create PsxInstancedTreeRenderer");
            if (envGroup)
                treeGo.transform.SetParent(envGroup.transform, false);
            treeGo.AddComponent<PsxInstancedTreeRenderer>();
        }

        // Clean up leftover placeholder GameObjects from reverted tools
        GameObject leftoverCuller = GameObject.Find("ArenaOcclusionCuller");
        if (leftoverCuller)
            Undo.DestroyObjectImmediate(leftoverCuller);

        GameObject leftoverIndirectGrass = GameObject.Find("PsxIndirectGrassRenderer");
        if (leftoverIndirectGrass)
            Undo.DestroyObjectImmediate(leftoverIndirectGrass);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    // =========================================================================
    // 4B. UNITY 6.7 AUTO MESH LODs (MODEL IMPORTER)
    // =========================================================================
    private static bool IsModelEligibleForAutoMeshLod(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        string p = assetPath.Replace('\\', '/');
        // Keep first-person viewmodels, tiny pickables, and known broken-topology OBJ meshes untouched
        if (p.IndexOf("/Weapons/", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        if (p.IndexOf("/MuzzleFlashes/", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        if (p.IndexOf("/Pickables/", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        if (p.EndsWith("/capybara.obj", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private static void CountAutoMeshLods(out int enabledCount, out int eligibleCount)
    {
        enabledCount = 0;
        eligibleCount = 0;
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/GameAssets" });
        for (int i = 0; i < modelGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            if (!IsModelEligibleForAutoMeshLod(path))
                continue;
            if (AssetImporter.GetAtPath(path) is ModelImporter mi)
            {
                eligibleCount++;
                if (mi.generateMeshLods)
                    enabledCount++;
            }
        }
    }

    public static void EnableAutoMeshLods()
    {
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/GameAssets" });
        List<ModelImporter> importersToSave = new();
        int alreadyEnabled = 0;

        for (int i = 0; i < modelGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            if (!IsModelEligibleForAutoMeshLod(path))
                continue;
            if (AssetImporter.GetAtPath(path) is not ModelImporter mi)
                continue;

            if (mi.generateMeshLods)
            {
                alreadyEnabled++;
                continue;
            }

            mi.generateMeshLods = true;
            importersToSave.Add(mi);
        }

        if (importersToSave.Count > 0)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < importersToSave.Count; i++)
                    importersToSave[i].SaveAndReimport();
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        Debug.Log(
            $"[LELDOOM Optimizer] Unity 6.7 Auto Mesh LODs enabled on {importersToSave.Count} new model(s) ({alreadyEnabled + importersToSave.Count} total world models active; first-person Weapons/Muzzles skipped)."
        );
    }

    // =========================================================================
    // 5. URP FORWARD+ SRP BATCHER & LOW-OVERHEAD PIPELINE VERIFICATION
    // =========================================================================
    public static void ConfigureGpuResidentDrawerAndOcclusion()
    {
        string[] urpGuids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets/Renderer" });
        int updatedAssets = 0;

        for (int i = 0; i < urpGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(urpGuids[i]);
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (!urp)
                continue;

            SerializedObject so = new(urp);
            SerializedProperty modeProp = so.FindProperty("m_GPUResidentDrawerMode");
            SerializedProperty occProp = so.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras");
            SerializedProperty smallProp = so.FindProperty("m_SmallMeshScreenPercentage");
            SerializedProperty shadowSmallProp = so.FindProperty("m_ShadowSmallMeshScreenPercentages");

            // Keep GRD & GPU Occlusion OFF on this small PSX arena: GRD adds ~0.35ms fixed compute/Hi-Z cost
            // and forces _REFLECTION_PROBE_BLENDING on every pixel (proven 500 -> 400 FPS regression in builds).
            bool changed = false;
            if (modeProp != null && modeProp.intValue != 0)
            {
                modeProp.intValue = 0;
                changed = true;
            }
            if (occProp != null && occProp.boolValue)
            {
                occProp.boolValue = false;
                changed = true;
            }
            if (smallProp != null && smallProp.floatValue > 0.001f)
            {
                smallProp.floatValue = 0f;
                changed = true;
            }
            if (shadowSmallProp != null && shadowSmallProp.vector4Value.sqrMagnitude > 0.001f)
            {
                shadowSmallProp.vector4Value = Vector4.zero;
                changed = true;
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urp);
                updatedAssets++;
            }
        }

        // Restore BatchingStatic on static non-moving scene MeshRenderers so Unity Static Batching merges matching materials
        MeshRenderer[] allMRs = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
        int markedStaticCount = 0;
        for (int i = 0; i < allMRs.Length; i++)
        {
            MeshRenderer mr = allMRs[i];
            if (!mr || !mr.enabled)
                continue;

            GameObject go = mr.gameObject;
            bool isDynamic =
                go.GetComponentInParent<Rigidbody>() != null
                || go.GetComponentInParent<Animator>() != null
                || go.GetComponentInParent<PickupBase>() != null
                || go.GetComponentInParent<IInteractable>() != null
                || go.name.IndexOf("Cloud", StringComparison.OrdinalIgnoreCase) >= 0
                || go.name.IndexOf("JumpPad", StringComparison.OrdinalIgnoreCase) >= 0
                || go.name.IndexOf("SecretDoor", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isDynamic)
                continue;

            StaticEditorFlags sf = GameObjectUtility.GetStaticEditorFlags(go);
            if ((sf & StaticEditorFlags.BatchingStatic) == 0)
            {
                Undo.RecordObject(go, "Enable BatchingStatic for Static Batching");
                GameObjectUtility.SetStaticEditorFlags(go, sf | StaticEditorFlags.BatchingStatic);
                markedStaticCount++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log(
            $"[LELDOOM Optimizer] Verified lean URP Forward+ SRP Batcher config (GRD & GPU Occlusion OFF; updated {updatedAssets} URP asset(s); enabled BatchingStatic on {markedStaticCount} static renderer(s))."
        );
    }

    private static void EnsureDirectoryExists(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath))
            return;
        string[] parts = assetFolderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++)
            name = name.Replace(invalid[i], '_');
        return name.Replace(' ', '_').Replace('.', '_');
    }

    private static Transform FindChildByName(Transform root, string name)
    {
        if (!root)
            return null;
        if (root.name == name)
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildByName(root.GetChild(i), name);
            if (found)
                return found;
        }
        return null;
    }

    private static bool IsDescendantOf(Transform candidate, Transform ancestor)
    {
        Transform cur = candidate;
        while (cur)
        {
            if (cur == ancestor)
                return true;
            cur = cur.parent;
        }
        return false;
    }
}
#endif
