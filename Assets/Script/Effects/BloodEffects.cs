using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Effects
{
    /// <summary>
    /// 运行时血效工厂：一个场景内共享的血滴粒子喷射器，加上断口用的地面血泊/血条。
    /// 贴图与材质都在首次使用时用代码生成，不依赖任何美术资源；
    /// 所有物件都挂在场景根下的容器里，不随尸体移动。
    /// </summary>
    public static class BloodEffects
    {
        /// <summary>空中血滴颜色。</summary>
        public static readonly Color SprayColor = new Color(0.78f, 0.06f, 0.06f, 1f);

        /// <summary>地面血泊颜色。</summary>
        public static readonly Color StainColor = new Color(0.46f, 0.025f, 0.02f, 0.86f);

        /// <summary>血条颜色（更暗更透，避免看起来像放射状的光斑）。</summary>
        public static readonly Color StreakColor = new Color(0.40f, 0.02f, 0.015f, 0.55f);

        /// <summary>断口截面颜色（暗红、无光照）。</summary>
        public static readonly Color FleshColor = new Color(0.42f, 0.04f, 0.032f, 1f);

        private static Emitter emitter;
        private static Material poolMaterial;
        private static Material streakMaterial;
        private static Mesh quadMesh;
        private static Material fleshMaterial;

        /// <summary>断口盖片用的暗红材质（共享，不随单个尸体销毁）。</summary>
        public static Material FleshMaterial
        {
            get
            {
                if (fleshMaterial == null) fleshMaterial = RuntimePrimitives.CreateUnlitMaterial(FleshColor);
                return fleshMaterial;
            }
        }

        /// <summary>
        /// 从断口喷一簇血滴。<paramref name="direction"/> 是断口朝外的方向，
        /// 实际喷射会在它周围散开，粒子受重力下落。
        /// </summary>
        public static void EmitJet(
            Vector3 position,
            Vector3 direction,
            int count,
            float speedMin = 1.5f,
            float speedMax = 3.6f,
            float sizeMin = 0.045f,
            float sizeMax = 0.13f)
        {
            if (count <= 0) return;

            Emitter host = EnsureEmitter();
            host.Emit(position, direction, count, speedMin, speedMax, sizeMin, sizeMax);
        }

        /// <summary>
        /// 在断口下方的地面上生成一块会逐渐扩大的血泊，并按 <paramref name="streakCount"/>
        /// 陆续朝血流方向拖出几道血条。<paramref name="owner"/> 用来登记这些血迹，
        /// 尸体销毁时一起清理。
        /// </summary>
        public static void SpawnPool(
            GameObject owner,
            Vector3 groundPoint,
            Vector3 flowDirection,
            float radius,
            float growSeconds,
            int streakCount)
        {
            if (owner == null || radius <= 0.01f) return;

            var root = new GameObject("BloodPool");
            var pool = root.AddComponent<BloodPoolFx>();
            pool.Build(owner, groundPoint, flowDirection, radius, growSeconds, streakCount);
        }

        #region 内部

        internal static Material PoolMaterial => EnsurePoolMaterial();
        internal static Material StreakMaterial => EnsureStreakMaterial();
        internal static Mesh QuadMesh => EnsureQuadMesh();

        private static Emitter EnsureEmitter()
        {
            if (emitter != null) return emitter;

            var go = new GameObject("BloodFxRoot");
            emitter = go.AddComponent<Emitter>();
            return emitter;
        }

        private static Material EnsurePoolMaterial()
        {
            if (poolMaterial == null)
            {
                poolMaterial = RuntimePrimitives.CreateUnlitMaterial(StainColor);
                poolMaterial.mainTexture = CreateCircleTexture(1f, "BloodPool");
            }

            return poolMaterial;
        }

        private static Material EnsureStreakMaterial()
        {
            if (streakMaterial == null)
            {
                streakMaterial = RuntimePrimitives.CreateUnlitMaterial(StreakColor);
                streakMaterial.mainTexture = CreateCircleTexture(1f, "BloodStreak");
            }

            return streakMaterial;
        }

        private static Mesh EnsureQuadMesh()
        {
            if (quadMesh != null) return quadMesh;

            var template = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quadMesh = template.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(template);
            return quadMesh;
        }

        /// <summary>运行时生成圆形贴图：hardness 越大边缘越硬（0 很柔，1 接近实心圆）。</summary>
        private static Texture2D CreateCircleTexture(float hardness, string textureName, int size = 32)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = textureName,
            };

            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f;
            float exponent = Mathf.Lerp(2.5f, 0.2f, Mathf.Clamp01(hardness));
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(center, center)) / radius;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), exponent);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>共享血滴粒子系统：完全手动发射，避免自动喷。</summary>
        private sealed class Emitter : MonoBehaviour
        {
            private ParticleSystem particles;
            private Material material;
            private Texture2D texture;

            private void Awake()
            {
                particles = gameObject.AddComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var main = particles.main;
                main.duration = 1f;
                main.loop = true;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 2400;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.13f);
                main.startColor = SprayColor;
                main.gravityModifier = 1.7f;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;

                var emission = particles.emission;
                emission.enabled = false;

                var shape = particles.shape;
                shape.enabled = false;

                texture = CreateCircleTexture(0.35f, "BloodDrop");
                material = RuntimePrimitives.CreateUnlitMaterial(Color.white);
                material.mainTexture = texture;

                var renderer = particles.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                particles.Play();
            }

            public void Emit(
                Vector3 position,
                Vector3 direction,
                int count,
                float speedMin,
                float speedMax,
                float sizeMin,
                float sizeMax)
            {
                if (particles == null) return;

                Vector3 outward = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector3.up;

                var emit = new ParticleSystem.EmitParams();
                for (int i = 0; i < count; i++)
                {
                    Vector3 spread = outward + Random.insideUnitSphere * 0.75f;
                    if (spread.sqrMagnitude < 1e-4f) spread = outward;

                    emit.position = position + Random.insideUnitSphere * 0.03f;
                    emit.velocity = spread.normalized * Random.Range(speedMin, speedMax);
                    emit.startSize = Random.Range(sizeMin, sizeMax);
                    emit.startLifetime = Random.Range(0.35f, 0.9f);
                    emit.startColor = Color.Lerp(SprayColor, SprayColor * 0.55f, Random.value);
                    emit.applyShapeToPosition = false;

                    particles.Emit(emit, 1);
                }
            }

            private void OnDestroy()
            {
                if (material != null) Destroy(material);
                if (texture != null) Destroy(texture);
            }
        }

        #endregion
    }

    /// <summary>
    /// 地面血泊：一开始很小，几秒内扩到目标半径，同时沿血流方向拖出几道血条。
    /// 挂在场景根下的独立物体上，由尸体身上的 <see cref="BloodStainOwner"/> 负责清理。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BloodPoolFx : MonoBehaviour
    {
        private const float GroundLift = 0.014f;

        private readonly List<Transform> streaks = new List<Transform>();
        private readonly List<Transform> blobs = new List<Transform>();
        private readonly List<float> blobFactors = new List<float>();

        private Material material;
        private Vector3 flowDirection;
        private float radius;
        private float growSeconds;
        private int streakCount;
        private float elapsed;
        private int streaksSpawned;

        public void Build(
            GameObject owner,
            Vector3 groundPoint,
            Vector3 flowDirection,
            float radius,
            float growSeconds,
            int streakCount)
        {
            this.radius = Mathf.Max(0.15f, radius);
            this.growSeconds = Mathf.Max(0.05f, growSeconds);
            this.streakCount = Mathf.Max(0, streakCount);

            Vector3 flow = flowDirection;
            flow.y = 0f;
            this.flowDirection = flow.sqrMagnitude > 1e-4f ? flow.normalized : Vector3.forward;

            material = BloodEffects.PoolMaterial;

            transform.position = new Vector3(groundPoint.x, groundPoint.y + GroundLift, groundPoint.z);
            transform.rotation = Quaternion.identity;

            // 主体 + 两块更淡的小血泊，叠出不规则轮廓，避免一大块死板的正圆
            AddBlob("Pool", Random.Range(0f, 360f), Vector3.zero, 1f, 1f);
            AddBlob("Blob1", Random.Range(0f, 360f), RandomOffset(0.25f, 0.55f), Random.Range(0.35f, 0.5f), 0.5f);
            AddBlob("Blob2", Random.Range(0f, 360f), RandomOffset(0.25f, 0.55f), Random.Range(0.3f, 0.45f), 0.42f);

            var stainOwner = owner.GetComponent<BloodStainOwner>();
            if (stainOwner == null) stainOwner = owner.AddComponent<BloodStainOwner>();
            stainOwner.Add(gameObject);
        }

        private Vector3 RandomOffset(float min, float max)
        {
            Vector2 direction = Random.insideUnitCircle.normalized;
            float distance = radius * Random.Range(min, max);
            return new Vector3(direction.x, 0f, direction.y) * distance;
        }

        private void AddBlob(string blobName, float yaw, Vector3 offset, float factor, float alpha)
        {
            Transform blob = CreateQuad(blobName, Quaternion.Euler(90f, yaw, 0f), 0.35f, 0.35f, material);
            blob.localPosition = offset;

            if (alpha < 0.999f)
            {
                Color color = BloodEffects.StainColor;
                color.a *= alpha;

                var block = new MaterialPropertyBlock();
                block.SetColor("_Color", color);
                blob.GetComponent<MeshRenderer>().SetPropertyBlock(block);
            }

            blobs.Add(blob);
            blobFactors.Add(factor);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;

            float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / growSeconds));
            float size = Mathf.Lerp(0.35f, radius * 2f, grow);

            for (int i = 0; i < blobs.Count; i++)
            {
                if (blobs[i] == null) continue;

                float scale = size * blobFactors[i];
                blobs[i].localScale = new Vector3(scale, scale, 1f);
            }

            if (streaksSpawned < streakCount && elapsed > 0.45f + streaksSpawned * 0.65f)
            {
                SpawnStreak(streaksSpawned);
                streaksSpawned++;
            }
        }

        private void SpawnStreak(int index)
        {
            float yaw = Mathf.Atan2(flowDirection.x, flowDirection.z) * Mathf.Rad2Deg;
            yaw += Random.Range(-14f, 14f);

            Vector3 direction = new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
            float length = Random.Range(0.35f, 0.85f);
            float width = Random.Range(0.05f, 0.10f);

            // 起点压在血泊边缘，避免血条与血泊之间断开
            Vector3 center = direction * (radius * 0.45f + length * 0.32f);
            Transform quad = CreateQuad(
                $"Streak{index}",
                Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f),
                width,
                length,
                BloodEffects.StreakMaterial);
            quad.localPosition = center;
            quad.localScale = new Vector3(width, length, 1f);

            streaks.Add(quad);
        }

        private Transform CreateQuad(string name, Quaternion rotation, float width, float length, Material quadMaterial)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = rotation;
            go.transform.localScale = new Vector3(width, length, 1f);

            go.AddComponent<MeshFilter>().sharedMesh = BloodEffects.QuadMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = quadMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return go.transform;
        }
    }
}
