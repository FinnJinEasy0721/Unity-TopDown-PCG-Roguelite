using System.Collections.Generic;
using TopDown.Core;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>
    /// 程序化火堆：小火堆（默认约 0.8m 高），火焰 / 火星 / 烟 / 点光 / 地面焦痕全部由代码搭建。
    /// 自身没有任何 Collider，子弹与角色都能直接穿过；灼烧靠距离判定，
    /// 只对实现了 <see cref="IFireBurnable"/> 的单位（玩家、丧尸）生效，离开后还有一段余烬灼烧。
    /// 材质优先使用 Assets/Art/Fire 下的资产（由编辑器工具生成），缺失时退化为运行时临时材质。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralFire : MonoBehaviour
    {
        public const string MaterialFolder = "Assets/Art/Fire";
        public const string FlameMaterialName = "FireFlame";
        public const string EmberMaterialName = "FireEmber";
        public const string SmokeMaterialName = "FireSmoke";
        public const string ScorchMaterialName = "FireScorch";

        private const string FlameCoreName = "Flame_Core";
        private const string FlameOuterName = "Flame_Outer";
        private const string EmberName = "Embers";
        private const string SmokeName = "Smoke";
        private const string LightName = "FireLight";
        private const string ScorchName = "ScorchMark";
        private const float ReferenceHeight = 0.8f;

        private static readonly Collider[] OverlapBuffer = new Collider[32];
        private static readonly HashSet<IFireBurnable> TouchedTargets = new HashSet<IFireBurnable>();
        private static readonly List<IFireBurnable> ExpiredTargets = new List<IFireBurnable>();

        private static Material fallbackFlame;
        private static Material fallbackEmber;
        private static Material fallbackSmoke;
        private static Material fallbackScorch;

        [Header("外观")]
        [Tooltip("火焰整体高度（米），尺寸类参数都按这个等比缩放")]
        [SerializeField, Min(0.25f)] private float fireHeight = ReferenceHeight;
        [SerializeField, Range(0.5f, 2f)] private float widthScale = 1f;

        [Header("点光")]
        [SerializeField] private bool castLight = true;
        [SerializeField] private Color lightColor = new Color(1f, 0.48f, 0.16f);
        [SerializeField, Min(0f)] private float lightIntensity = 1.5f;
        [SerializeField, Min(0.5f)] private float lightRange = 6f;

        [Header("附加表现")]
        [SerializeField] private bool emitEmbers = true;
        [SerializeField] private bool emitSmoke = true;
        [SerializeField] private bool drawScorchMark = true;
        [SerializeField] private int seed;

        [Header("灼烧")]
        [Tooltip("核心区的每秒伤害，向外按 edgeDamageFraction 线性衰减")]
        [SerializeField, Min(0f)] private float damagePerSecond = 12f;
        [SerializeField, Min(0.1f)] private float damageRadius = 2.2f;
        [SerializeField, Min(0f)] private float coreRadius = 0.75f;
        [SerializeField, Range(0f, 1f)] private float edgeDamageFraction = 0.35f;
        [Tooltip("伤害结算间隔（秒），避免每帧触发受击反馈")]
        [SerializeField, Min(0.05f)] private float damageInterval = 0.25f;
        [Tooltip("离开火圈后仍被灼烧的时间（秒），0 表示立刻停止")]
        [SerializeField, Min(0f)] private float burnLingerSeconds = 1.2f;

        [Header("材质（留空则用运行时生成的临时材质）")]
        [SerializeField] private Material flameMaterial;
        [SerializeField] private Material emberMaterial;
        [SerializeField] private Material smokeMaterial;
        [SerializeField] private Material scorchMaterial;

        private readonly Dictionary<IFireBurnable, float> lastInsideTime = new Dictionary<IFireBurnable, float>();

        private Light fireLight;
        private float damageTimer;
        private float noiseSeed;

        public float FireHeight => fireHeight;
        public float DamageRadius => damageRadius;
        public float DamagePerSecond => damagePerSecond;
        public float BurnLingerSeconds => burnLingerSeconds;

        private void Awake()
        {
            if (seed == 0) seed = Random.Range(1, 999999);
            noiseSeed = (seed % 977) * 0.137f;
            BuildIfNeeded();
            PlayParticles();
        }

        private void Update()
        {
            UpdateLight();

            if (!Application.isPlaying || damagePerSecond <= 0f) return;

            damageTimer += Time.deltaTime;
            while (damageTimer >= damageInterval)
            {
                damageTimer -= damageInterval;
                TickDamage();
            }
        }

#if UNITY_EDITOR
        /// <summary>在编辑器里手动添加组件（或点 Reset）时立即建好火焰，不用等下一次参数改动。</summary>
        private void Reset()
        {
            if (seed == 0) seed = Random.Range(1, 999999);
            Rebuild();
        }

        private void OnEnable()
        {
            if (Application.isPlaying) return;
            BuildIfNeeded();
        }

        private void OnValidate()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall -= RebuildFromEditor;
            UnityEditor.EditorApplication.delayCall += RebuildFromEditor;
        }

        private void RebuildFromEditor()
        {
            if (this == null || Application.isPlaying) return;
            Rebuild();
        }
