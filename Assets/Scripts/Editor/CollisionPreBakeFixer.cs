using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CollisionPreBakeFixer
{
    [MenuItem("LELDOOM/Tools/Fix Pre-Baked Collision Meshes")]
    public static void FixAllPreBakedCollisionMeshes()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;

        // Track required (convex, triangle) pre-bake flags per ModelImporter asset path
        var modelFlags = new Dictionary<string, (bool convex, bool triangle)>();
        var dirtyAssetMeshes = new HashSet<Mesh>();
        int sceneMeshCount = 0;

        // 1. Scan all prefabs in Assets/GameAssets (and Assets/Prefabs if any)
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        foreach (string guid in prefabGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith("Packages/")) continue;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            MeshCollider[] colliders = prefab.GetComponentsInChildren<MeshCollider>(true);
            foreach (MeshCollider mc in colliders)
            {
                CollectMeshCollider(mc, modelFlags, dirtyAssetMeshes, ref sceneMeshCount, false);
            }
        }

        // 2. Scan all enabled scenes in Build Settings
        foreach (EditorBuildSettingsScene buildScene in EditorBuildSettings.scenes)
        {
            if (!buildScene.enabled || string.IsNullOrEmpty(buildScene.path)) continue;

            Scene scene = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Single);
            bool sceneModified = false;

            GameObject[] roots = scene.GetRootGameObjects();
            foreach (GameObject root in roots)
            {
                MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
                foreach (MeshCollider mc in colliders)
                {
                    if (CollectMeshCollider(mc, modelFlags, dirtyAssetMeshes, ref sceneMeshCount, true))
                    {
                        sceneModified = true;
                    }
                }
            }

            if (sceneModified)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        // 3. Apply ModelImporter pre-bake flags and reimport once per model file
        int reimportedModels = 0;
        int idx = 0;
        try
        {
            foreach (var kvp in modelFlags)
            {
                idx++;
                EditorUtility.DisplayProgressBar(
                    "Fixing Pre-Baked Collision Meshes",
                    $"Updating {kvp.Key} ({idx}/{modelFlags.Count})",
                    (float)idx / modelFlags.Count);

                ModelImporter importer = AssetImporter.GetAtPath(kvp.Key) as ModelImporter;
                if (importer == null) continue;

                bool changed = false;
                if (kvp.Value.convex && !importer.HasPreBakeCollisionMesh(true))
                {
                    importer.SetPreBakeCollisionMesh(true, true);
                    changed = true;
                }
                if (kvp.Value.triangle && !importer.HasPreBakeCollisionMesh(false))
                {
                    importer.SetPreBakeCollisionMesh(false, true);
                    changed = true;
                }

                if (changed)
                {
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                    reimportedModels++;
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        // 4. Save standalone Mesh assets modified directly
        foreach (Mesh mesh in dirtyAssetMeshes)
        {
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
        }

        AssetDatabase.SaveAssets();

        // 5. Restore original scene
        if (!string.IsNullOrEmpty(originalScenePath))
        {
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        }

        string summary = $"Pre-baked collision enabled on {reimportedModels} model importer(s), {dirtyAssetMeshes.Count} standalone mesh asset(s), and {sceneMeshCount} scene mesh(es).";
        Debug.Log($"[LELDOOM] {summary}");
        EditorUtility.DisplayDialog("Pre-Baked Collision Fix Complete", summary, "OK");
    }

    private static bool CollectMeshCollider(
        MeshCollider mc,
        Dictionary<string, (bool convex, bool triangle)> modelFlags,
        HashSet<Mesh> dirtyAssetMeshes,
        ref int sceneMeshCount,
        bool allowSceneMeshModification)
    {
        if (mc == null) return false;

        Mesh mesh = mc.sharedMesh;
        if (mesh == null)
        {
            MeshFilter mf = mc.GetComponent<MeshFilter>();
            if (mf != null) mesh = mf.sharedMesh;
        }
        if (mesh == null) return false;
        bool isConvex = mc.convex;
        string assetPath = AssetDatabase.GetAssetPath(mesh);

        if (!string.IsNullOrEmpty(assetPath))
        {
            if (AssetImporter.GetAtPath(assetPath) is ModelImporter)
            {
                modelFlags.TryGetValue(assetPath, out var flags);
                if (isConvex) flags.convex = true;
                else flags.triangle = true;
                modelFlags[assetPath] = flags;
                return false;
            }

            // Standalone .asset Mesh (not from a ModelImporter)
            if (!mesh.HasPreBakeCollisionMesh(isConvex))
            {
                mesh.SetPreBakeCollisionMesh(isConvex, true);
                dirtyAssetMeshes.Add(mesh);
            }
            return false;
        }

        // Scene-embedded mesh (e.g., ProBuilder pb_Mesh-*)
        if (allowSceneMeshModification && !mesh.HasPreBakeCollisionMesh(isConvex))
        {
            mesh.SetPreBakeCollisionMesh(isConvex, true);
            EditorUtility.SetDirty(mesh);
            sceneMeshCount++;
            return true;
        }

        return false;
    }
}
