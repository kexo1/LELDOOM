using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if URP
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
#if UNITY_2023_1_OR_NEWER
using UnityEngine.Rendering.RendererUtils;
#endif

namespace StylizedGrass
{
    public class GrassBendingFeature : ScriptableRendererFeature
    {
        [NoAutoStaticsCleanup]
        public class RenderBendVectors : ScriptableRenderPass
        {
            private const string profilerTag = "Render Grass Bending Vectors";
            private static ProfilingSampler profilerSampler = new ProfilingSampler(profilerTag);

            private GrassBendingFeature.Settings settings;
            
            public const int TexelsPerMeter = 1;
            private const float FRUSTUM_MULTIPLIER = 2f;

            //Rather than culling based on layers, only render shaders with this pass tag
            private const string LightModeTag = "GrassBender";

            private static readonly int vectorMapID = Shader.PropertyToID("_BendMap");
            private static readonly int vectorUVID = Shader.PropertyToID("_BendMapUV");
            private static readonly int _CameraForwardVector = Shader.PropertyToID("_CameraForwardVector");
        
            private static Vector4 rendererCoords;
            private static Vector4 cameraForwardvector;

            private static Matrix4x4 projection { set; get; }
            private static  Matrix4x4 view { set; get; }
        
            private static Vector3 centerPosition;
            private static int resolution;
            public static int CurrentResolution;
            private static float orthoSize;
            private static Bounds bounds;

            private static readonly Quaternion viewRotation = Quaternion.Euler(new Vector3(-90f, 0f, 0f));
            private static readonly Vector3 viewScale = new Vector3(1, 1, -1);
            private static readonly Color neutralVector = new Color(0.5f, 0f, 0.5f, 0f);
            private static Rect viewportRect;
        
            //Render pass
            FilteringSettings m_FilteringSettings;
            private readonly List<ShaderTagId> m_ShaderTagIdList = new List<ShaderTagId>()
            {
                new ShaderTagId(LightModeTag)
            };
            private static readonly Plane[] frustrumPlanes = new Plane[6];

            private class PassData
            {
                public TextureHandle bendMap;
                public RendererListHandle rendererListHandle;
                public Matrix4x4 view;
                public Matrix4x4 projection;
                public int resolution;
                public Vector4 rendererCoords;
                public Vector4 cameraForward;
                public Matrix4x4 restoreView;
                public Matrix4x4 restoreProj;
            }
            
            public RenderBendVectors(ref Settings settings)
            {
                this.settings = settings;
                m_FilteringSettings = new FilteringSettings(RenderQueueRange.all, -1);
            }
            
            public static int CalculateResolution(float size)
            {
                int res = Mathf.RoundToInt(size * TexelsPerMeter);
                res = Mathf.NextPowerOfTwo(res);
                res = Mathf.Clamp(res, 256, 4096);
            
                return res;
            }
            
            private static float SnapToTexel(float pos, float texelSize)
            {
                return Mathf.FloorToInt(pos / texelSize) * (texelSize) + (texelSize * 0.5f);
            }

            private static Vector3 SnapToTexel(Vector3 pos, float texelSizeX, float texelSizeZ)
            {
                return new Vector3(SnapToTexel(pos.x, texelSizeX), pos.y, SnapToTexel(pos.z, texelSizeZ));
            }
            