#endif

        private void OnDrawGizmosSelected()
        {
            Vector3 center = transform.position;
            Gizmos.color = new Color(1f, 0.45f, 0.12f, 0.85f);
            Gizmos.DrawWireSphere(center + Vector3.up * 0.35f, damageRadius);
            Gizmos.color = new Color(1f, 0.78f, 0.35f, 0.6f);
            Gizmos.DrawWireSphere(center + Vector3.up * 0.35f, Mathf.Min(coreRadius, damageRadius));
        }

        #region 对外配置

        /// <summary>编辑器工具用：一次性设置生成参数。</summary>
        public void Configure(
            float height,
            float radius,
            bool withLight,
            bool withSmoke,
            bool withEmbers,
            bool withScorch)
        {
            fireHeight = Mathf.Max(0.25f, height);
            damageRadius = Mathf.Max(0.1f, radius);
            coreRadius = Mathf.Min(coreRadius, damageRadius);
            castLight = withLight;
            emitSmoke = withSmoke;
            emitEmbers = withEmbers;
            drawScorchMark = withScorch;
        }

        /// <summary>编辑器工具用：绑定 Assets/Art/Fire 下的材质资产。</summary>
        public void SetMaterials(Material flame, Material ember, Material smoke, Material scorch)
        {
            flameMaterial = flame;
            emberMaterial = ember;
            smokeMaterial = smoke;
            scorchMaterial = scorch;
        }

        /// <summary>重建全部子物体（火焰、火星、烟、光、焦痕）。</summary>
        public void Rebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) LoadEditorMaterialsIfMissing();
