using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单背景的轻量雨：比游戏里的 ProceduralRain 覆盖范围更大（正交相机视野宽），
    /// 固定在楼群上方往下落，只求在边缘能看到斜雨丝，不参与任何玩法。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuBackdropRain : MonoBehaviour
    {
        [Header("覆盖范围")]
        [SerializeField, Min(1f)] private float boxSize = 130f;
        [SerializeField, Min(1f)] private float boxDepth = 130f;
        [SerializeField, Min(0f)] private float boxHeight = 14f;

        [Header("雨丝")]
        [SerializeField, Min(0.1f)] private float fallSpeed = 17f;
        [SerializeField] private float windSpeed = 1.6f;
        [SerializeField, Min(1f)] private float emissionRate = 900f;
        [SerializeField, Min(1)] private int maxParticles = 2600;
        [SerializeField] private Color rainColor = new Color(0.72f, 0.80f, 0.92f, 0.30f);

        private ParticleSystem system;
        private Material material;
        private Texture2D texture;

        private void Awake() => Build();

        private void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (material != null) Destroy(material);
            if (texture != null) Destroy(texture);
        }

        private void Build()
        {
            system = GetComponent<ParticleSystem>();
            if (system == null) system = gameObject.AddComponent<ParticleSystem>();

            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.026f, 0.044f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.75f, 1.25f);
            main.startSizeZ = 0.03f;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.09f, 0.09f);
            main.startColor = rainColor;
            main.maxParticles = Mathf.Max(1, maxParticles);
            main.gravityModifier = 0f;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = emissionRate;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(boxSize, 0.1f, boxDepth);
            shape.position = new Vector3(0f, boxHeight, 0f);

            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // 三个轴必须同一种曲线模式，否则会抛 "Particle Velocity curves must all be in the same mode"
            velocity.x = new ParticleSystem.MinMaxCurve(windSpeed * 0.8f, windSpeed * 1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-fallSpeed * 1.12f, -fallSpeed * 0.88f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = CreateMaterial();

            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            system.Play();
        }

        private Material CreateMaterial()
        {
            texture = CreateStreakTexture();

            material = RuntimePrimitives.CreateUnlitMaterial(rainColor);
            material.name = "MenuRainStreak (Runtime)";
            material.mainTexture = texture;
            material.hideFlags = HideFlags.DontSave;
            return material;
        }

        private static Texture2D CreateStreakTexture()
        {
            const int width = 8;
            const int height = 48;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MenuRainStreak",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                float verticalFade = Mathf.Sin(v * Mathf.PI);

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width * 2f - 1f;
                    float horizontalFade = 1f - Mathf.Clamp01(Mathf.Abs(u));
                    float alpha = Mathf.Clamp01(verticalFade * horizontalFade * 1.2f);
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
