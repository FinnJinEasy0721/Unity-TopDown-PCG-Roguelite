using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TopDown.Core;
using TopDown.View;

namespace TopDown.Environment
{
    /// <summary>
    /// 铁丝网的一段（两根立柱之间）。几何、碰撞体与警灯都由这一段自己维护，
    /// 所以运行时被打断时不需要父级参与——只把这一段的破洞参数改写后重建网格即可。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FenceSegment : MonoBehaviour, IDamageable, IHardSurfaceTarget
    {
        [SerializeField, HideInInspector] private int index;
        [SerializeField, HideInInspector] private float length;
        [SerializeField, HideInInspector] private float maxHealth = 150f;
        [SerializeField, HideInInspector] private bool broken;
        [SerializeField, HideInInspector] private bool withColliders = true;
        [SerializeField, HideInInspector] private float toppleAngle;
        [SerializeField, HideInInspector] private FenceBuildSettings settings;
        [SerializeField, HideInInspector] private Material material;
        [SerializeField, HideInInspector] private FenceLightConfig lightConfig;
        [SerializeField, HideInInspector] private FenceWarningLight warningLight;

        private float health;

        private static Texture2D sparkTexture;

        /// <summary>这一段被彻底打断（出现大破口、碰撞体已移除）。</summary>
        public event Action<FenceSegment> Broken;

        public int Index => index;
        public float Length => length;
        public float MaxHealth => maxHealth;
        public float Health => health;
        public float Normalized => maxHealth <= 0f ? 0f : Mathf.Clamp01(health / maxHealth);
        public bool IsBroken => broken;
        public bool HasLight => warningLight != null;
        public FenceWarningLight WarningLight => warningLight;

        /// <summary>
        /// 铁丝网没有「死亡」这个概念：打断后只是不能挡人挡子弹了。
        /// 恒为 false 也能避免射击 HUD 把打断铁丝网当成一次击杀（红叉标记 + 顿帧）。
        /// </summary>
        public bool IsDead => false;

        private void Awake()
        {
            if (!broken && health <= 0f) health = maxHealth;
        }

        #region 生成

        /// <summary>由 <see cref="ProceduralFence"/> 调用：重建网格、碰撞体与警灯。</summary>
        public void Configure(
            int newIndex,
            in FenceBuildSettings newSettings,
            float healthValue,
            Material newMaterial,
            Material lampMaterial,
            in FenceLightConfig light,
            bool colliders,
            float topple)
        {
            index = newIndex;
            settings = newSettings;
            settings.holes ??= new List<FenceHole>();

            length = Mathf.Max(0.2f, settings.length);
            maxHealth = Mathf.Max(1f, healthValue);
            material = newMaterial;
            lightConfig = light;
            withColliders = colliders;
            toppleAngle = topple;

            health = maxHealth;
            broken = false;

            RebuildMesh();
            RebuildColliders();
            RebuildLight(lampMaterial);
        }

        /// <summary>重建这一段自己的网格（不改参数）。</summary>
        public void RebuildMesh()
        {
            var data = new FenceMeshData();
            FenceMeshBuilder.Build(settings, data);

            MeshFilter filter = GetComponent<MeshFilter>();
            if (filter == null) filter = gameObject.AddComponent<MeshFilter>();

            var meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();

            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = "Fence_" + gameObject.name };
                filter.sharedMesh = mesh;
            }

            mesh.Clear();
            mesh.SetVertices(data.Vertices);
            mesh.SetNormals(data.Normals);
            mesh.SetUVs(0, data.Uvs);
            mesh.SetColors(data.Colors);
            mesh.SetTriangles(data.Triangles, 0, true);

