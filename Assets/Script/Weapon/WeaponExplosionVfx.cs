using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Weapon
{
    /// <summary>
    /// 爆炸表现：把一次爆炸拆成几层同时播放——膨胀的火球、上涌的烟柱、四散的火星、
    /// 贴地扩散的冲击环，以及留在地面的焦痕。所有贴图运行时生成，材质共享，
    /// 播放完自行销毁；与伤害结算完全分离。
    /// </summary>
    public static class WeaponExplosionVfx
    {
        /// <summary>整团特效的最大存活时间（烟散尽），之后销毁根节点。</summary>
        private const float TotalSeconds = 4.2f;

        /// <summary>地面焦痕保留时间（秒）。</summary>
        private const float ScorchSeconds = 12f;

        private static Mesh quadMesh;
        private static Texture2D fireTexture;
        private static Texture2D smokeTexture;
        private static Texture2D sparkTexture;
        private static Texture2D ringTexture;
        private static Texture2D scorchTexture;
        private static Material fireMaterial;
        private static Material smokeMaterial;
        private static Material sparkMaterial;
        private static Material ringMaterial;
        private static Material scorchMaterial;

        public static void Spawn(Vector3 center, float radius, Color color, float duration = 0.4f)
        {
            float safeRadius = Mathf.Max(0.4f, radius);

            var root = new GameObject("Explosion");
            root.transform.position = center;

            var instance = root.AddComponent<ExplosionInstance>();
            instance.Play(center, safeRadius, color, Mathf.Clamp(duration, 0.2f, 1.2f));

            SpawnScorch(center, safeRadius);
        }

        #region 地面焦痕

        private static void SpawnScorch(Vector3 center, float radius)
        {
            if (!TryFindGround(center, radius, out Vector3 ground)) return;

            EnsureQuadMesh();
            EnsureTextures();
            EnsureMaterials();

            var mark = new GameObject("ScorchMark");
            mark.transform.position = ground + Vector3.up * 0.018f;
            mark.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            mark.transform.localScale = Vector3.one * (radius * 1.1f);

            mark.AddComponent<MeshFilter>().sharedMesh = quadMesh;

            var renderer = mark.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = scorchMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var timed = mark.AddComponent<TimedDestroy>();
            timed.Seconds = ScorchSeconds;
            timed.FadeSeconds = 3f;
            timed.FadeInSeconds = 0.18f;
        }

        private static bool TryFindGround(Vector3 center, float radius, out Vector3 ground)
        {
            ground = center;

            Vector3 origin = center + Vector3.up * (radius + 1f);
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, radius * 3f + 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (hit.point.y > center.y + 0.5f) return false;

            ground = hit.point;
            return true;
        }

        #endregion

        #region 共享资源

        private static void EnsureQuadMesh()
        {
            if (quadMesh != null) return;
            quadMesh = RuntimePrimitives.CreateGlowQuadMesh();
        }

        private static void EnsureTextures()
        {
            if (fireTexture != null) return;

            fireTexture = CreateFireTexture();
            smokeTexture = CreateSmokeTexture();
            sparkTexture = CreateSparkTexture();
            ringTexture = CreateRingTexture();
            scorchTexture = CreateScorchTexture();
        }

        private static void EnsureMaterials()
        {
            if (fireMaterial != null) return;

            // 贴图必须先建好，否则 mainTexture 会被赋成 null，面片就变成硬边纯色块
            EnsureTextures();

            fireMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            fireMaterial.mainTexture = fireTexture;

            sparkMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            sparkMaterial.mainTexture = sparkTexture;

            ringMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            ringMaterial.mainTexture = ringTexture;

            smokeMaterial = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            smokeMaterial.mainTexture = smokeTexture;

            scorchMaterial = RuntimePrimitives.CreateUnlitMaterial(new Color(0.05f, 0.045f, 0.04f, 0.85f));
            scorchMaterial.mainTexture = scorchTexture;

            // 明确各层的绘制顺序：焦痕 < 冲击环 < 烟 < 火球 < 火星/余烬
            // 否则体积很大的烟会把火焰盖住，爆炸中心看起来是一团黑的
            scorchMaterial.renderQueue = 2970;
            ringMaterial.renderQueue = 2980;
            smokeMaterial.renderQueue = 3000;
            fireMaterial.renderQueue = 3100;
            sparkMaterial.renderQueue = 3105;
        }

        internal static Mesh QuadMesh { get { EnsureQuadMesh(); return quadMesh; } }
        internal static Material FireMaterial { get { EnsureMaterials(); return fireMaterial; } }
        internal static Material SmokeMaterial { get { EnsureMaterials(); return smokeMaterial; } }
        internal static Material SparkMaterial { get { EnsureMaterials(); return sparkMaterial; } }
        internal static Material RingMaterial { get { EnsureMaterials(); return ringMaterial; } }
        internal static Texture2D SmokeTexture { get { EnsureTextures(); return smokeTexture; } }

        #endregion

        #region 程序化贴图

        /// <summary>火球用：中心很亮的柔斑 + 几团偏移的亮斑，避免变成完美圆形。</summary>
        private static Texture2D CreateFireTexture(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ExplosionFire",
            };

            float half = size * 0.5f;
            var blobs = new Vector2[5];
            var radii = new float[5];
            for (int i = 0; i < blobs.Length; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(0f, half * 0.32f);
                blobs[i] = new Vector2(half, half) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                radii[i] = Random.Range(half * 0.42f, half * 0.66f);
            }

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2(x + 0.5f, y + 0.5f);
                    float alpha = 0f;

                    for (int i = 0; i < blobs.Length; i++)
                    {
                        float distance = Vector2.Distance(point, blobs[i]);
                        if (distance >= radii[i]) continue;

                        float value = Mathf.Pow(1f - distance / radii[i], 1.5f);
                        if (value > alpha) alpha = value;
                    }

                    float center = 1f - Vector2.Distance(point, new Vector2(half, half)) / half;
                    alpha = Mathf.Max(alpha, Mathf.Clamp01(center) * 0.9f);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>烟雾用：多团柔斑叠成蓬松的云，边缘径向收一下避免方框。</summary>
        private static Texture2D CreateSmokeTexture(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ExplosionSmoke",
            };

            float half = size * 0.5f;
            const int blobCount = 5;
            var blobs = new Vector2[blobCount];
            var radii = new float[blobCount];

            for (int i = 0; i < blobCount; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(0f, half * 0.22f);
                blobs[i] = new Vector2(half, half) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                radii[i] = Random.Range(half * 0.55f, half * 0.82f);
            }

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2(x + 0.5f, y + 0.5f);
                    float alpha = 0f;

                    for (int i = 0; i < blobCount; i++)
                    {
                        float distance = Vector2.Distance(point, blobs[i]);
                        if (distance >= radii[i]) continue;

                        float value = Mathf.Pow(1f - distance / radii[i], 1.5f);
                        if (value > alpha) alpha = value;
                    }

                    float edge = 1f - Vector2.Distance(point, new Vector2(half, half)) / half;
                    alpha *= Mathf.Clamp01(edge * 1.8f);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            BlurAlpha(pixels, size, 4);

            // 模糊会把 alpha 扩到贴图边界，采样时会露出四边形的直边；
            // 再乘一次径向收边，保证边缘一定回到 0。
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float radius = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float fade = Mathf.Clamp01((1f - radius) / 0.22f);
                    int index = y * size + x;
                    float alpha = pixels[index].a / 255f * fade;
                    pixels[index] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>对 alpha 通道做两次方框模糊，让烟团没有明显的圆形边缘。</summary>
        private static void BlurAlpha(Color32[] pixels, int size, int radius)
        {
            var source = new float[pixels.Length];
            var target = new float[pixels.Length];

            for (int i = 0; i < pixels.Length; i++) source[i] = pixels[i].a / 255f;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float sum = 0f;
                        int count = 0;
                        for (int k = -radius; k <= radius; k++)
                        {
                            int sampleX = Mathf.Clamp(x + k, 0, size - 1);
                            sum += source[y * size + sampleX];
                            count++;
                        }

                        target[y * size + x] = sum / count;
                    }
                }

                for (int x = 0; x < size; x++)
                {
                    for (int y = 0; y < size; y++)
                    {
                        float sum = 0f;
                        int count = 0;
                        for (int k = -radius; k <= radius; k++)
                        {
                            int sampleY = Mathf.Clamp(y + k, 0, size - 1);
                            sum += target[sampleY * size + x];
                            count++;
                        }

                        source[y * size + x] = sum / count;
                    }
                }
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(source[i]) * 255f));
            }
        }

        /// <summary>火星用：很小的亮点，中心接近实心。</summary>
        private static Texture2D CreateSparkTexture(int size = 32)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ExplosionSpark",
            };

            float half = size * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 1.2f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>冲击环用：一圈柔和的环带。</summary>
        private static Texture2D CreateRingTexture(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ExplosionRing",
            };

            float half = size * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float radius = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float band = Mathf.Exp(-Mathf.Pow((radius - 0.7f) / 0.055f, 2f));
                    float inner = Mathf.Clamp01(1f - radius) * 0.15f;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(band + inner) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>焦痕用：不规则的深色斑块，边缘带飞溅小点。</summary>
        private static Texture2D CreateScorchTexture(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ExplosionScorch",
            };

            float half = size * 0.5f;
            const int blobCount = 9;
            var blobs = new Vector2[blobCount];
            var radii = new float[blobCount];
            for (int i = 0; i < blobCount; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(0f, half * 0.4f);
                blobs[i] = new Vector2(half, half) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                radii[i] = Random.Range(half * 0.25f, half * 0.5f);
            }

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2(x + 0.5f, y + 0.5f);
                    float alpha = 0f;

                    for (int i = 0; i < blobCount; i++)
                    {
                        float distance = Vector2.Distance(point, blobs[i]);
                        if (distance >= radii[i]) continue;

                        float value = Mathf.Pow(1f - distance / radii[i], 0.9f);
                        if (value > alpha) alpha = value;
                    }

                    float edge = 1f - Vector2.Distance(point, new Vector2(half, half)) / half;
                    alpha *= Mathf.Clamp01(edge * 2.6f);
                    alpha = Mathf.Pow(alpha, 1.3f);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        #endregion
    }

    /// <summary>一次爆炸的运行时实例：火球面片、闪光、烟柱、火星、冲击环。</summary>
    internal sealed class ExplosionInstance : MonoBehaviour
    {
        private sealed class FirePuff
        {
            public Transform Transform;
            public MaterialPropertyBlock Block;
            public Renderer Renderer;
            public Vector3 Offset;
            public float Roll;
            public float Size;
            public float Delay;
            public float Seconds;
        }

        private FirePuff[] puffs;
        private Transform core;
        private MaterialPropertyBlock coreBlock;
        private Renderer coreRenderer;
        private Light flashLight;
        private Transform ring;
        private MaterialPropertyBlock ringBlock;
        private Renderer ringRenderer;
        private Vector3 ringStart;
        private float radius;
        private Color color;
        private float duration;
        private float elapsed;
        private bool played;

        public void Play(Vector3 center, float safeRadius, Color effectColor, float fireDuration)
        {
            radius = safeRadius;
            color = effectColor;
            duration = fireDuration;

            EnsureShared();
            BuildFlash(center);
            BuildRing(center);
            BuildSmoke(center);
            BuildSparks(center);
            BuildEmbers(center);
        }

        private static void EnsureShared()
        {
            // 触发静态资源初始化
            _ = WeaponExplosionVfx.QuadMesh;
            _ = WeaponExplosionVfx.FireMaterial;
            _ = WeaponExplosionVfx.SmokeMaterial;
            _ = WeaponExplosionVfx.SparkMaterial;
            _ = WeaponExplosionVfx.RingMaterial;
        }

        private void BuildFlash(Vector3 center)
        {
            const int count = 9;
            puffs = new FirePuff[count];

            for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"FirePuff{i}");
                go.transform.SetParent(transform, false);
                go.transform.position = center + Random.insideUnitSphere * (radius * 0.22f);
                go.transform.localScale = Vector3.one * (radius * 0.35f);
                go.AddComponent<MeshFilter>().sharedMesh = WeaponExplosionVfx.QuadMesh;

                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = WeaponExplosionVfx.FireMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                puffs[i] = new FirePuff
                {
                    Transform = go.transform,
                    Renderer = renderer,
                    Block = new MaterialPropertyBlock(),
                    Offset = Random.insideUnitSphere * (radius * 0.28f),
                    Roll = Random.Range(0f, 360f),
                    Size = radius * Random.Range(0.75f, 1.35f),
                    Delay = Random.Range(0f, 0.06f),
                    Seconds = Random.Range(duration * 2.6f, duration * 3.8f),
                };
            }

            // 极亮的核心闪光，只存在很短时间
            var coreGo = new GameObject("FireCore");
            coreGo.transform.SetParent(transform, false);
            coreGo.transform.position = center;
            coreGo.transform.localScale = Vector3.one * (radius * 0.55f);
            coreGo.AddComponent<MeshFilter>().sharedMesh = WeaponExplosionVfx.QuadMesh;

            coreRenderer = coreGo.AddComponent<MeshRenderer>();
            coreRenderer.sharedMaterial = WeaponExplosionVfx.FireMaterial;
            coreRenderer.shadowCastingMode = ShadowCastingMode.Off;
            coreRenderer.receiveShadows = false;
            coreBlock = new MaterialPropertyBlock();
            core = coreGo.transform;

            var lightObject = new GameObject("FlashLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.position = center + Vector3.up * (radius * 0.2f);

            flashLight = lightObject.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = color;
            flashLight.range = radius * 2.6f;
            flashLight.intensity = 10f;
            flashLight.shadows = LightShadows.None;
        }

        private void BuildRing(Vector3 center)
        {
            Vector3 origin = center + Vector3.up * (radius + 1f);
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, radius * 3f + 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            if (hit.point.y > center.y + 0.5f) return;

            ringStart = hit.point + Vector3.up * 0.02f;

            var go = new GameObject("ShockRing");
            go.transform.SetParent(transform, false);
            go.transform.position = ringStart;
            go.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            go.transform.localScale = Vector3.one * (radius * 0.4f);
            go.AddComponent<MeshFilter>().sharedMesh = WeaponExplosionVfx.QuadMesh;

            ringRenderer = go.AddComponent<MeshRenderer>();
            ringRenderer.sharedMaterial = WeaponExplosionVfx.RingMaterial;
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;

            ring = go.transform;
            ringBlock = new MaterialPropertyBlock();
        }

        private void BuildSmoke(Vector3 center)
        {
            var go = new GameObject("Smoke");
            go.transform.SetParent(transform, false);
            go.transform.position = center + Vector3.up * (radius * 0.15f);

            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 2f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.45f, radius * 0.8f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.55f, 0.45f, 0.9f));
            main.gravityModifier = -0.05f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.12f, 14, 18),
                new ParticleSystem.Burst(0.3f, 7, 10),
                new ParticleSystem.Burst(0.6f, 4, 6),
            });

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * 0.22f;

            var sizeOverLifetime = particles.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.7f),
                new Keyframe(0.3f, 1.25f),
                new Keyframe(1f, 1.8f)));

            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.8f, 0.6f, 0.44f), 0f),
                    new GradientColorKey(new Color(0.4f, 0.37f, 0.34f), 0.22f),
                    new GradientColorKey(new Color(0.26f, 0.25f, 0.25f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.8f, 0.1f),
                    new GradientAlphaKey(0.6f, 0.5f),
                    new GradientAlphaKey(0f, 1f),
                });

            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var noise = particles.noise;
            noise.enabled = true;
            noise.strength = new ParticleSystem.MinMaxCurve(0.35f);
            noise.frequency = 0.3f;
            noise.scrollSpeed = new ParticleSystem.MinMaxCurve(0.08f);
            noise.damping = true;

            var rotation = particles.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = WeaponExplosionVfx.SmokeMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            particles.Play();
        }

        private void BuildSparks(Vector3 center)
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            go.transform.position = center + Vector3.up * (radius * 0.12f);

            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 120;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.9f, 0.55f, 1f),
                new Color(1f, 0.45f, 0.12f, 1f));
            main.gravityModifier = 1f;

            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40, 56) });

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * 0.15f;

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = WeaponExplosionVfx.SparkMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var trails = particles.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.lifetime = 0.22f;
            trails.minVertexDistance = 0.04f;
            trails.widthOverTrail = 0.9f;
            trails.dieWithParticles = true;
            renderer.trailMaterial = WeaponExplosionVfx.SparkMaterial;

            particles.Play();
        }

        /// <summary>大颗余烬：慢慢飘出、受重力下落并逐渐熄灭，用来填补火球和烟之间的过渡。</summary>
        private void BuildEmbers(Vector3 center)
        {
            var go = new GameObject("Embers");
            go.transform.SetParent(transform, false);
            go.transform.position = center + Vector3.up * (radius * 0.2f);

            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.6f, 0.2f, 1f),
                new Color(0.85f, 0.25f, 0.08f, 1f));
            main.gravityModifier = 0.9f;

            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 12, 18) });

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * 0.2f;

            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.75f, 0.35f), 0f),
                    new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 0.6f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = WeaponExplosionVfx.SparkMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            particles.Play();
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            UpdateFire();
            UpdateCore();
            UpdateRing();
            UpdateLight();

            if (elapsed >= 4.6f) Destroy(gameObject);
        }

        private void UpdateFire()
        {
            if (puffs == null) return;

            Camera camera = Camera.main;
            Quaternion view = camera != null ? camera.transform.rotation : Quaternion.identity;

            for (int i = 0; i < puffs.Length; i++)
            {
                FirePuff puff = puffs[i];
                if (puff.Transform == null) continue;

                float t = Mathf.Clamp01((elapsed - puff.Delay) / puff.Seconds);

                float scale = puff.Size * Mathf.Lerp(0.45f, 1f, Mathf.Sqrt(t));
                puff.Transform.localScale = Vector3.one * scale;
                puff.Transform.rotation = view * Quaternion.Euler(0f, 0f, puff.Roll);
                puff.Transform.position = transform.position + puff.Offset * Mathf.Lerp(1f, 1.4f, t) + Vector3.up * (radius * 0.25f * t);

                Color tint = Color.Lerp(new Color(1f, 0.95f, 0.72f, 1f), color, Mathf.Pow(t, 0.55f));
                tint = Color.Lerp(tint, new Color(0.28f, 0.045f, 0.02f, 1f), t * t * t);
                tint.a = Mathf.Pow(1f - t, 0.7f);

                // 每隔几团来一个更亮的黄白核心，避免所有火团糊成一块
                if (i % 3 == 0)
                {
                    tint = Color.Lerp(tint, new Color(1f, 0.93f, 0.62f, tint.a), Mathf.Pow(1f - t, 1.2f) * 0.9f);
                }

                puff.Block.SetColor("_Color", tint);
                puff.Renderer.SetPropertyBlock(puff.Block);
                puff.Renderer.enabled = tint.a > 0.01f;
            }
        }

        private void UpdateCore()
        {
            if (core == null) return;

            float t = Mathf.Clamp01(elapsed / 0.16f);
            core.localScale = Vector3.one * (radius * Mathf.Lerp(0.55f, 1.1f, t));

            Camera camera = Camera.main;
            if (camera != null) core.rotation = camera.transform.rotation;

            Color tint = Color.Lerp(new Color(1f, 0.98f, 0.85f, 1f), color, t);
            tint.a = Mathf.Pow(1f - t, 1.2f);

            coreBlock.SetColor("_Color", tint);
            coreRenderer.SetPropertyBlock(coreBlock);
            coreRenderer.enabled = tint.a > 0.01f;
        }

        private void UpdateRing()
        {
            if (ring == null) return;

            float t = Mathf.Clamp01(elapsed / 1.05f);
            float scale = Mathf.Lerp(radius * 0.45f, radius * 2.4f, Mathf.Sqrt(t));
            ring.localScale = new Vector3(scale, scale, 1f);
            ring.position = ringStart;

            Color tint = new Color(0.9f, 0.78f, 0.62f, Mathf.Pow(1f - t, 1.1f) * 0.8f);
            ringBlock.SetColor("_Color", tint);
            ringRenderer.SetPropertyBlock(ringBlock);
            ringRenderer.enabled = tint.a > 0.01f;
        }

        private void UpdateLight()
        {
            if (flashLight == null || !flashLight.enabled) return;

            // 先是一下很亮的爆闪，再跟一段较暗的火光余辉
            flashLight.intensity = 12f * Mathf.Exp(-6f * elapsed) + 2.2f * Mathf.Exp(-1.2f * elapsed);

            if (elapsed > 1.8f || flashLight.intensity < 0.03f)
            {
                flashLight.intensity = 0f;
                flashLight.enabled = false;
            }
        }
    }

    /// <summary>到时间销毁自己，用于地面焦痕这类需要停留更久的贴花；可带淡入淡出。</summary>
    internal sealed class TimedDestroy : MonoBehaviour
    {
        public float Seconds = 20f;
        public float FadeSeconds = 0f;
        public float FadeInSeconds = 0f;

        private float elapsed;
        private Renderer target;
        private MaterialPropertyBlock block;
        private Color baseColor = Color.white;

        private void Awake()
        {
            target = GetComponent<Renderer>();
            if (target == null || target.sharedMaterial == null) return;

            baseColor = target.sharedMaterial.color;
            block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            elapsed += Time.deltaTime;

            if (target != null && block != null)
            {
                float alpha = 1f;
                if (FadeInSeconds > 0f && elapsed < FadeInSeconds)
                {
                    alpha = Mathf.Clamp01(elapsed / FadeInSeconds);
                }

                if (FadeSeconds > 0f && elapsed > Seconds - FadeSeconds)
                {
                    alpha *= Mathf.Clamp01((Seconds - elapsed) / FadeSeconds);
                }

                if (alpha < 0.999f)
                {
                    Color color = baseColor;
                    color.a *= alpha;
                    block.SetColor("_Color", color);
                    target.SetPropertyBlock(block);
                }
            }

            if (elapsed >= Seconds) Destroy(gameObject);
        }
    }
}