#endif

            ClearBuilt();
            noiseSeed = (seed % 977) * 0.137f;

            BuildFlames();
            if (emitEmbers) BuildEmbers();
            if (emitSmoke) BuildSmoke();
            BuildLight();
            if (drawScorchMark) BuildScorch();
        }

        #endregion

        #region 灼烧

        private void TickDamage()
        {
            Vector3 center = transform.position + Vector3.up * 0.35f;
            int count = Physics.OverlapSphereNonAlloc(
                center, damageRadius, OverlapBuffer, ~0, QueryTriggerInteraction.Ignore);

            TouchedTargets.Clear();

            for (int i = 0; i < count; i++)
            {
                Collider collider = OverlapBuffer[i];
                if (collider == null) continue;

                IFireBurnable target = collider.GetComponentInParent<IFireBurnable>();
                if (!IsBurningTarget(target)) continue;
                if (!TouchedTargets.Add(target)) continue;

                float distance = HorizontalDistance(target);
                if (distance > damageRadius) continue;

                lastInsideTime[target] = Time.time;
                ApplyBurn(target, DamageRateAt(distance));
            }

            if (burnLingerSeconds <= 0f) return;

            // 刚离开火圈的目标继续被余烬灼烧，强度随时间线性衰减
            ExpiredTargets.Clear();
            foreach (KeyValuePair<IFireBurnable, float> pair in lastInsideTime)
            {
                if (TouchedTargets.Contains(pair.Key)) continue;

                if (!IsBurningTarget(pair.Key))
                {
                    ExpiredTargets.Add(pair.Key);
                    continue;
                }

                float elapsed = Time.time - pair.Value;
                if (elapsed > burnLingerSeconds)
                {
                    ExpiredTargets.Add(pair.Key);
                    continue;
                }

                float fade = 1f - Mathf.Clamp01(elapsed / burnLingerSeconds);
                ApplyBurn(pair.Key, damagePerSecond * edgeDamageFraction * 0.5f * fade);
            }

            for (int i = 0; i < ExpiredTargets.Count; i++) lastInsideTime.Remove(ExpiredTargets[i]);
        }

        private float DamageRateAt(float distance)
        {
            float inner = Mathf.Min(coreRadius, damageRadius);
            float t = Mathf.InverseLerp(inner, Mathf.Max(inner + 0.01f, damageRadius), distance);
            return damagePerSecond * Mathf.Lerp(1f, edgeDamageFraction, t);
        }

        private void ApplyBurn(IFireBurnable target, float amount)
        {
            if (amount <= 0f) return;

            Vector3 targetPosition = target is Component component ? component.transform.position : transform.position;
            Vector3 direction = targetPosition - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) direction = transform.forward;
            direction.Normalize();

            var info = new DamageInfo(
                amount * damageInterval,
                targetPosition,
                direction,
                transform.position,
                gameObject,
                DamageKind.Fire);

            target.ApplyDamage(in info);
        }

        private float HorizontalDistance(IFireBurnable target)
        {
            if (!(target is Component component)) return 0f;

            Vector3 delta = component.transform.position - transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        /// <summary>不能烧已销毁的对象（Unity 的假 null 需要显式判断）。</summary>
        private static bool IsBurningTarget(IFireBurnable target)
        {
            if (target == null) return false;
            if (target is Object unityObject && unityObject == null) return false;
            return !target.IsDead;
        }

        #endregion

        #region 视觉搭建

        private void BuildIfNeeded()
        {
            if (transform.Find(FlameCoreName) != null) return;
            Rebuild();
        }

        /// <summary>
        /// 编辑期建好的粒子系统进入播放后不会自动播放（Play() 状态不会被序列化），
        /// 这里统一补一次 Play，避免场景里预置的火堆进游戏后不冒火。
        /// </summary>
        private void PlayParticles()
        {
            foreach (ParticleSystem system in GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system.isPlaying) continue;
                system.Play(true);
            }
        }

        private void UpdateLight()
        {
            if (fireLight == null) return;

            float flicker = 0.78f + Mathf.PerlinNoise(Time.time * 5.2f + noiseSeed, 0.71f) * 0.42f;
            fireLight.intensity = lightIntensity * flicker;
        }

        private void BuildFlames()
        {
            float scale = Mathf.Max(0.25f, fireHeight / ReferenceHeight);
            float width = scale * widthScale;

            BuildFlame(
                FlameCoreName,
                width,
                rate: 72f,
                lifetimeMin: 0.36f,
                lifetimeMax: 0.56f,
                speedMin: 0.55f,
                speedMax: 0.95f,
                sizeMin: 0.18f,
                sizeMax: 0.34f,
                coneAngle: 11f,
                coneRadius: 0.08f,
                riseMin: 0.25f,
                riseMax: 0.60f,
                riseScale: 1f,
                gradient: BuildGradient(
                    new[]
                    {
                        new GradientColorKey(new Color(1f, 0.96f, 0.78f), 0f),
                        new GradientColorKey(new Color(1f, 0.66f, 0.20f), 0.45f),
                        new GradientColorKey(new Color(0.72f, 0.18f, 0.04f), 1f),
                    },
                    new[] { 0f, 0.92f, 0.5f, 0f },
                    new[] { 0f, 0.12f, 0.58f, 1f }),
                material: ResolveFlameMaterial());

            BuildFlame(
                FlameOuterName,
                width,
                rate: 50f,
                lifetimeMin: 0.52f,
                lifetimeMax: 0.86f,
                speedMin: 0.45f,
                speedMax: 0.90f,
                sizeMin: 0.36f,
                sizeMax: 0.62f,
                coneAngle: 18f,
                coneRadius: 0.14f,
                riseMin: 0.20f,
                riseMax: 0.55f,
                riseScale: 1.2f,
                gradient: BuildGradient(
                    new[]
                    {
                        new GradientColorKey(new Color(1f, 0.68f, 0.24f), 0f),
                        new GradientColorKey(new Color(0.88f, 0.32f, 0.07f), 0.5f),
                        new GradientColorKey(new Color(0.28f, 0.06f, 0.02f), 1f),
                    },
                    new[] { 0f, 0.72f, 0.34f, 0f },
                    new[] { 0f, 0.16f, 0.62f, 1f }),
                material: ResolveFlameMaterial());
        }

        private void BuildFlame(
            string name,
            float width,
            float rate,
            float lifetimeMin,
            float lifetimeMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            float coneAngle,
            float coneRadius,
            float riseMin,
            float riseMax,
            float riseScale,
            Gradient gradient,
            Material material)
        {
            ParticleSystem flames = CreateSystem(name, out ParticleSystemRenderer renderer);

            ParticleSystem.MainModule main = flames.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetimeMin, lifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin * width, sizeMax * width);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            main.maxParticles = 200;
            main.gravityModifier = -0.35f;

            ParticleSystem.EmissionModule emission = flames.emission;
            emission.rateOverTime = rate;

            ParticleSystem.ShapeModule shape = flames.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = coneRadius * width;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = flames.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = flames.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.55f),
                    new Keyframe(0.35f, 1f),
                    new Keyframe(1f, 0.15f)));

            ParticleSystem.VelocityOverLifetimeModule velocity = flames.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.18f * width, 0.18f * width);
            velocity.y = new ParticleSystem.MinMaxCurve(riseMin * riseScale, riseMax * riseScale);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.18f * width, 0.18f * width);

            ParticleSystem.NoiseModule noise = flames.noise;
            noise.enabled = true;
            noise.strength = 0.10f * width;
            noise.frequency = 0.85f;
            noise.scrollSpeed = 0.35f;
            noise.damping = true;

            ParticleSystem.RotationOverLifetimeModule rotation = flames.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

            renderer.sharedMaterial = material;
            flames.Play();
        }

        private void BuildEmbers()
        {
            float scale = Mathf.Max(0.25f, fireHeight / ReferenceHeight);

            ParticleSystem embers = CreateSystem(EmberName, out ParticleSystemRenderer renderer);
            embers.transform.localPosition = new Vector3(0f, fireHeight * 0.25f, 0f);

            ParticleSystem.MainModule main = embers.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f * scale, 0.045f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 90;
            main.gravityModifier = 0.02f;

            ParticleSystem.EmissionModule emission = embers.emission;
            emission.rateOverTime = 13f;

            ParticleSystem.ShapeModule shape = embers.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.10f * scale;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = embers.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = BuildGradient(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.88f, 0.52f), 0f),
                    new GradientColorKey(new Color(1f, 0.48f, 0.12f), 0.5f),
                    new GradientColorKey(new Color(0.55f, 0.12f, 0.02f), 1f),
                },
                new[] { 0f, 1f, 0.85f, 0f },
                new[] { 0f, 0.1f, 0.7f, 1f });

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = embers.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            ParticleSystem.VelocityOverLifetimeModule velocity = embers.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            ParticleSystem.NoiseModule noise = embers.noise;
            noise.enabled = true;
            noise.strength = 0.28f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.4f;

            ParticleSystem.TrailModule trails = embers.trails;
            trails.enabled = true;
            trails.worldSpace = true;
            trails.dieWithParticles = true;
            trails.ratio = 0.45f;
            trails.lifetime = 0.18f;
            trails.minVertexDistance = 0.02f;

            // 拖尾用的是独立材质槽，不赋值会渲染成洋红
            Material ember = ResolveEmberMaterial();
            renderer.sharedMaterial = ember;
            renderer.trailMaterial = ember;
            embers.Play();
        }

        private void BuildSmoke()
        {
            float scale = Mathf.Max(0.25f, fireHeight / ReferenceHeight);
            float width = scale * widthScale;

            ParticleSystem smoke = CreateSystem(SmokeName, out ParticleSystemRenderer renderer);
            smoke.transform.localPosition = new Vector3(0f, fireHeight * 0.85f, 0f);

            ParticleSystem.MainModule main = smoke.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.26f * width, 0.42f * width);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            main.maxParticles = 60;
            main.gravityModifier = -0.02f;

            ParticleSystem.EmissionModule emission = smoke.emission;
            emission.rateOverTime = 3.2f;

            ParticleSystem.ShapeModule shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.14f * width;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = BuildGradient(
                new[]
                {
                    new GradientColorKey(new Color(0.22f, 0.21f, 0.20f), 0f),
                    new GradientColorKey(new Color(0.10f, 0.10f, 0.11f), 1f),
                },
                new[] { 0f, 0.22f, 0.09f, 0f },
                new[] { 0f, 0.18f, 0.70f, 1f });

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = smoke.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.Linear(0f, 1f, 1f, 2.4f));

            ParticleSystem.VelocityOverLifetimeModule velocity = smoke.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.25f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.2f);

            ParticleSystem.NoiseModule noise = smoke.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.25f;

            renderer.sharedMaterial = ResolveSmokeMaterial();
            smoke.Play();
        }

        private void BuildLight()
        {
            fireLight = null;
            if (!castLight) return;

            var lightObject = new GameObject(LightName);
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(0f, fireHeight * 0.8f, 0f);

            fireLight = lightObject.AddComponent<Light>();
            fireLight.type = LightType.Point;
            fireLight.color = lightColor;
            fireLight.intensity = lightIntensity;
            fireLight.range = lightRange;
            fireLight.shadows = LightShadows.None;
            fireLight.renderMode = LightRenderMode.Auto;
        }

        private void BuildScorch()
        {
            GameObject scorch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            scorch.name = ScorchName;

            Collider collider = scorch.GetComponent<Collider>();
            if (collider != null) DestroySafely(collider);

            scorch.transform.SetParent(transform, false);
            scorch.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            scorch.transform.localRotation = Quaternion.Euler(90f, seed % 360, 0f);

            float size = 1.25f * Mathf.Max(0.25f, fireHeight / ReferenceHeight) * widthScale;
            scorch.transform.localScale = new Vector3(size, size, 1f);

            var renderer = scorch.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = ResolveScorchMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private ParticleSystem CreateSystem(string name, out ParticleSystemRenderer renderer)
        {
            var systemObject = new GameObject(name);
            systemObject.transform.SetParent(transform, false);

            var system = systemObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            renderer = systemObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        private void ClearBuilt()
        {
            fireLight = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (!IsBuiltName(child.name)) continue;
                DestroySafely(child.gameObject);
            }
        }

        private static bool IsBuiltName(string objectName)
        {
            return objectName == FlameCoreName
                   || objectName == FlameOuterName
                   || objectName == EmberName
                   || objectName == SmokeName
                   || objectName == LightName
                   || objectName == ScorchName;
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private static Gradient BuildGradient(
            GradientColorKey[] colorKeys, float[] alphas, float[] alphaTimes)
        {
            var alphaKeys = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < alphas.Length; i++)
                alphaKeys[i] = new GradientAlphaKey(alphas[i], alphaTimes[i]);

            var gradient = new Gradient();
            gradient.SetKeys(colorKeys, alphaKeys);
            return gradient;
        }

        #endregion

        #region 材质

        /// <summary>编辑期兜底：手动挂组件时自动绑定已生成好的材质资产，避免用到临时材质。</summary>
#if UNITY_EDITOR
        private void LoadEditorMaterialsIfMissing()
        {
            if (flameMaterial == null)
                flameMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    $"{MaterialFolder}/{FlameMaterialName}.mat");
            if (emberMaterial == null)
                emberMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    $"{MaterialFolder}/{EmberMaterialName}.mat");
            if (smokeMaterial == null)
                smokeMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    $"{MaterialFolder}/{SmokeMaterialName}.mat");
            if (scorchMaterial == null)
                scorchMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    $"{MaterialFolder}/{ScorchMaterialName}.mat");
        }
