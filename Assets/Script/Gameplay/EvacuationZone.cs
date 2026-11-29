using System.Collections.Generic;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 撤离区：地面上的圆形标记 + 进度弧 + 光柱。玩家站进圈内会累积驻留时间，
    /// 走出圈时暂停累积（不清零）。只负责判定与表现，不决定胜负——
    /// 什么时候算通关由 <see cref="GameModeDirector"/> 读 <see cref="HeldSeconds"/> 决定。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EvacuationZone : MonoBehaviour
    {
        [Header("范围")]
        [Tooltip("撤离半径（米）")]
        [SerializeField, Min(0.5f)] private float radius = 4f;
        [Tooltip("需要驻留的秒数")]
        [SerializeField, Min(1f)] private float holdSeconds = 20f;

        [Header("表现")]
        [SerializeField] private Color idleColor = new Color(0.84f, 0.19f, 0.09f, 0.45f);
        [SerializeField] private Color progressColor = new Color(1f, 0.42f, 0.16f, 0.95f);
        [SerializeField] private Color insideColor = new Color(1f, 0.58f, 0.22f, 1f);
        [SerializeField] private Color beamColor = new Color(0.95f, 0.30f, 0.12f, 0.22f);
        [SerializeField, Min(0f)] private float lightIntensity = 1.2f;
        [SerializeField, Min(0f)] private float lightRange = 9f;

        private const int Segments = 48;

        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly List<Texture2D> ownedTextures = new List<Texture2D>();

        private Mesh ringMesh;
        private MeshRenderer ringRenderer;
        private Transform ringTransform;
        private MeshFilter ringFilter;

        private Renderer beamRenderer;
        private Transform beamTransform;

        private Light glowLight;

        private Color[] ringColors;
        private float held;
        private bool inside;
        private bool operating = true;
        private int lastPaintedSegments = -1;
        private bool lastInside;
        private float pulse;

        /// <summary>撤离半径（米）。</summary>
        public float Radius => radius;

        /// <summary>需要的驻留时长（秒）。</summary>
        public float HoldSeconds => holdSeconds;

        /// <summary>当前已经驻留的秒数。</summary>
        public float HeldSeconds => held;

        /// <summary>驻留进度 0..1。</summary>
        public float Progress01 => holdSeconds <= 0f ? 1f : Mathf.Clamp01(held / holdSeconds);

        /// <summary>玩家当前是否在圈内。</summary>
        public bool PlayerInside => inside;

        /// <summary>圆心（世界坐标，Y 取地面）。</summary>
        public Vector3 Center => transform.position;

        /// <summary>到圆心的水平距离。</summary>
        public float DistanceTo(Vector3 worldPosition)
        {
            Vector3 delta = worldPosition - transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        /// <summary>某个世界坐标是否在撤离区内（只看水平距离）。</summary>
        public bool Contains(Vector3 worldPosition)
        {
            return DistanceTo(worldPosition) <= radius;
        }

        /// <summary>清空驻留进度（重开/切换模式时用）。</summary>
        public void ResetProgress()
        {
            held = 0f;
            inside = false;
            lastPaintedSegments = -1;
            lastInside = false;
            Paint();
        }

        /// <summary>暂停或恢复计时与表现（结算后冻结）。</summary>
        public void SetOperating(bool value)
        {
            operating = value;
        }

        /// <summary>由导演每帧驱动。</summary>
        public void Tick(float deltaTime, Vector3 playerPosition)
        {
            if (!operating) return;

            inside = Contains(playerPosition);
            if (inside) held = Mathf.Min(holdSeconds, held + deltaTime);

            int painted = Mathf.CeilToInt(Progress01 * Segments);
            if (painted != lastPaintedSegments || inside != lastInside) Paint();
        }

        private void Awake()
        {
            BuildVisuals();
        }

        private void OnEnable()
        {
            if (ringMesh == null) BuildVisuals();
        }

        private void OnValidate()
        {
            radius = Mathf.Max(0.5f, radius);
            holdSeconds = Mathf.Max(1f, holdSeconds);

#if UNITY_EDITOR
            if (!isActiveAndEnabled) return;
            if (Application.isPlaying) return;

            UnityEditor.EditorApplication.delayCall -= EditorRebuild;
            UnityEditor.EditorApplication.delayCall += EditorRebuild;
#endif
        }

#if UNITY_EDITOR
        private void EditorRebuild()
        {
            if (this == null || Application.isPlaying) return;
            BuildVisuals();
        }
#endif

        private void LateUpdate()
        {
            if (ringTransform == null) return;

            // 光柱朝向相机，站在圈内时轻微呼吸
            Camera camera = Camera.main;
            if (beamTransform != null && camera != null)
            {
                Vector3 forward = beamTransform.position - camera.transform.position;
                forward.y = 0f;
                if (forward.sqrMagnitude > 0.0001f)
                {
                    beamTransform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
                }
            }

            pulse += Time.deltaTime;
            if (ringRenderer != null && ringColors != null)
            {
                // 圆环整体在圈内时亮一档，给「已进入」一个立刻可读的反馈
                float breathe = 0.9f + 0.1f * Mathf.Sin(pulse * 3f);
                ringRenderer.transform.localScale = Vector3.one * (inside ? 1.02f * breathe : 1f);
            }

            if (glowLight != null)
            {
                float target = inside ? lightIntensity : lightIntensity * 0.45f;
                glowLight.intensity = Mathf.Lerp(glowLight.intensity, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
            }

            if (beamRenderer != null)
            {
                Color color = beamRenderer.sharedMaterial != null ? beamRenderer.sharedMaterial.color : beamColor;
                color.a = inside ? beamColor.a * 2.4f : beamColor.a;
                color.a *= 0.85f + 0.15f * Mathf.Sin(pulse * 2.2f);
                beamRenderer.sharedMaterial.color = color;
            }
        }

        private void OnDestroy()
        {
            ReleaseOwnedAssets();
        }

        /// <summary>销毁本组件创建（未随场景序列化）的网格、材质与贴图。</summary>
        private void ReleaseOwnedAssets()
        {
            for (int i = 0; i < ownedMeshes.Count; i++) SafeDestroy(ownedMeshes[i]);
            ownedMeshes.Clear();

            for (int i = 0; i < ownedMaterials.Count; i++) SafeDestroy(ownedMaterials[i]);
            ownedMaterials.Clear();

            for (int i = 0; i < ownedTextures.Count; i++) SafeDestroy(ownedTextures[i]);
            ownedTextures.Clear();
        }

        private static void SafeDestroy(Object target)
        {
            if (target == null) return;

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void BuildVisuals()
        {
            ClearVisuals();
            ReleaseOwnedAssets();

            ringTransform = null;
            ringFilter = null;
            ringRenderer = null;
            beamRenderer = null;
            beamTransform = null;
            glowLight = null;
            ringColors = null;
            lastPaintedSegments = -1;

            BuildRing();
            BuildBeam();
            BuildLight();

            lastInside = inside;
            Paint();
        }

        private void ClearVisuals()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name != "Ring" && child.name != "Beam" && child.name != "GlowLight") continue;

                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }

        private void BuildRing()
        {
            var go = new GameObject("Ring");
            go.hideFlags = HideFlags.DontSave; // 预览物件不写进场景/预制体
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.025f, 0f);
            ringTransform = go.transform;

            ringFilter = go.AddComponent<MeshFilter>();
            ringRenderer = go.AddComponent<MeshRenderer>();
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;
            ringRenderer.lightProbeUsage = LightProbeUsage.Off;

            ringMesh = new Mesh { name = "EvacuationRing", hideFlags = HideFlags.DontSave };
            ownedMeshes.Add(ringMesh);
            ringFilter.sharedMesh = ringMesh;

            Material material = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            material.renderQueue = 3000;
            material.hideFlags = HideFlags.DontSave;
            ownedMaterials.Add(material);
            ringRenderer.sharedMaterial = material;

            BuildRingGeometry();
        }

        private void BuildRingGeometry()
        {
            int ringVertexCount = Segments * 4;
            int discVertexCount = Segments + 2;
            int total = ringVertexCount + discVertexCount;

            var vertices = new Vector3[total];
            var uvs = new Vector2[total];
            var colors = new Color[total];
            var triangles = new int[(Segments * 6) + (Segments * 3)];

            float inner = radius * 0.86f;
            float outer = radius;
            float discRadius = radius * 0.84f;

            int v = 0;
            for (int i = 0; i < Segments; i++)
            {
                float a0 = (i / (float)Segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)Segments) * Mathf.PI * 2f;

                Vector3 dir0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 dir1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));

                vertices[v + 0] = dir0 * inner;
                vertices[v + 1] = dir1 * inner;
                vertices[v + 2] = dir1 * outer;
                vertices[v + 3] = dir0 * outer;

                uvs[v + 0] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(0f, 1f);

                colors[v + 0] = idleColor;
                colors[v + 1] = idleColor;
                colors[v + 2] = idleColor;
                colors[v + 3] = idleColor;

                int t = i * 6;
                triangles[t + 0] = v + 0;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 0;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;

                v += 4;
            }

            // 内部淡色圆盘：让整个区域在俯视角下比一圈线更易读
            int center = v;
            vertices[center] = Vector3.zero;
            uvs[center] = new Vector2(0.5f, 0.5f);
            colors[center] = new Color(idleColor.r, idleColor.g, idleColor.b, idleColor.a * 0.30f);

            for (int i = 0; i <= Segments; i++)
            {
                float angle = (i % Segments) / (float)Segments * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[center + 1 + i] = dir * discRadius;
                uvs[center + 1 + i] = new Vector2(dir.x * 0.5f + 0.5f, dir.z * 0.5f + 0.5f);
                colors[center + 1 + i] = new Color(idleColor.r, idleColor.g, idleColor.b, idleColor.a * 0.14f);
            }

            int discBase = Segments * 6;
            for (int i = 0; i < Segments; i++)
            {
                int t = discBase + i * 3;
                triangles[t + 0] = center;
                triangles[t + 1] = center + 1 + i + 1;
                triangles[t + 2] = center + 1 + i;
            }

            ringMesh.Clear();
            ringMesh.vertices = vertices;
            ringMesh.uv = uvs;
            ringMesh.colors = colors;
            ringMesh.triangles = triangles;
            ringMesh.RecalculateBounds();

            ringColors = colors;
        }

        private void BuildBeam()
        {
            var go = new GameObject("Beam");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 3f, 0f);
            beamTransform = go.transform;

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

            beamRenderer = go.AddComponent<MeshRenderer>();
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;
            beamRenderer.lightProbeUsage = LightProbeUsage.Off;

            Material material = RuntimePrimitives.CreateAdditiveMaterial(beamColor);
            material.renderQueue = 3100;
            material.hideFlags = HideFlags.DontSave;

            // 加法面片必须有柔边贴图，否则会渲染成一整块硬边方形，把撤离区整个盖住
            Texture2D beamTexture = CreateBeamTexture();
            material.mainTexture = beamTexture;
            ownedTextures.Add(beamTexture);
            ownedMaterials.Add(material);
            beamRenderer.sharedMaterial = material;

            beamTransform.localScale = new Vector3(radius * 1.15f, 6f, 1f);
        }

        private static Texture2D CreateBeamTexture()
        {
            const int width = 64;
            const int height = 128;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
                name = "EvacuationBeam",
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                float vertical = Mathf.Pow(1f - v, 1.8f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v * 8f));

                for (int x = 0; x < width; x++)
                {
                    float u = x / (width - 1f);
                    float horizontal = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u * 2f - 1f)), 2.2f);
                    float alpha = Mathf.Clamp01(vertical * horizontal);
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private void BuildLight()
        {
            var go = new GameObject("GlowLight");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.4f, 0f);

            glowLight = go.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = progressColor;
            glowLight.range = lightRange;
            glowLight.intensity = lightIntensity * 0.45f;
            glowLight.shadows = LightShadows.None;
            glowLight.renderMode = LightRenderMode.ForcePixel;
        }

        /// <summary>按进度给圆环上色：已驻留的段用亮色，其余用待机色。</summary>
        private void Paint()
        {
            if (ringColors == null || ringMesh == null) return;

            int painted = Mathf.Clamp(Mathf.CeilToInt(Progress01 * Segments), 0, Segments);
            Color hot = inside ? insideColor : progressColor;

            for (int i = 0; i < Segments; i++)
            {
                Color color = i < painted ? hot : idleColor;
                int v = i * 4;
                ringColors[v + 0] = color;
                ringColors[v + 1] = color;
                ringColors[v + 2] = color;
                ringColors[v + 3] = color;
            }

            ringMesh.colors = ringColors;
            lastPaintedSegments = painted;
            lastInside = inside;
        }
    }
}