            //Important to snap the projection to the nearest texel. Otherwise pixel swimming is introduced when moving, due to bilinear filtering
            private static Vector3 StabilizeProjection(Vector3 pos, float texelSize)
            {
                float Snap(float coord, float cellSize) => Mathf.FloorToInt(coord / cellSize) * (cellSize) + (cellSize * 0.5f);

                return new Vector3(Snap(pos.x, texelSize), Snap(pos.y, texelSize), Snap(pos.z, texelSize));
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                if (cameraData == null || cameraData.camera == null) return;

                orthoSize = Mathf.Max(5, settings.renderRange) * 0.5f;
                resolution = CalculateResolution(orthoSize);
                CurrentResolution = resolution;

                centerPosition = cameraData.camera.transform.position + (cameraData.camera.transform.forward * orthoSize);
                centerPosition = StabilizeProjection(centerPosition, (orthoSize * 2f) / resolution);
                bounds = new Bounds(centerPosition, Vector3.one * orthoSize);

                centerPosition -= (Vector3.up * orthoSize * FRUSTUM_MULTIPLIER);

                projection = Matrix4x4.Ortho(-orthoSize, orthoSize, -orthoSize, orthoSize, 0.03f, orthoSize * FRUSTUM_MULTIPLIER * 2f);
                view = Matrix4x4.TRS(centerPosition, viewRotation, viewScale).inverse;

                viewportRect.width = resolution;
                viewportRect.height = resolution;

                GeometryUtility.CalculateFrustumPlanes(projection * view, frustrumPlanes);

                //Position/scale of projection. Converted to a UV in the shader
                rendererCoords.x = 1f - bounds.center.x - 1f + orthoSize;
                rendererCoords.y = 1f - bounds.center.z - 1f + orthoSize;
                rendererCoords.z = orthoSize * 2f;
                rendererCoords.w = 1f; //Enable in shader

                //Pass the camera's forward vector for perspective correction
                //This must be explicit, since during the shadow casting pass, the projection is that of the light (not the camera)
                cameraForwardvector = cameraData.camera.transform.forward;
                cameraForwardvector.w = 1f;

                DrawingSettings drawingSettings = CreateDrawingSettings(
                    m_ShaderTagIdList,
                    renderingData,
                    cameraData,
                    lightData,
                    SortingCriteria.RenderQueue | SortingCriteria.SortingLayer | SortingCriteria.QuantizedFrontToBack
                );
                drawingSettings.enableInstancing = UniversalRenderPipeline.asset != null && !UniversalRenderPipeline.asset.useSRPBatcher;
                //drawingSettings.enableDynamicBatching = true; //Overrides SRP Batcher
                drawingSettings.perObjectData = PerObjectData.None;

                var rtDesc = new TextureDesc(resolution, resolution)
                {
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    name = "_BendMap",
                    clearBuffer = true,
                    clearColor = neutralVector,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                TextureHandle bendMap = renderGraph.CreateTexture(rtDesc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(profilerTag, out var passData, profilerSampler))
                {
                    passData.bendMap = bendMap;
                    passData.view = view;
                    passData.projection = projection;
                    passData.resolution = resolution;
                    passData.rendererCoords = rendererCoords;
                    passData.cameraForward = cameraForwardvector;
                    passData.restoreView = cameraData.GetViewMatrix();
                    passData.restoreProj = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(0), false);

                    var rlParams = new RendererListParams(renderingData.cullResults, drawingSettings, m_FilteringSettings);
                    passData.rendererListHandle = renderGraph.CreateRendererList(rlParams);

                    builder.SetRenderAttachment(bendMap, 0, AccessFlags.Write);
                    builder.UseRendererList(passData.rendererListHandle);
                    builder.AllowGlobalStateModification(true);
                    builder.SetGlobalTextureAfterPass(bendMap, vectorMapID);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        context.cmd.SetViewProjectionMatrices(data.view, data.projection);
                        context.cmd.SetViewport(new Rect(0, 0, data.resolution, data.resolution));
                        context.cmd.SetGlobalVector(vectorUVID, data.rendererCoords);
                        context.cmd.SetGlobalVector(_CameraForwardVector, data.cameraForward);

                        context.cmd.DrawRendererList(data.rendererListHandle);

                        //Restore
                        RenderingUtils.SetViewAndProjectionMatrices(context.cmd, data.restoreView, data.restoreProj, false);
                    });
                }
            }

            public override void OnCameraCleanup(CommandBuffer cmd)
            {
                //Disable processing in shader by setting the w-components to 0
                cameraForwardvector.w = 0f;
                cmd.SetGlobalVector(_CameraForwardVector, cameraForwardvector);
                rendererCoords.w = 0f;
                cmd.SetGlobalVector(vectorUVID, rendererCoords);
            }
            
            //Using data only from the matrices, to ensure what you're seeing closely represents them
            public static void DrawOrthographicViewGizmo()
            {
                Gizmos.matrix = Matrix4x4.identity;

                float near = frustrumPlanes[4].distance;
                float far = frustrumPlanes[5].distance;
                float height = near + far;

                Vector3 position = new Vector3(view.inverse.m03, view.inverse.m13 + (height * 0.5f), view.inverse.m23);
                Vector3 scale = new Vector3((frustrumPlanes[0].distance + frustrumPlanes[1].distance), height, frustrumPlanes[2].distance + frustrumPlanes[3].distance);

                //Gizmos.DrawSphere(new Vector3(view.inverse.m03, view.inverse.m13 + height, view.inverse.m23), 1f);
                Gizmos.DrawWireCube(position, scale);
                Gizmos.color = Color.white * 0.25f;
                Gizmos.DrawCube(position, scale);
            }
        }

        public static bool SRPBatcherEnabled()
        {
            return UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.useSRPBatcher;
        }
        
        RenderBendVectors m_ScriptablePass;

        [Serializable]
        public class Settings
        {
            [Min(10f)]
            public float renderRange = 50f;
            public bool ignoreSceneView;
        }

        public Settings settings = new Settings();

        public override void Create()
        {
            if(m_ScriptablePass == null) m_ScriptablePass = new RenderBendVectors(ref settings);
            
            m_ScriptablePass.renderPassEvent = RenderPassEvent.BeforeRendering;
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector("_BendMapUV", Vector4.zero);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var currentCam = renderingData.cameraData.camera;
            
            //Skip for any special use camera's (except scene view camera)
            if (currentCam.cameraType != CameraType.SceneView && (currentCam.cameraType == CameraType.Reflection || currentCam.cameraType == CameraType.Preview || currentCam.hideFlags != HideFlags.None)) return;
            
            if (settings.ignoreSceneView && currentCam.cameraType == CameraType.SceneView) return;

            renderer.EnqueuePass(m_ScriptablePass);
        }
    }
}
#endif