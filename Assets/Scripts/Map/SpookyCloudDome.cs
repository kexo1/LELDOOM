using UnityEngine;

/// <summary>
/// Renders a seamless, 1-draw-call spooky wind-driven storm cloud canopy across the entire sky
/// using LELDOOM/Spooky Cloud (zero particle quads, zero box edges, zero bubbles, zero spawn pop-in).
/// </summary>
[ExecuteAlways]
public class SpookyCloudDome : MonoBehaviour
{
    [SerializeField]
    private Material cloudMaterial;

    [SerializeField]
    private float domeRadius = 115f;

    [SerializeField]
    private float domeHeight = 42f;

    [SerializeField]
    private bool followCamera = true;

    private Mesh domeMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Transform mainCamTransform;
    private Vector2 lastFollowedXZ = new(float.NaN, float.NaN);

    private void OnEnable()
    {
        EnsureComponents();
        RebuildDomeMesh();
    }

    private void OnValidate()
    {
        domeRadius = Mathf.Clamp(domeRadius, 40f, 140f);
        domeHeight = Mathf.Clamp(domeHeight, 15f, 90f);
        if (isActiveAndEnabled)
        {
            EnsureComponents();
            RebuildDomeMesh();
        }
    }

    private void LateUpdate()
    {
        if (!followCamera || !Application.isPlaying)
            return;

        if (!mainCamTransform)
        {
            Camera cam = SceneCache.PlayerCamera;
            if (!cam)
                cam = Camera.main;
            if (cam)
                mainCamTransform = cam.transform;
        }

        if (mainCamTransform)
        {
            Vector3 p = mainCamTransform.position;
            float dx = p.x - lastFollowedXZ.x;
            float dz = p.z - lastFollowedXZ.y;
            // Only dirty the 115m sky dome transform bounds when viewer moves > 0.5m horizontally
            if (float.IsNaN(lastFollowedXZ.x) || (dx * dx + dz * dz) > 0.25f)
            {
                lastFollowedXZ = new Vector2(p.x, p.z);
                transform.position = new Vector3(p.x, 0f, p.z);
            }
        }
    }

    private void OnDestroy()
    {
        if (domeMesh)
        {
            if (Application.isPlaying)
                Destroy(domeMesh);
            else
                DestroyImmediate(domeMesh);
        }
    }

    private void EnsureComponents()
    {
        if (!TryGetComponent(out meshFilter))
            meshFilter = gameObject.AddComponent<MeshFilter>();
        if (!TryGetComponent(out meshRenderer))
            meshRenderer = gameObject.AddComponent<MeshRenderer>();

        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        if (cloudMaterial)
            meshRenderer.sharedMaterial = cloudMaterial;
    }

    private void RebuildDomeMesh()
    {
        if (!meshFilter)
            return;

        if (!domeMesh)
            domeMesh = new Mesh { name = "SpookyCloudDomeMesh", hideFlags = HideFlags.DontSave };
        else
            domeMesh.Clear();

        const int slices = 32;
        const int rings = 8;

        int vertCount = 1 + rings * (slices + 1);
        Vector3[] verts = new Vector3[vertCount];
        int[] tris = new int[slices * 3 + (rings - 1) * slices * 6];

        // Zenith vertex
        verts[0] = new Vector3(0f, domeHeight, 0f);

        int v = 1;
        for (int r = 1; r <= rings; r++)
        {
            float t = (float)r / rings; // 0 = zenith, 1 = horizon rim
            float angle = t * Mathf.PI * 0.48f; // curves gently down near horizon
            float radius = Mathf.Sin(angle) * domeRadius;
            float y = Mathf.Cos(angle) * domeHeight;

            for (int s = 0; s <= slices; s++)
            {
                float phi = (float)s / slices * Mathf.PI * 2f;
                verts[v++] = new Vector3(Mathf.Cos(phi) * radius, y, Mathf.Sin(phi) * radius);
            }
        }

        int idx = 0;
        // Top cap (inward-facing triangles)
        for (int s = 0; s < slices; s++)
        {
            tris[idx++] = 0;
            tris[idx++] = 1 + s;
            tris[idx++] = 1 + s + 1;
        }

        // Remaining rings
        int stride = slices + 1;
        for (int r = 0; r < rings - 1; r++)
        {
            int ringStart = 1 + r * stride;
            int nextRingStart = ringStart + stride;
            for (int s = 0; s < slices; s++)
            {
                int a = ringStart + s;
                int b = ringStart + s + 1;
                int c = nextRingStart + s;
                int d = nextRingStart + s + 1;

                tris[idx++] = a;
                tris[idx++] = c;
                tris[idx++] = b;

                tris[idx++] = b;
                tris[idx++] = c;
                tris[idx++] = d;
            }
        }

        domeMesh.vertices = verts;
        domeMesh.triangles = tris;
        domeMesh.RecalculateBounds();
        meshFilter.sharedMesh = domeMesh;
    }
}
