using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Clean Material Inspector for LELDOOM/PSX Pine with a 1-click button to
/// select or create the unified "PSXTreeWind" Fan object in the scene.
/// </summary>
public class PsxPineShaderGUI : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        base.OnGUI(materialEditor, properties);

        EditorGUILayout.Space(8f);
        EditorGUILayout.HelpBox(
            "All wind direction, 5 wind profiles, trunk sway, branch physics, and grass/flower/shrub wind are controlled in ONE place via 'PSXTreeWind' in your scene.",
            MessageType.Info
        );

        if (GUILayout.Button("Select / Create 'PSXTreeWind' Fan in Scene", GUILayout.Height(28f)))
        {
            PsxPineWindControllerEditor.SelectOrCreateWindFan();
        }
    }
}

/// <summary>
/// Custom Inspector for 'PSXTreeWind' with 1-click buttons for all 5 Wind Profiles,
/// live Scene View animation preview, and an auto-hiding Arena hierarchy organizer button.
/// </summary>
[CustomEditor(typeof(PsxPineWindController))]
public class PsxPineWindControllerEditor : Editor
{
    private static readonly string[] PresetButtonLabels =
    {
        "0: Calm Air",
        "1: Light Wind",
        "2: Moderate",
        "3: Strong Gusty",
        "4: Rainstorm",
    };

    public static PsxPineWindController SelectOrCreateWindFan()
    {
        PsxPineWindController existing = Object.FindAnyObjectByType<PsxPineWindController>();
        if (!existing)
        {
            var fanGo = new GameObject("PSXTreeWind");
            Undo.RegisterCreatedObjectUndo(fanGo, "Create PSXTreeWind Fan");

            GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
            if (lightingGroup)
                fanGo.transform.SetParent(lightingGroup.transform, true);

            fanGo.transform.position = new Vector3(163f, 12f, 175.5f);
            fanGo.transform.rotation = Quaternion.Euler(0f, -89f, 0f);

            existing = fanGo.AddComponent<PsxPineWindController>();
            existing.EnsureDefaultProfiles();
            existing.ApplyProfile((int)PsxPineWindController.WindProfileId.LightWind, instant: true);
            EditorSceneManager.MarkSceneDirty(fanGo.scene);
        }
        else
        {
            existing.EnsureDefaultProfiles();
            existing.ApplyGlobals();
        }

        Selection.activeGameObject = existing.gameObject;
        EditorGUIUtility.PingObject(existing.gameObject);
        SceneView.RepaintAll();
        return existing;
    }

    private static bool NeedsSceneHierarchyCleanup(PsxPineWindController fan)
    {
        if (Application.isPlaying)
            return false;
        GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
        if (!lightingGroup)
            return false;

        if (fan.transform.parent != lightingGroup.transform)
            return true;
        if (GameObject.Find("TreeWind") != null)
            return true;

        GameObject canvas = GameObject.Find("Canvas");
        if (canvas && canvas.transform.parent == null)
            return true;

        if (GameObject.Find("RainExclusionZones") == null)
            return true;

        return false;
    }

    public static void CreateCustomRainExclusionBox()
    {
        GameObject container = GameObject.Find("RainExclusionZones");
        if (!container)
        {
            container = new GameObject("RainExclusionZones");
            Undo.RegisterCreatedObjectUndo(container, "Create RainExclusionZones Container");
            GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
            if (lightingGroup)
                container.transform.SetParent(lightingGroup.transform, false);
        }

        var boxGo = new GameObject($"RainZone_Custom_{container.transform.childCount + 1}");
        Undo.RegisterCreatedObjectUndo(boxGo, "Create Custom RainExclusionZone");
        boxGo.transform.SetParent(container.transform, false);

        Vector3 spawnPos = Vector3.zero;
        if (SceneView.lastActiveSceneView && SceneView.lastActiveSceneView.camera)
        {
            Transform camTr = SceneView.lastActiveSceneView.camera.transform;
            spawnPos = camTr.position + camTr.forward * 8f;
        }
        boxGo.transform.position = spawnPos;
        boxGo.transform.localScale = new Vector3(8f, 5f, 8f);

        var zone = boxGo.AddComponent<RainExclusionZone>();
        zone.size = Vector3.one;
        RainExclusionZone.MarkDirtyAndUpload();

        Selection.activeGameObject = boxGo;
        EditorGUIUtility.PingObject(boxGo);
        EditorSceneManager.MarkSceneDirty(boxGo.scene);
    }

