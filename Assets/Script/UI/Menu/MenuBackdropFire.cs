using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单背景里的远处火堆：点光 + 加法火焰粒子 + 烟。
    /// 只做氛围，不参与玩法；所有材质与贴图运行时生成，销毁时一并清理。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuBackdropFire : MonoBehaviour
    {
        [Header("光")]
        [SerializeField] private Color lightColor = new Color(1f, 0.42f, 0.10f);
        [SerializeField, Min(0f)] private float lightIntensity = 2.8f;
        [SerializeField, Min(0.1f)] private float lightRange = 24f;

        [Header("火焰")]
        [SerializeField, Min(0.1f)] private float flameScale = 1.6f;
        [SerializeField, Min(1f)] private float flameRate = 55f;
        [SerializeField] private bool emitSmoke = true;

        private Light pointLight;
        private ParticleSystem flames;
        private ParticleSystem smoke;
        private Material flameMaterial;
        private Material smokeMaterial;
        private Texture2D glowTexture;
        private Texture2D smokeTexture;
        private float seed;

        private void Awake()
        {
            seed = Random.Range(0f, 100f);
            Build();
        }

        private void Update()
        {
            if (pointLight == null) return;

            float flicker = 0.72f + Mathf.PerlinNoise(Time.time * 5.5f + seed, 0.37f) * 0.45f;
            pointLight.intensity = lightIntensity * flicker;
        }

        private void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (flameMaterial != null) Destroy(flameMaterial);
            if (smokeMaterial != null) Destroy(smokeMaterial);
            if (glowTexture != null) Destroy(glowTexture);
            if (smokeTexture != null) Destroy(smokeTexture);
        }

        private void Build()
        {
            BuildLight();
            BuildFlames();
            if (emitSmoke) BuildSmoke();
        }

        private void BuildLight()
        {
            var lightObject = new GameObject("FireLight", typeof(Light));
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 1.4f, 0f);

            pointLight = lightObject.GetComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = lightColor;
            pointLight.intensity = lightIntensity;
            pointLight.range = lightRange;
            pointLight.shadows = LightShadows.None;
            pointLight.renderMode = LightRenderMode.ForcePixel;
        }

        private void BuildFlames()
        {
            var flameObject = new GameObject("Flames", typeof(ParticleSystem));
            flameObject.transform.SetParent(transform, false);

            flames = flameObject.GetComponent<ParticleSystem>();
            flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = flames.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(flameScale * 0.55f, flameScale * 1.25f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            main.maxParticles = 220;
            main.gravityModifier = -0.12f;

            ParticleSystem.EmissionModule emission = flames.emission;
            emission.enabled = true;
            emission.rateOverTime = flameRate;

            ParticleSystem.ShapeModule shape = flames.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = ResolveNozzleRadius();

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = flames.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.92f, 0.62f), 0f),
                    new GradientColorKey(new Color(1f, 0.55f, 0.16f), 0.42f),
                    new GradientColorKey(new Color(0.55f, 0.12f, 0.04f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.15f),
                    new GradientAlphaKey(0.55f, 0.6f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;

            ParticleSystem.VelocityOverLifetimeModule velocity = flames.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            velocity.y = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            var renderer = flames.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = CreateFlameMaterial();

            flames.Play();
        }

        private void BuildSmoke()
        {
            var smokeObject = new GameObject("Smoke", typeof(ParticleSystem));
            smokeObject.transform.SetParent(transform, false);
            smokeObject.transform.localPosition = new Vector3(0f, 2.0f, 0f);

            smoke = smokeObject.GetComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = smoke.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.2f, 5.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(flameScale * 1.2f, flameScale * 2.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            main.maxParticles = 120;
            main.gravityModifier = -0.03f;

            ParticleSystem.EmissionModule emission = smoke.emission;
            emission.enabled = true;
            emission.rateOverTime = 7f;

            ParticleSystem.ShapeModule shape = smoke.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10f;
            shape.radius = 0.5f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.20f, 0.19f, 0.18f), 0f),
                    new GradientColorKey(new Color(0.10f, 0.10f, 0.11f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.26f, 0.2f),
                    new GradientAlphaKey(0.10f, 0.7f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;

            ParticleSystem.VelocityOverLifetimeModule velocity = smoke.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.35f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = CreateSmokeMaterial();

            smoke.Play();
        }

        private Material CreateFlameMaterial()
        {
            glowTexture = RuntimePrimitives.CreateRadialTexture(64, 0.15f, "MenuFireGlow");
            flameMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            flameMaterial.name = "MenuFireFlame (Runtime)";
            flameMaterial.mainTexture = glowTexture;
            flameMaterial.hideFlags = HideFlags.DontSave;
            return flameMaterial;
        }

        private Material CreateSmokeMaterial()
        {
            smokeTexture = RuntimePrimitives.CreateRadialTexture(64, 0.55f, "MenuFireSmoke");
            smokeMaterial = RuntimePrimitives.CreateUnlitMaterial(new Color(0.22f, 0.22f, 0.24f, 1f));
            smokeMaterial.name = "MenuFireSmoke (Runtime)";
            smokeMaterial.mainTexture = smokeTexture;
            smokeMaterial.hideFlags = HideFlags.DontSave;
            return smokeMaterial;
        }

        private float ResolveNozzleRadius() => Mathf.Max(0.15f, flameScale * 0.28f);
    }
}
