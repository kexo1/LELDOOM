using UnityEngine;

/// <summary>
/// Generates a soft, hazy volumetric light cone along +Z (matching a Spot Light's forward axis)
/// so headlights or lamps visibly pierce through fog with near-zero GPU cost.
/// </summary>
[ExecuteAlways]
public class VolumetricLightBeam : MonoBehaviour
{
    [Header("Beam Shape")]
    [SerializeField]
    private float beamLength = 10f;

    [SerializeField]
    private float nearRadius = 0.14f;

    [SerializeField]
    private float farRadius = 2.6f;

    [SerializeField, Range(12, 48)]
    private int segments = 28;

    [Header("Appearance")]
    [SerializeField]
    private Material beamMaterialTemplate;

    [SerializeField]
    private Color beamColor = new(1f, 0.93f, 0.58f, 0.28f);

    [SerializeField, Range(0f, 3f)]
    private float intensity = 0.9f;

    [SerializeField, Range(0.5f, 6f)]
    private float edgeSoftness = 2.3f;

    [SerializeField, Range(0.5f, 4f)]
    private float distanceFalloff = 1.6f;

    [SerializeField, Range(0f, 0.8f)]
    private float fogWispStrength = 0.35f;

    private static readonly int BeamColorId = Shader.PropertyToID("_BeamColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
    private static readonly int DistanceFadeId = Shader.PropertyToID("_DistanceFade");
    private static readonly int NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");

    private Mesh coneMesh;
    private Material beamMaterial;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;

    private void OnEnable()
    {
        EnsureComponents();
        RebuildMesh();
        ApplyMaterialProperties();
    }

    private void OnValidate()
    {
        beamLength = Mathf.Max(0.2f, beamLength);
        nearRadius = Mathf.Max(0.01f, nearRadius);
        farRadius = Mathf.Max(nearRadius + 0.05f, farRadius);

        if (isActiveAndEnabled)
        {
            EnsureComponents();
            RebuildMesh();
            ApplyMaterialProperties();
        }
    }

    private void OnDestroy()
    {
        if (coneMesh)
        {
            if (Application.isPlaying)
                Destroy(coneMesh);
            else
                DestroyImmediate(coneMesh);
        }

        if (beamMaterial)
        {
            if (Application.isPlaying)
                Destroy(beamMaterial);
            else
                DestroyImmediate(beamMaterial);
        }
    }

    private void EnsureComponents()
    {
        Transform child = transform.Find("VolumetricBeamMesh");
        GameObject beamObj;
        if (!child)
        {
            beamObj = new GameObject("VolumetricBeamMesh");
            beamObj.hideFlags = HideFlags.DontSave;
            beamObj.transform.SetParent(transform, false);
        }
        else
        {
            beamObj = child.gameObject;
            beamObj.hideFlags = HideFlags.DontSave;
        }

        // Counteract non-1 parent scale (e.g. Lamps scaled 100x) so beamLength/radii stay in exact world meters
        Vector3 parentScale = transform.lossyScale;
        beamObj.transform.localScale = new Vector3(
            Mathf.Abs(parentScale.x) > 0.0001f ? 1f / parentScale.x : 1f,
            Mathf.Abs(parentScale.y) > 0.0001f ? 1f / parentScale.y : 1f,
            Mathf.Abs(parentScale.z) > 0.0001f ? 1f / parentScale.z : 1f
        );

        if (!beamObj.TryGetComponent(out meshFilter))
            meshFilter = beamObj.AddComponent<MeshFilter>();
        if (!beamObj.TryGetComponent(out meshRenderer))
            meshRenderer = beamObj.AddComponent<MeshRenderer>();

        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        if (!beamMaterial)
        {
            if (beamMaterialTemplate)
            {
                beamMaterial = new Material(beamMaterialTemplate) { hideFlags = HideFlags.DontSave };
                meshRenderer.sharedMaterial = beamMaterial;
            }
            else
            {
                Shader shader = Shader.Find("LELDOOM/Volumetric Light Beam");
                if (shader)
                {
                    beamMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                    meshRenderer.sharedMaterial = beamMaterial;
                }
            }
        }
    }

    private void RebuildMesh()
    {
        if (!meshFilter)
            return;

        if (!coneMesh)
        {
            coneMesh = new Mesh { name = "VolumetricBeamCone", hideFlags = HideFlags.DontSave };
        }
        else
        {
            coneMesh.Clear();
        }

        int ringCount = segments + 1;
        Vector3[] verts = new Vector3[ringCount * 2];
        Vector3[] norms = new Vector3[ringCount * 2];
        Vector2[] uvs = new Vector2[ringCount * 2];
        int[] tris = new int[segments * 6];

        float slope = (farRadius - nearRadius) / beamLength;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float angle = u * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            Vector3 normal = new Vector3(cos, sin, -slope).normalized;

            int nearIdx = i;
            int farIdx = ringCount + i;

            verts[nearIdx] = new Vector3(cos * nearRadius, sin * nearRadius, 0f);
            verts[farIdx] = new Vector3(cos * farRadius, sin * farRadius, beamLength);

            norms[nearIdx] = normal;
            norms[farIdx] = normal;

            uvs[nearIdx] = new Vector2(u, 0f);
            uvs[farIdx] = new Vector2(u, 1f);
        }

        int t = 0;
        for (int i = 0; i < segments; i++)
        {
            int n0 = i;
            int n1 = i + 1;
            int f0 = ringCount + i;
            int f1 = ringCount + i + 1;

            tris[t++] = n0;
            tris[t++] = f0;
            tris[t++] = f1;

            tris[t++] = n0;
            tris[t++] = f1;
            tris[t++] = n1;
        }

        coneMesh.vertices = verts;
        coneMesh.normals = norms;
        coneMesh.uv = uvs;
        coneMesh.triangles = tris;
        coneMesh.RecalculateBounds();
        meshFilter.sharedMesh = coneMesh;
    }

    private void ApplyMaterialProperties()
    {
        if (!beamMaterial)
            return;
        beamMaterial.SetColor(BeamColorId, beamColor);
        beamMaterial.SetFloat(IntensityId, intensity);
        beamMaterial.SetFloat(FresnelPowerId, edgeSoftness);
        beamMaterial.SetFloat(DistanceFadeId, distanceFalloff);
        beamMaterial.SetFloat(NoiseStrengthId, fogWispStrength);
    }
}