    private static void OrganizeArenaHierarchy(PsxPineWindController fan)
    {
        GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
        if (lightingGroup && fan && fan.transform.parent != lightingGroup.transform)
        {
            Undo.SetTransformParent(fan.transform, lightingGroup.transform, "Move PSXTreeWind into LIGHTING & FX");
        }

        // Remove obsolete CTI TreeWind object if still present
        GameObject oldTreeWind = GameObject.Find("TreeWind");
        if (oldTreeWind && (!fan || oldTreeWind != fan.gameObject))
        {
            Undo.DestroyObjectImmediate(oldTreeWind);
        }

        // Group loose root Canvas cleanly under --- UI ---
        GameObject canvas = GameObject.Find("Canvas");
        if (canvas && canvas.transform.parent == null)
        {
            GameObject uiGroup = GameObject.Find("--- UI ---");
            if (!uiGroup)
            {
                uiGroup = new GameObject("--- UI ---");
                Undo.RegisterCreatedObjectUndo(uiGroup, "Create --- UI --- Group");
                uiGroup.transform.SetAsLastSibling();
            }
            Undo.SetTransformParent(canvas.transform, uiGroup.transform, "Move Canvas under --- UI ---");
        }

        // Disable redundant CPU LightProbe tree baking on Terrain
        Terrain terrain = Terrain.activeTerrain;
        if (terrain && (terrain.bakeLightProbesForTrees || terrain.deringLightProbesForTrees))
        {
            Undo.RecordObject(terrain, "Optimize Terrain Tree LightProbes");
            terrain.bakeLightProbesForTrees = false;
            terrain.deringLightProbesForTrees = false;
            EditorUtility.SetDirty(terrain);
        }

        // Auto-create & fit 3D invisible RainExclusionZone boxes around Arena indoor structures
        GameObject zonesContainer = RainExclusionZone.EnsureArenaZonesExist(forceRebuild: false);
        if (zonesContainer)
            EditorUtility.SetDirty(zonesContainer);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log(
            "[LELDOOM] Optimized & organized Arena scene: fitted 3D RainExclusionZone boxes (House1, House2, Metal_Tower_Cabin, Tunnel, Trailer/Home_01), disabled redundant Terrain tree probe CPU work, and organized hierarchy. Press Ctrl+S to save!"
        );
    }

    private void OnEnable()
    {
        if (target is PsxPineWindController fan)
            fan.EnsureDefaultProfiles();

        EditorApplication.update += OnEditorTick;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorTick;
    }

    private void OnEditorTick()
    {
        if (Application.isPlaying)
            return;

        if (target is PsxPineWindController fan && fan.isActiveAndEnabled)
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }

    public override void OnInspectorGUI()
    {
        var fan = (PsxPineWindController)target;
        fan.EnsureDefaultProfiles();

        if (NeedsSceneHierarchyCleanup(fan))
        {
            EditorGUILayout.HelpBox(
                "Arena Scene Optimization & Rain Zones available: auto-fit 3D invisible RainExclusionZone boxes (Houses, Tower, Tunnel, Trailer) and clean hierarchy.",
                MessageType.Warning
            );
            GUI.backgroundColor = new Color(1f, 0.85f, 0.35f);
            if (GUILayout.Button("Optimize Scene & Spawn Rain Exclusion Boxes (1-Click)", GUILayout.Height(28f)))
            {
                OrganizeArenaHierarchy(fan);
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.Space(6f);
        }

        EditorGUILayout.HelpBox(
            "Rotate 'PSXTreeWind' in the Scene View (E key) to aim wind direction!\n"
                + "Click any of the 5 Wind Profiles below to drive Trees, Ground Foliage (Grass/Flowers/Shrubs), Rain slant/speed, and Sky Clouds together.\n"
                + "Atmospheric Fog is now handled separately by 'ArenaFog' (ArenaFogController).",
            MessageType.Info
        );

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Quick Preview — 5 Wind Profiles", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        for (int i = 0; i < 3; i++)
        {
            bool isActive = (int)fan.activeProfile == i;
            GUI.backgroundColor = isActive ? new Color(0.45f, 1f, 0.65f) : Color.white;
            if (GUILayout.Button(PresetButtonLabels[i], GUILayout.Height(24f)))
            {
                Undo.RecordObject(fan, "Apply Wind Profile");
                fan.ApplyProfile(i, instant: !Application.isPlaying);
                EditorUtility.SetDirty(fan);
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        for (int i = 3; i < 5; i++)
        {
            bool isActive = (int)fan.activeProfile == i;
            GUI.backgroundColor = isActive ? new Color(0.45f, 1f, 0.65f) : Color.white;
            if (GUILayout.Button(PresetButtonLabels[i], GUILayout.Height(24f)))
            {
                Undo.RecordObject(fan, "Apply Wind Profile");
                fan.ApplyProfile(i, instant: !Application.isPlaying);
                EditorUtility.SetDirty(fan);
            }
        }
        GUI.backgroundColor = Color.white;
        if (GUILayout.Button("Random Yaw", GUILayout.Height(24f)))
        {
            Undo.RecordObject(fan.transform, "Randomize Wind Yaw");
            fan.RandomizeDirection();
            EditorUtility.SetDirty(fan.transform);
        }
        EditorGUILayout.EndHorizontal();

        GUI.backgroundColor = Color.white;
        EditorGUILayout.LabelField(
            $"Live Wind Output: {fan.CurrentLiveWind:0.00}  |  Gust Surge: {fan.CurrentGustBurst * 100f:0}%",
            EditorStyles.miniLabel
        );
        EditorGUILayout.Space(4f);

        DrawDefaultInspector();
    }
}

/// <summary>
/// Custom Inspector for RainChance ('Rain' object) to auto-fit or add 3D invisible RainExclusionZone boxes.
/// </summary>
[CustomEditor(typeof(RainChance))]
public class RainChanceEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8f);
        EditorGUILayout.HelpBox(
            $"Zero-Physics 3D Rain Exclusion Boxes (Active in Scene: {RainExclusionZone.ActiveZoneCount})\n"
                + "Rain particles inside any 'RainExclusionZone' box are masked out on the GPU (0 PhysX collisions, rain still visible outside windows!).\n"
                + "Note: Zones are also auto-created at runtime if you haven't saved them into the scene yet.",
            MessageType.Info
        );

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Auto-Fit Building Rain Boxes", GUILayout.Height(26f)))
        {
            GameObject container = RainExclusionZone.EnsureArenaZonesExist(forceRebuild: true);
            if (container)
            {
                Selection.activeGameObject = container;
                EditorGUIUtility.PingObject(container);
                EditorSceneManager.MarkSceneDirty(container.scene);
            }
            SceneView.RepaintAll();
        }

        if (GUILayout.Button("+ Add Custom No-Rain Box", GUILayout.Height(26f)))
        {
            PsxPineWindControllerEditor.CreateCustomRainExclusionBox();
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4f);
        if (GUILayout.Button("Select / Create Standalone 'ArenaFog' Controller", GUILayout.Height(24f)))
        {
            ArenaFogControllerEditor.SelectOrCreateFogController();
        }
    }
}

/// <summary>
/// Custom Inspector for standalone 'ArenaFog' (ArenaFogController), completely decoupled from PSXTreeWind.
/// </summary>
[CustomEditor(typeof(ArenaFogController))]
public class ArenaFogControllerEditor : Editor
{
    public static ArenaFogController SelectOrCreateFogController()
    {
        ArenaFogController existing = Object.FindAnyObjectByType<ArenaFogController>(FindObjectsInactive.Include);
        if (!existing)
        {
            GameObject fogGo = new("ArenaFog");
            Undo.RegisterCreatedObjectUndo(fogGo, "Create ArenaFog Controller");

            GameObject lightingGroup = GameObject.Find("--- LIGHTING & FX ---");
            if (lightingGroup)
                fogGo.transform.SetParent(lightingGroup.transform, false);

            existing = fogGo.AddComponent<ArenaFogController>();
            existing.ApplyCurrentFogImmediate();
            EditorSceneManager.MarkSceneDirty(fogGo.scene);
        }
        else
        {
            existing.ApplyCurrentFogImmediate();
        }

        Selection.activeGameObject = existing.gameObject;
        EditorGUIUtility.PingObject(existing.gameObject);
        SceneView.RepaintAll();
        return existing;
    }

    public override void OnInspectorGUI()
    {
        var fog = (ArenaFogController)target;

        EditorGUILayout.HelpBox(
            "Standalone zero-cost Atmospheric Lighting Fog controller (separate from PSXTreeWind).\n"
                + "RainChance automatically notifies this object when rain starts/stops.",
            MessageType.Info
        );

        EditorGUILayout.BeginHorizontal();
        GUI.backgroundColor = !fog.IsRainingState ? new Color(0.55f, 0.85f, 1f) : Color.white;
        if (GUILayout.Button("Preview Clear Fog", GUILayout.Height(24f)))
        {
            fog.SetRainState(false, instant: true);
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = fog.IsRainingState ? new Color(0.55f, 0.85f, 1f) : Color.white;
        if (GUILayout.Button("Preview Rain Fog", GUILayout.Height(24f)))
        {
            fog.SetRainState(true, instant: true);
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = Color.white;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6f);
        DrawDefaultInspector();
    }
}