#endif

        private Material ResolveFlameMaterial()
        {
            if (flameMaterial != null) return flameMaterial;
            EnsureFallbackMaterials();
            return fallbackFlame;
        }

        private Material ResolveEmberMaterial()
        {
            if (emberMaterial != null) return emberMaterial;
            EnsureFallbackMaterials();
            return fallbackEmber;
        }

        private Material ResolveSmokeMaterial()
        {
            if (smokeMaterial != null) return smokeMaterial;
            EnsureFallbackMaterials();
            return fallbackSmoke;
        }

        private Material ResolveScorchMaterial()
        {
            if (scorchMaterial != null) return scorchMaterial;
            EnsureFallbackMaterials();
            return fallbackScorch;
        }

        /// <summary>
        /// 材质资产缺失时的兜底：全部运行时生成，标记 DontSave 避免被写进场景。
        /// 正式使用请走编辑器工具生成 Assets/Art/Fire 下的资产，否则编辑期重载后会退回这里。
        /// </summary>
        private static void EnsureFallbackMaterials()
        {
            if (fallbackFlame != null) return;

            Texture2D glow = RuntimePrimitives.CreateRadialTexture(64, 0.18f, "FireFallbackGlow");
            glow.hideFlags = HideFlags.DontSave;

            Texture2D puff = RuntimePrimitives.CreateRadialTexture(64, 0.62f, "FireFallbackSmoke");
            puff.hideFlags = HideFlags.DontSave;

            Texture2D stain = RuntimePrimitives.CreateRadialTexture(64, 0.92f, "FireFallbackScorch");
            stain.hideFlags = HideFlags.DontSave;

            fallbackFlame = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            fallbackFlame.name = "FireFlame (Runtime)";
            fallbackFlame.mainTexture = glow;
            fallbackFlame.hideFlags = HideFlags.DontSave;
            fallbackFlame.renderQueue = 3100;

            fallbackEmber = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            fallbackEmber.name = "FireEmber (Runtime)";
            fallbackEmber.mainTexture = glow;
            fallbackEmber.hideFlags = HideFlags.DontSave;
            fallbackEmber.renderQueue = 3110;

            fallbackSmoke = RuntimePrimitives.CreateUnlitMaterial(new Color(0.22f, 0.22f, 0.24f, 1f));
            fallbackSmoke.name = "FireSmoke (Runtime)";
            fallbackSmoke.mainTexture = puff;
            fallbackSmoke.hideFlags = HideFlags.DontSave;
            fallbackSmoke.renderQueue = 3000;

            fallbackScorch = RuntimePrimitives.CreateUnlitMaterial(new Color(0.06f, 0.05f, 0.045f, 1f));
            fallbackScorch.name = "FireScorch (Runtime)";
            fallbackScorch.mainTexture = stain;
            fallbackScorch.hideFlags = HideFlags.DontSave;
            fallbackScorch.renderQueue = 2960;
        }

        #endregion
    }
}
