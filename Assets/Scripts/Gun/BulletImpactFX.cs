using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Scene-scoped, zero-allocation pool for crisp bullet impact sparks/debris and bullet hole decals.
/// Replaces flat pixelated dust puffs with directional surface sparks + pooled surface-aligned bullet holes.
/// </summary>
[NoAutoStaticsCleanup]
public class BulletImpactFX : MonoBehaviour
{
    private const int SparkPoolSize = 14;
    private const int DecalPoolSize = 64;

    private static BulletImpactFX instance;

    private readonly ParticleSystem[] sparkPool = new ParticleSystem[SparkPoolSize];
    private int nextSparkIndex;

    private readonly Transform[] decalPool = new Transform[DecalPoolSize];
    private int nextDecalIndex;

    private Mesh sharedQuadMesh;
    private Texture2D softCircleTex;
    private Material sparkMaterial;
    private Material smokeMaterial;
    private Material decalMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static void SpawnImpact(
        Vector3 point,
        Vector3 normal,
        Transform hitSurface,
        bool spawnParticles = true,
        bool spawnDecal = true
    )
    {
        if (!spawnParticles && !spawnDecal)
            return;

        BulletImpactFX fx = EnsureInstance();
        if (!fx)
            return;

        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;

        if (spawnParticles)
            fx.SpawnSparkBurst(point, n);

        if (spawnDecal)
            fx.SpawnBulletHole(point, n, hitSurface);
    }

    private static BulletImpactFX EnsureInstance()
    {
        if (instance)
            return instance;

        var go = new GameObject("[BulletImpactFX]");
        instance = go.AddComponent<BulletImpactFX>();
        instance.Initialize();
        return instance;
    }

    private void OnDestroy()
    {
        if (sharedQuadMesh)
            Destroy(sharedQuadMesh);
        if (softCircleTex)
            Destroy(softCircleTex);
        if (sparkMaterial)
            Destroy(sparkMaterial);
        if (smokeMaterial)
            Destroy(smokeMaterial);

        if (instance == this)
            instance = null;
    }

    private void Initialize()
    {
        sharedQuadMesh = BuildUnitQuad();
        softCircleTex = BuildSoftCircleTexture();

        // Load authored Resources/BulletHoleDecal.mat (URP/Unlit transparent + bullet_hole.png)
        decalMaterial = Resources.Load<Material>("BulletHoleDecal");

        // Lightweight URP Particle Unlit materials for hot sparks & tight impact puff
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!particleShader)
            particleShader = Shader.Find("Universal Render Pipeline/Unlit");

        sparkMaterial = new Material(particleShader) { name = "BulletSparkMat" };
        ConfigureAdditiveParticleMaterial(sparkMaterial, new Color(1f, 0.82f, 0.35f, 1f));
        sparkMaterial.SetTexture("_BaseMap", softCircleTex);

        smokeMaterial = new Material(particleShader) { name = "BulletDustMat" };
        ConfigureAlphaParticleMaterial(smokeMaterial, new Color(0.55f, 0.50f, 0.44f, 0.48f));
        smokeMaterial.SetTexture("_BaseMap", softCircleTex);

        for (int i = 0; i < SparkPoolSize; i++)
            sparkPool[i] = CreateImpactEffectInstance(i);

