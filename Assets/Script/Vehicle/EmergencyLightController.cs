using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Vehicle
{
    /// <summary>警灯闪烁样式。</summary>
    public enum EmergencyLightMode
    {
        /// <summary>关闭。</summary>
        Off = 0,

        /// <summary>常亮。</summary>
        Steady = 1,

        /// <summary>红蓝交替。</summary>
        Alternate = 2,

        /// <summary>红蓝各连闪两下再停顿（警车常见节奏）。</summary>
        DoubleFlash = 3,

        /// <summary>红蓝同时高频频闪。</summary>
        Strobe = 4,
    }

    /// <summary>
    /// 车载警灯控制器：直接驱动灯罩网格材质的自发光，可选再生成红/蓝点光源。
    /// 灯组默认按子物体/材质名里的 red / blue 自动收集，也可以手动指定。
    /// 只在运行时创建材质实例，不改动预制体里的共享材质。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmergencyLightController : MonoBehaviour
    {
        [Header("灯组")]
        [Tooltip("红色灯罩的渲染器；留空时按名字自动收集")]
        [SerializeField] private Renderer[] redLights = Array.Empty<Renderer>();
        [Tooltip("蓝色灯罩的渲染器；留空时按名字自动收集")]
        [SerializeField] private Renderer[] blueLights = Array.Empty<Renderer>();
        [Tooltip("灯组为空时，按名称里的 red / blue 自动收集子物体")]
        [SerializeField] private bool autoCollectLights = true;

        [Header("颜色与亮度")]
        [SerializeField] private Color redColor = new Color(1f, 0.1f, 0.1f, 1f);
        [SerializeField] private Color blueColor = new Color(0.15f, 0.35f, 1f, 1f);
        [Tooltip("自发光强度，越高越亮（HDR）")]
        [SerializeField, Min(0f)] private float emissionIntensity = 4f;

        [Header("闪烁")]
        [SerializeField] private EmergencyLightMode mode = EmergencyLightMode.Alternate;
        [Tooltip("交替/频闪的切换间隔（秒）")]
        [SerializeField, Min(0.02f)] private float switchInterval = 0.32f;
        [Tooltip("连闪之后的停顿（秒），只对 DoubleFlash 有效")]
        [SerializeField, Min(0f)] private float pauseSeconds = 0.8f;
        [SerializeField] private bool playOnAwake = true;

        [Header("点光源（可选）")]
        [Tooltip("是否在灯组位置额外生成红色/蓝色点光源")]
        [SerializeField] private bool createPointLights = true;
        [SerializeField, Min(0f)] private float pointLightIntensity = 2.5f;
        [SerializeField, Min(0.1f)] private float pointLightRange = 7f;

        private Material[] redMaterials = Array.Empty<Material>();
        private Material[] blueMaterials = Array.Empty<Material>();
        private Light redPointLight;
        private Light bluePointLight;

        private Step[] sequence = Array.Empty<Step>();
        private int stepIndex;
        private float stepTimer;

        private bool lightsEnabled = true;
        private bool lastRed;
        private bool lastBlue;
        private bool appliedOnce;

        /// <summary>当前闪烁样式。</summary>
        public EmergencyLightMode Mode => mode;

        /// <summary>当前是否处于开启状态（样式非 Off 且总开关打开）。</summary>
        public bool IsOn => lightsEnabled && mode != EmergencyLightMode.Off;

        private void Awake()
        {
            CollectLightsIfNeeded();
            PrepareMaterials();
            CreatePointLightsIfNeeded();

            lightsEnabled = playOnAwake;
            RebuildSequence();
            ForceOff();
        }

        private void OnDestroy()
        {
            DestroyMaterials(redMaterials);
            DestroyMaterials(blueMaterials);
        }

        private void Update()
        {
            if (!lightsEnabled || sequence.Length == 0)
            {
                SetGroups(false, false);
                return;
            }

            stepTimer += Time.deltaTime;

            Step step = sequence[stepIndex];
            while (stepTimer >= step.duration && sequence.Length > 0)
            {
                stepTimer -= step.duration;
                stepIndex = (stepIndex + 1) % sequence.Length;
                step = sequence[stepIndex];
            }

            SetGroups(step.red, step.blue);
        }

        #region 对外接口

        /// <summary>切换闪烁样式。</summary>
        public void SetMode(EmergencyLightMode newMode)
        {
            mode = newMode;
            RebuildSequence();
            stepIndex = 0;
            stepTimer = 0f;

            if (newMode == EmergencyLightMode.Off) ForceOff();
            else lightsEnabled = true;
        }

        /// <summary>总开关：关闭时立刻熄灭，重新打开会继续按当前样式闪。</summary>
        public void SetLightsEnabled(bool value)
        {
            lightsEnabled = value;
            if (!value) ForceOff();
        }

        public void TurnOn() => SetLightsEnabled(true);

        public void TurnOff() => SetLightsEnabled(false);

        [ContextMenu("警灯/开启")]
        private void ContextTurnOn() => TurnOn();

        [ContextMenu("警灯/关闭")]
        private void ContextTurnOff() => TurnOff();

        [ContextMenu("警灯/样式-红蓝交替")]
        private void ContextAlternate() => SetMode(EmergencyLightMode.Alternate);

        [ContextMenu("警灯/样式-双闪")]
        private void ContextDoubleFlash() => SetMode(EmergencyLightMode.DoubleFlash);

        [ContextMenu("警灯/样式-频闪")]
        private void ContextStrobe() => SetMode(EmergencyLightMode.Strobe);

        [ContextMenu("警灯/样式-常亮")]
        private void ContextSteady() => SetMode(EmergencyLightMode.Steady);

        #endregion

        #region 内部实现

        private readonly struct Step
        {
            public Step(bool red, bool blue, float duration)
            {
                this.red = red;
                this.blue = blue;
                this.duration = Mathf.Max(0.01f, duration);
            }

            public readonly bool red;
            public readonly bool blue;
            public readonly float duration;
        }

        private void RebuildSequence()
        {
            switch (mode)
            {
                case EmergencyLightMode.Steady:
                    sequence = new[] { new Step(true, true, 1f) };
                    break;

                case EmergencyLightMode.Alternate:
                    sequence = new[]
                    {
                        new Step(true, false, switchInterval),
                        new Step(false, true, switchInterval),
                    };
                    break;

                case EmergencyLightMode.DoubleFlash:
                    const float flash = 0.09f;
                    float pause = Mathf.Max(0f, pauseSeconds);
                    sequence = new[]
                    {
                        new Step(true, false, flash),
                        new Step(false, false, flash),
                        new Step(true, false, flash),
                        new Step(false, false, pause),
                        new Step(false, true, flash),
                        new Step(false, false, flash),
                        new Step(false, true, flash),
                        new Step(false, false, pause),
                    };
                    break;

                case EmergencyLightMode.Strobe:
                    sequence = new[]
                    {
                        new Step(true, true, 0.05f),
                        new Step(false, false, 0.07f),
                    };
                    break;

                default:
                    sequence = Array.Empty<Step>();
                    break;
            }
        }

        private void SetGroups(bool red, bool blue)
        {
            if (appliedOnce && red == lastRed && blue == lastBlue) return;

            lastRed = red;
            lastBlue = blue;
            appliedOnce = true;

            ApplyGroup(redMaterials, red, redColor);
            ApplyGroup(blueMaterials, blue, blueColor);

            if (redPointLight != null) redPointLight.enabled = red;
            if (bluePointLight != null) bluePointLight.enabled = blue;
        }

        private void ApplyGroup(Material[] materials, bool on, Color color)
        {
            if (materials == null) return;

            Color emission = on ? color * emissionIntensity : Color.black;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                materials[i].SetColor("_EmissionColor", emission);
            }
        }

        private void ForceOff()
        {
            lastRed = false;
            lastBlue = false;
            appliedOnce = true;
            stepIndex = 0;
            stepTimer = 0f;

            ApplyGroup(redMaterials, false, redColor);
            ApplyGroup(blueMaterials, false, blueColor);

            if (redPointLight != null) redPointLight.enabled = false;
            if (bluePointLight != null) bluePointLight.enabled = false;
        }

        private void PrepareMaterials()
        {
            redMaterials = CreateMaterialInstances(redLights);
            blueMaterials = CreateMaterialInstances(blueLights);
        }

        private static Material[] CreateMaterialInstances(Renderer[] renderers)
        {
            if (renderers == null || renderers.Length == 0) return Array.Empty<Material>();

            var materials = new Material[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                // material 会创建实例，避免影响预制体里的共享材质
                Material instance = renderer.material;
                if (instance == null) continue;

                instance.EnableKeyword("_EMISSION");
                instance.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                instance.SetColor("_EmissionColor", Color.black);
                materials[i] = instance;
            }

            return materials;
        }

        private static void DestroyMaterials(Material[] materials)
        {
            if (materials == null) return;

            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null) Destroy(materials[i]);
            }
        }

        private void CollectLightsIfNeeded()
        {
            if (!autoCollectLights) return;
            if (redLights.Length > 0 && blueLights.Length > 0) return;

            var red = new List<Renderer>();
            var blue = new List<Renderer>();

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;

                string materialName = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : string.Empty;
                string label = (renderer.name + " " + materialName).ToLowerInvariant();

                if (label.Contains("red")) red.Add(renderer);
                else if (label.Contains("blue")) blue.Add(renderer);
            }

            if (redLights.Length == 0) redLights = red.ToArray();
            if (blueLights.Length == 0) blueLights = blue.ToArray();
        }

        private void CreatePointLightsIfNeeded()
        {
            if (!createPointLights) return;

            redPointLight = CreatePointLight("RedBeaconLight", redLights, redColor);
            bluePointLight = CreatePointLight("BlueBeaconLight", blueLights, blueColor);
        }

        private Light CreatePointLight(string lightName, Renderer[] group, Color color)
        {
            if (group == null || group.Length == 0) return null;

            if (!TryGetGroupCenter(group, out Vector3 worldCenter)) return null;

            var lightObject = new GameObject(lightName);
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.position = worldCenter + Vector3.up * 0.3f;

            var pointLight = lightObject.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = color;
            pointLight.range = pointLightRange;
            pointLight.intensity = pointLightIntensity;
            pointLight.shadows = LightShadows.None;
            pointLight.enabled = false;

            return pointLight;
        }

        private static bool TryGetGroupCenter(Renderer[] group, out Vector3 center)
        {
            center = Vector3.zero;
            bool hasBounds = false;
            Bounds bounds = default;

            foreach (Renderer renderer in group)
            {
                if (renderer == null) continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (!hasBounds) return false;

            center = bounds.center;
            return true;
        }

        #endregion
    }
}
