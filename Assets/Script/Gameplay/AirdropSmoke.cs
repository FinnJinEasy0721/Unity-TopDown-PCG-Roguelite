using System.Collections;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 空投落点的红色信号烟：持续约 20 秒的烟柱 + 地面红色点光，
    /// 让玩家在俯视画面里远远就能看到空投点。烟雾由代码生成，不依赖粒子预制体。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirdropSmoke : MonoBehaviour
    {
        private ParticleSystem particles;
        private Material particleMaterial;
        private Texture2D particleTexture;
        private Light glow;
        private float lifetime;

        public static AirdropSmoke Create(Vector3 position, float seconds)
        {
            var go = new GameObject("AirdropSmoke");
            go.transform.position = new Vector3(position.x, position.y + 0.05f, position.z);

            var smoke = go.AddComponent<AirdropSmoke>();
            smoke.Initialize(Mathf.Max(3f, seconds));
            return smoke;
        }

        private void Initialize(float seconds)
        {
            lifetime = seconds;

            particleTexture = RuntimePrimitives.CreateRadialTexture(64, 0.12f, "AirdropSmokePuff");
            particleMaterial = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            particleMaterial.mainTexture = particleTexture;
            particleMaterial.hideFlags = HideFlags.DontSave;

            var particleObject = new GameObject("Smoke");
            particleObject.transform.SetParent(transform, false);
            particleObject.transform.localPosition = Vector3.zero;

            particles = particleObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.playOnAwake = false;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.9f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 3.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.3f, 1.9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.76f, 0.055f, 0.03f, 0.70f);
            main.gravityModifier = -0.015f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.playOnAwake = true;

            var emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(72f);

            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.28f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.86f, 0.08f, 0.04f), 0f),
                    new GradientColorKey(new Color(0.50f, 0.03f, 0.02f), 0.65f),
                    new GradientColorKey(new Color(0.30f, 0.02f, 0.015f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.62f, 0.12f),
                    new GradientAlphaKey(0.34f, 0.62f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = particles.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 2.35f));

            var renderer = particleObject.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particleMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var glowObject = new GameObject("Glow");
            glowObject.transform.SetParent(transform, false);
            glowObject.transform.localPosition = new Vector3(0f, 1.4f, 0f);

            glow = glowObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.95f, 0.14f, 0.08f);
            glow.intensity = 1.5f;
            glow.range = 7f;
            glow.shadows = LightShadows.None;

            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            if (particles != null) particles.Play(true);

            float fadeStart = Mathf.Max(0f, lifetime - 2f);
            if (fadeStart > 0f) yield return new WaitForSeconds(fadeStart);

            if (particles != null)
            {
                var emission = particles.emission;
                emission.rateOverTime = new ParticleSystem.MinMaxCurve(0f);
            }

            float fadeSeconds = Mathf.Max(0.1f, lifetime - fadeStart);
            float elapsed = 0f;
            while (elapsed < fadeSeconds)
            {
                elapsed += Time.deltaTime;
                if (glow != null) glow.intensity = Mathf.Lerp(1.5f, 0f, Mathf.Clamp01(elapsed / fadeSeconds));
                yield return null;
            }

            // 烟柱到点即收（最后一批粒子在停喷前 2 秒生成、寿命 2.4 秒内自然消失）
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (particleMaterial != null) Destroy(particleMaterial);
            if (particleTexture != null) Destroy(particleTexture);
        }
    }
}