        for (int i = 0; i < DecalPoolSize; i++)
            decalPool[i] = CreateDecalInstance(i);
    }

    private void SpawnSparkBurst(Vector3 point, Vector3 normal)
    {
        ParticleSystem ps = sparkPool[nextSparkIndex];
        nextSparkIndex = (nextSparkIndex + 1) % SparkPoolSize;
        if (!ps)
            return;

        Transform tr = ps.transform;
        tr.SetPositionAndRotation(point + normal * 0.02f, Quaternion.LookRotation(normal));
        ps.gameObject.SetActive(true);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.Play(true);
    }

    private void SpawnBulletHole(Vector3 point, Vector3 normal, Transform hitSurface)
    {
        if (
            hitSurface
            && (
                hitSurface.gameObject.layer == 3
                || hitSurface.CompareTag("Player")
                || hitSurface.GetComponentInParent<PlayerMovement>() != null
            )
        )
            return;

        Transform decal = decalPool[nextDecalIndex];
        nextDecalIndex = (nextDecalIndex + 1) % DecalPoolSize;

        // If a previous dynamic prop owning this decal was destroyed, rebuild the slot
        if (!decal)
        {
            decal = CreateDecalInstance(nextDecalIndex);
            decalPool[(nextDecalIndex - 1 + DecalPoolSize) % DecalPoolSize] = decal;
        }

        // Stick to dynamic Rigidbodies; keep static world decals parented to our pool root
        bool stickToDynamic = hitSurface && hitSurface.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic;
        decal.SetParent(stickToDynamic ? hitSurface : transform, true);

        Quaternion baseRot = Quaternion.LookRotation(-normal);
        Quaternion randomSpin = Quaternion.AngleAxis(Random.Range(0f, 360f), normal);
        decal.SetPositionAndRotation(point + normal * 0.012f, randomSpin * baseRot);

        float size = Random.Range(0.15f, 0.22f);
        decal.localScale = stickToDynamic
            ? new Vector3(
                size / Mathf.Max(0.01f, Mathf.Abs(hitSurface.lossyScale.x)),
                size / Mathf.Max(0.01f, Mathf.Abs(hitSurface.lossyScale.y)),
                size / Mathf.Max(0.01f, Mathf.Abs(hitSurface.lossyScale.z))
            )
            : new Vector3(size, size, size);

        decal.gameObject.SetActive(true);
    }

    private ParticleSystem CreateImpactEffectInstance(int idx)
    {
        // Root emitter: fast hot metallic/concrete sparks bursting along +Z (surface normal)
        var root = new GameObject($"ImpactBurst_{idx}");
        root.transform.SetParent(transform, false);

        ParticleSystem sparks = root.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = sparks.main;
        main.duration = 0.35f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
        main.gravityModifier = 1.4f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 18;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.92f, 0.55f, 1f),
            new Color(1f, 0.50f, 0.14f, 1f)
        );

        var emission = sparks.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 7, 11) });

        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 36f;
        shape.radius = 0.02f;

        var sizeOverLife = sparks.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        var sparkRenderer = root.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.045f;
        sparkRenderer.lengthScale = 1.6f;
        sparkRenderer.sharedMaterial = sparkMaterial;
        sparkRenderer.shadowCastingMode = ShadowCastingMode.Off;
        sparkRenderer.receiveShadows = false;

        // Sub-emitter child: brief crisp impact flash + tight micro-debris puff
        var dustObj = new GameObject("MicroDust");
        dustObj.transform.SetParent(root.transform, false);
        ParticleSystem dust = dustObj.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var dMain = dust.main;
        dMain.duration = 0.4f;
        dMain.loop = false;
        dMain.playOnAwake = false;
        dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
        dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.0f);
        dMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        dMain.gravityModifier = 0.15f;
        dMain.simulationSpace = ParticleSystemSimulationSpace.World;
        dMain.maxParticles = 6;
        dMain.startColor = new Color(0.62f, 0.57f, 0.50f, 0.42f);

        var dEmission = dust.emission;
        dEmission.rateOverTime = 0f;
        dEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 3, 5) });

        var dShape = dust.shape;
        dShape.shapeType = ParticleSystemShapeType.Cone;
        dShape.angle = 45f;
        dShape.radius = 0.03f;

        var dCol = dust.colorOverLifetime;
        dCol.enabled = true;
        Gradient g = new();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.gray, 1f) },
            new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        dCol.color = g;

        var dustRenderer = dustObj.GetComponent<ParticleSystemRenderer>();
        dustRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        dustRenderer.sharedMaterial = smokeMaterial;
        dustRenderer.shadowCastingMode = ShadowCastingMode.Off;
        dustRenderer.receiveShadows = false;

        root.SetActive(false);
        return sparks;
    }

    private Transform CreateDecalInstance(int idx)
    {
        var go = new GameObject($"BulletHole_{idx}", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.layer = 2; // Ignore Raycast so bullets never collide with previous bullet holes

        go.GetComponent<MeshFilter>().sharedMesh = sharedQuadMesh;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = decalMaterial;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

        go.SetActive(false);
        return go.transform;
    }

    private static Mesh BuildUnitQuad()
    {
        var mesh = new Mesh { name = "BulletHoleQuad" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f),
        };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        mesh.normals = new[] { -Vector3.forward, -Vector3.forward, -Vector3.forward, -Vector3.forward };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D BuildSoftCircleTexture()
    {
        const int sz = 32;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            name = "SoftImpactDot",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        float half = (sz - 1) * 0.5f;
        Color[] pixels = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                pixels[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private static void ConfigureAdditiveParticleMaterial(Material mat, Color color)
    {
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 2f); // Additive
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.One);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetColor("_BaseColor", color);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void ConfigureAlphaParticleMaterial(Material mat, Color color)
    {
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f); // Alpha
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetColor("_BaseColor", color);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }
}