            // 弧垂/倾斜会把顶点推开，统一重算一次法线
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            meshRenderer.receiveShadows = true;
        }

        private void RebuildColliders()
        {
            ClearColliders();

            if (!withColliders || broken) return;

            // 倒伏的段贴在地上，放行让玩家走过去
            if (Mathf.Abs(toppleAngle) > 50f) return;

            float height = Mathf.Max(0.2f, settings.height);

            var panel = gameObject.AddComponent<BoxCollider>();
            panel.center = new Vector3(0f, height * 0.5f, length * 0.5f);
            panel.size = new Vector3(0.1f, height, length);

            float postHeight = height + Mathf.Max(0.05f, settings.postExtent);
            var post = gameObject.AddComponent<CapsuleCollider>();
            post.center = new Vector3(0f, postHeight * 0.5f, 0f);
            post.radius = Mathf.Max(0.02f, settings.postRadius * 1.05f);
            post.height = postHeight;
            post.direction = 1;
        }

        private void ClearColliders()
        {
            Collider[] colliders = GetComponents<Collider>();
            for (int i = 0; i < colliders.Length; i++) DestroySafely(colliders[i]);
        }

        private void RebuildLight(Material lampMaterial)
        {
            if (warningLight != null)
            {
                DestroySafely(warningLight.gameObject);
                warningLight = null;
            }

            if (!lightConfig.installed) return;

            var lightObject = new GameObject("WarningLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(
                -(settings.postRadius + 0.16f),
                Mathf.Max(0.35f, settings.height * 0.74f),
                0.04f);
            lightObject.transform.localRotation = Quaternion.identity;
            lightObject.transform.localScale = Vector3.one;

            var lampData = new FenceMeshData();
            FenceMeshBuilder.BuildLamp(lampData, 0.14f, 0.17f, 0.12f, settings.postRadius + 0.2f);

            var filter = lightObject.AddComponent<MeshFilter>();
            var mesh = new Mesh { name = "FenceLamp" };
            mesh.SetVertices(lampData.Vertices);
            mesh.SetNormals(lampData.Normals);
            mesh.SetUVs(0, lampData.Uvs);
            mesh.SetColors(lampData.Colors);
            mesh.SetTriangles(lampData.Triangles, 0, true);
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;

            var lampRenderer = lightObject.AddComponent<MeshRenderer>();
            lampRenderer.sharedMaterial = lampMaterial;
            lampRenderer.shadowCastingMode = ShadowCastingMode.On;

            var lamp = lightObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = lightConfig.color;
            lamp.range = Mathf.Max(0.5f, lightConfig.range);
            lamp.intensity = Mathf.Max(0f, lightConfig.intensity);
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;

            warningLight = lightObject.AddComponent<FenceWarningLight>();
            warningLight.Configure(lightConfig);
        }

        #endregion

        #region 伤害

        public void ApplyDamage(in DamageInfo info)
        {
            if (broken || info.Amount <= 0f) return;

            health = Mathf.Max(0f, health - info.Amount);
            if (health > 0f) return;

            Break(info);
        }

        /// <summary>立刻打断这一段：中间开一个大破口、去掉碰撞体并喷一次金属火花。</summary>
        public void Break(in DamageInfo info)
        {
            if (broken) return;
            broken = true;

            float height = Mathf.Max(0.2f, settings.height);
            settings.holes = new List<FenceHole>
            {
                new FenceHole
                {
                    center = new Vector2(length * 0.5f, height * 0.44f),
                    radius = new Vector2(Mathf.Max(0.45f, length * 0.33f), Mathf.Max(0.55f, height * 0.46f)),
                    rotation = 0f,
                },
            };
            settings.bowSag = Mathf.Max(settings.bowSag, 0.18f);
            settings.droopSag = Mathf.Max(settings.droopSag, 0.3f);

            RebuildMesh();
            ClearColliders();

            if (Application.isPlaying) SpawnBreakBurst(info.Point, info.Direction);

            Broken?.Invoke(this);
        }

        /// <summary>编辑期调试用：把这一段恢复成完整状态。</summary>
        [ContextMenu("铁丝网段/恢复")]
        public void Repair()
        {
            broken = false;
            settings.holes?.Clear();
            health = maxHealth;

            RebuildMesh();
            RebuildColliders();
        }

        #endregion

        #region 断裂火花

        private static void SpawnBreakBurst(Vector3 point, Vector3 direction)
        {
            var burst = new GameObject("FenceBreakSparks");
            burst.transform.position = point;

            var particles = burst.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 0.4f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.gravityModifier = 1.7f;
            main.maxParticles = 128;

            var emission = particles.emission;
            emission.enabled = false;

            Vector3 forward = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector3.forward;

            for (int i = 0; i < 26; i++)
            {
                Vector3 scatter = (UnityEngine.Random.onUnitSphere + forward * 0.5f + Vector3.up * 0.45f).normalized;

                var emit = new ParticleSystem.EmitParams
                {
                    position = point + UnityEngine.Random.insideUnitSphere * 0.09f,
                    velocity = scatter * UnityEngine.Random.Range(2.4f, 6.5f),
                    startLifetime = UnityEngine.Random.Range(0.2f, 0.55f),
                    startSize = UnityEngine.Random.Range(0.018f, 0.05f),
                    startColor = Color.Lerp(new Color(1f, 0.92f, 0.6f), new Color(1f, 0.42f, 0.12f), UnityEngine.Random.value),
                };

                particles.Emit(emit, 1);
            }

            var particlesRenderer = burst.GetComponent<ParticleSystemRenderer>();
            if (particlesRenderer != null)
            {
                particlesRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                particlesRenderer.shadowCastingMode = ShadowCastingMode.Off;
                particlesRenderer.receiveShadows = false;

                sparkTexture ??= RuntimePrimitives.CreateRadialTexture(32, 0.55f, "FenceSpark");

                Material sparkMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
                sparkMaterial.mainTexture = sparkTexture;
                particlesRenderer.material = sparkMaterial;

                // 运行时创建的材质实例跟着特效一起销毁
                Destroy(sparkMaterial, 1.6f);
            }

            var flashObject = new GameObject("Flash");
            flashObject.transform.SetParent(burst.transform, false);
            var flash = flashObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.72f, 0.38f);
            flash.range = 5f;
            flash.intensity = 2.4f;
            flash.shadows = LightShadows.None;

            particles.Play();
            Destroy(burst, 1.4f);
        }

        #endregion

        private static void DestroySafely(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
