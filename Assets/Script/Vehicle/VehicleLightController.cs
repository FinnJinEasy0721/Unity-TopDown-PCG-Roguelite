using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Vehicle
{
    /// <summary>单车灯分组：左前照灯、右前照灯、左后刹车灯、右后刹车灯。</summary>
    public enum VehicleLightId
    {
        HeadLeft = 0,
        HeadRight = 1,
        BrakeLeft = 2,
        BrakeRight = 3,
    }

    /// <summary>单个灯组的状态。</summary>
    public enum VehicleLightMode
    {
        Off = 0,
        On = 1,
        Flash = 2,
    }

    /// <summary>
    /// 车灯控制器：控制左前/右前照灯与左后/右后刹车灯的开启、关闭与闪烁。
    /// 车模本身没有独立灯具网格，所以运行时会按 <see cref="LampSlot.anchor"/> 生成灯体（发光方块 + 可选光源）。
    /// 灯位由菜单 TopDown/载具/生成车灯控制器 写入，也可在 Inspector 里微调或用右键菜单「按包围盒重算灯位」。
    /// 灯位与灯体都相对 <see cref="lampFrame"/>（留空则为本节点），模型车头方向与「X 左右 / -Y 车头 / +Z 上下」不一致时用它换算。
    /// 与警灯 <see cref="EmergencyLightController"/> 相互独立，可以同时挂在同一辆车上。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleLightController : MonoBehaviour
    {
        /// <summary>一组车灯的配置。</summary>
        [Serializable]
        public sealed class LampSlot
        {
            public VehicleLightId id;

            public VehicleLightMode mode = VehicleLightMode.Off;

            [Tooltip("灯体中心（LampFrame 局部空间，默认即控制器节点）：X 左右、-Y 车头、+Z 向上")]
            public Vector3 anchor;

            [Tooltip("灯体尺寸（米）：X 宽、Y 厚、Z 高")]
            public Vector3 size = new Vector3(0.3f, 0.06f, 0.12f);
        }

        private const string LampRootName = "VehicleLamps";
        private const float LampOffBrightness = 0.12f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("灯位")]
        [Tooltip("四组车灯，顺序固定为 左前 / 右前 / 左后 / 右后")]
        [SerializeField] private LampSlot[] lamps = Array.Empty<LampSlot>();
        [Tooltip("灯位已经按包围盒算过；关闭后 Awake 会重新估算（会覆盖手动微调）")]
        [SerializeField] private bool anchorsInitialized;
        [Tooltip("未初始化灯位时，运行时按渲染包围盒自动估算")]
        [SerializeField] private bool autoFitAnchors = true;
        [Tooltip("灯位与灯体的参考节点：留空则用本组件所在节点。控制器必须挂在车根、而模型车头方向不符合「X 左右 / -Y 车头 / +Z 上下」时，指向一个摆好朝向的子节点")]
        [SerializeField] private Transform lampFrame;
        [Tooltip("可选：直接用模型自带的灯具渲染器发光（顺序 左前 / 右前 / 左后 / 右后）。填了的槽位不再生成发光方块，因此不会出现盖在灯罩外面的方块")]
        [SerializeField] private Renderer[] modelLampRenderers = Array.Empty<Renderer>();

        [Header("闪烁")]
        [Tooltip("每秒亮灭次数")]
        [SerializeField, Min(0.05f)] private float flashFrequency = 1.6f;
        [Tooltip("一个周期里点亮的时间占比")]
        [SerializeField, Range(0.05f, 0.95f)] private float flashDutyCycle = 0.5f;

        [Header("前照灯")]
        [SerializeField] private Color headlightColor = new Color(1f, 0.95f, 0.78f, 1f);
        [Tooltip("灯罩自发光强度（HDR）")]
        [SerializeField, Min(0f)] private float headlightEmission = 5f;
        [Tooltip("是否额外生成前照灯光束（聚光灯）")]
        [SerializeField] private bool headlightBeam = true;
        [SerializeField, Min(0.1f)] private float headlightRange = 22f;
        [SerializeField, Range(1f, 179f)] private float headlightAngle = 55f;
        [SerializeField, Min(0f)] private float headlightIntensity = 3.2f;

        [Header("刹车灯")]
        [SerializeField] private Color brakeColor = new Color(1f, 0.1f, 0.08f, 1f);
        [Tooltip("灯罩自发光强度（HDR）")]
        [SerializeField, Min(0f)] private float brakeEmission = 4.5f;
        [Tooltip("是否额外生成刹车灯点光源")]
        [SerializeField] private bool brakeGlow = true;
        [SerializeField, Min(0f)] private float brakeRange = 3.2f;
        [SerializeField, Min(0f)] private float brakeIntensity = 1.4f;

        private readonly Renderer[] lampRenderers = new Renderer[4];
        private readonly Light[] lampLights = new Light[4];
        private readonly bool[] appliedState = new bool[4];
        private readonly bool[] usesModelLamp = new bool[4];
        private readonly bool[] slotSupportsEmission = new bool[4];
        private readonly List<Material> modelLampMaterials = new List<Material>();

        // MaterialPropertyBlock 必须在 Awake 里创建：MonoBehaviour 构造期不允许创建原生对象
        private MaterialPropertyBlock propertyBlock;

        private Transform lampRoot;
        private Material headlightMaterial;
        private Material brakeMaterial;
        private bool materialsSupportEmission;

        /// <summary>四组灯里是否有任意一组此刻是亮的。</summary>
        public bool IsAnyLampOn
        {
            get
            {
                for (int i = 0; i < appliedState.Length; i++)
                {
                    if (appliedState[i]) return true;
                }

                return false;
            }
        }

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();

            EnsureSlots();
            if (!anchorsInitialized && autoFitAnchors) FitAnchorsFromBounds();

            BuildLamps();

            for (int i = 0; i < lamps.Length; i++)
            {
                ApplySlot(i, IsSlotOn(lamps[i].mode, false), true);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < modelLampMaterials.Count; i++) DestroySafely(modelLampMaterials[i]);
            modelLampMaterials.Clear();

            DestroySafely(headlightMaterial);
            DestroySafely(brakeMaterial);
        }

        private void Update()
        {
            if (lamps == null || lamps.Length == 0) return;

            bool flashOn = Mathf.Repeat(Time.time * flashFrequency, 1f) < flashDutyCycle;

            for (int i = 0; i < lamps.Length; i++)
            {
                bool on = IsSlotOn(lamps[i].mode, flashOn);
                if (on != appliedState[i]) ApplySlot(i, on, false);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (lamps == null) return;

            Matrix4x4 previous = Gizmos.matrix;
            for (int i = 0; i < lamps.Length; i++)
            {
                LampSlot slot = lamps[i];
                if (slot == null) continue;

                Gizmos.color = IsHeadlight(slot.id) ? headlightColor : brakeColor;
                Gizmos.matrix = LampFrame.localToWorldMatrix *
                                Matrix4x4.TRS(slot.anchor, Quaternion.identity, SanitizeSize(slot.size));
                Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            }

            Gizmos.matrix = previous;
        }

#if UNITY_EDITOR
        // 在 Inspector 里新增组件时先按包围盒估一遍灯位，方便直接微调
        private void Reset() => FitAnchorsFromBounds();
#endif

        #region 对外接口

        /// <summary>灯位与灯体使用的参考节点（<see cref="lampFrame"/> 为空时为本节点）。</summary>
        public Transform LampFrame => lampFrame != null ? lampFrame : transform;

        /// <summary>读取某一组灯的设置。</summary>
        public VehicleLightMode GetMode(VehicleLightId id)
        {
            LampSlot slot = FindSlot(id);
            return slot != null ? slot.mode : VehicleLightMode.Off;
        }

        /// <summary>设置某一组灯的状态。</summary>
        public void SetMode(VehicleLightId id, VehicleLightMode mode)
        {
            EnsureSlots();
            int index = (int)id;
            lamps[index].mode = mode;
            ApplySlot(index, IsSlotOn(mode, CurrentFlashOn()), true);
        }

        /// <summary>四组灯一起设置。</summary>
        public void SetAll(VehicleLightMode mode)
        {
            EnsureSlots();
            for (int i = 0; i < lamps.Length; i++)
            {
                lamps[i].mode = mode;
                ApplySlot(i, IsSlotOn(mode, CurrentFlashOn()), true);
            }
        }

        /// <summary>只设置两只前照灯。</summary>
        public void SetHeadlights(VehicleLightMode mode) =>
            SetPair(VehicleLightId.HeadLeft, VehicleLightId.HeadRight, mode);

        /// <summary>只设置两只刹车灯。</summary>
        public void SetBrakeLights(VehicleLightMode mode) =>
            SetPair(VehicleLightId.BrakeLeft, VehicleLightId.BrakeRight, mode);

        /// <summary>刹车灯开关（常用于车辆制动/停车的逻辑调用）。</summary>
        public void SetBrakeLightsActive(bool on) =>
            SetBrakeLights(on ? VehicleLightMode.On : VehicleLightMode.Off);

        /// <summary>只设置左侧两只灯。</summary>
        public void SetLeftSide(VehicleLightMode mode) =>
            SetPair(VehicleLightId.HeadLeft, VehicleLightId.BrakeLeft, mode);

        /// <summary>只设置右侧两只灯。</summary>
        public void SetRightSide(VehicleLightMode mode) =>
            SetPair(VehicleLightId.HeadRight, VehicleLightId.BrakeRight, mode);

        /// <summary>某一组灯此刻是否点亮。</summary>
        public bool IsLampOn(VehicleLightId id) => appliedState[(int)id];

        /// <summary>灯组数量（正常为 4）。</summary>
        public int LampCount => lamps != null ? lamps.Length : 0;

        /// <summary>某一组灯的锚点（控制器局部空间）。</summary>
        public Vector3 GetAnchor(VehicleLightId id)
        {
            LampSlot slot = FindSlot(id);
            return slot != null ? slot.anchor : Vector3.zero;
        }

        /// <summary>某一组灯的灯体尺寸。</summary>
        public Vector3 GetLampSize(VehicleLightId id)
        {
            LampSlot slot = FindSlot(id);
            return slot != null ? slot.size : Vector3.zero;
        }

        public void TurnOn() => SetAll(VehicleLightMode.On);

        public void TurnOff() => SetAll(VehicleLightMode.Off);

        public void Flash() => SetAll(VehicleLightMode.Flash);

        [ContextMenu("车灯/全部开启")]
        private void ContextTurnOn() => TurnOn();

        [ContextMenu("车灯/全部关闭")]
        private void ContextTurnOff() => TurnOff();

        [ContextMenu("车灯/全部闪烁")]
        private void ContextFlash() => Flash();

        [ContextMenu("车灯/前照灯开启")]
        private void ContextHeadlightsOn() => SetHeadlights(VehicleLightMode.On);

        [ContextMenu("车灯/刹车灯开启")]
        private void ContextBrakeOn() => SetBrakeLights(VehicleLightMode.On);

        [ContextMenu("车灯/按包围盒重算灯位")]
        public void FitAnchorsFromBounds()
        {
            EnsureSlots();

            if (!TryGetBodyBounds(out Bounds bounds)) return;

            // 车模统一是 Z-up 资源：控制器局部空间里 +Z 向上、-Y 为车头、X 为左右。
            float halfWidth = Mathf.Min(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x));
            float lateral = Mathf.Max(0.2f, halfWidth - Mathf.Min(0.22f, halfWidth * 0.25f));

            float lampWidth = Mathf.Clamp(halfWidth * 0.3f, 0.22f, 0.5f);
            float lampHeight = lampWidth * 0.4f;
            Vector3 size = new Vector3(lampWidth, 0.06f, lampHeight);

            float headHeight;
            float brakeHeight;
            if (TryGetWheelGeometry(out Vector3 wheelCenter, out float wheelRadius))
            {
                headHeight = wheelCenter.z + wheelRadius * 0.9f;
                brakeHeight = wheelCenter.z + wheelRadius * 1.4f;
            }
            else
            {
                headHeight = bounds.min.z + bounds.size.z * 0.32f;
                brakeHeight = bounds.min.z + bounds.size.z * 0.4f;
            }

            float minHeight = bounds.min.z + lampHeight * 0.5f;
            float maxHeight = bounds.max.z - lampHeight * 0.5f;
            headHeight = Mathf.Clamp(headHeight, minHeight, maxHeight);
            brakeHeight = Mathf.Clamp(brakeHeight, minHeight, maxHeight);

            lamps[(int)VehicleLightId.HeadLeft].anchor = new Vector3(-lateral, bounds.min.y + size.y * 0.5f, headHeight);
            lamps[(int)VehicleLightId.HeadRight].anchor = new Vector3(lateral, bounds.min.y + size.y * 0.5f, headHeight);
            lamps[(int)VehicleLightId.BrakeLeft].anchor = new Vector3(-lateral, bounds.max.y - size.y * 0.5f, brakeHeight);
            lamps[(int)VehicleLightId.BrakeRight].anchor = new Vector3(lateral, bounds.max.y - size.y * 0.5f, brakeHeight);

            for (int i = 0; i < lamps.Length; i++)
            {
                lamps[i].size = size;
            }

            anchorsInitialized = true;

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        #endregion

        #region 内部实现

        private bool CurrentFlashOn() =>
            Mathf.Repeat(Time.time * flashFrequency, 1f) < flashDutyCycle;

        private static bool IsSlotOn(VehicleLightMode mode, bool flashOn)
        {
            switch (mode)
            {
                case VehicleLightMode.On: return true;
                case VehicleLightMode.Flash: return flashOn;
                default: return false;
            }
        }

        private static bool IsHeadlight(VehicleLightId id) =>
            id == VehicleLightId.HeadLeft || id == VehicleLightId.HeadRight;

        private void SetPair(VehicleLightId first, VehicleLightId second, VehicleLightMode mode)
        {
            EnsureSlots();
            SetMode(first, mode);
            SetMode(second, mode);
        }

        private LampSlot FindSlot(VehicleLightId id)
        {
            if (lamps == null) return null;
            for (int i = 0; i < lamps.Length; i++)
            {
                if (lamps[i] != null && lamps[i].id == id) return lamps[i];
            }

            return null;
        }

        private void EnsureSlots()
        {
            if (lamps != null && lamps.Length == 4 && FindSlot(VehicleLightId.HeadLeft) != null &&
                FindSlot(VehicleLightId.HeadRight) != null && FindSlot(VehicleLightId.BrakeLeft) != null &&
                FindSlot(VehicleLightId.BrakeRight) != null)
            {
                return;
            }

            LampSlot[] previous = lamps;
            lamps = new LampSlot[4];
            for (int i = 0; i < lamps.Length; i++)
            {
                var id = (VehicleLightId)i;
                LampSlot existing = null;
                if (previous != null)
                {
                    for (int j = 0; j < previous.Length; j++)
                    {
                        if (previous[j] != null && previous[j].id == id)
                        {
                            existing = previous[j];
                            break;
                        }
                    }
                }

                lamps[i] = existing ?? new LampSlot { id = id };
            }
        }

        private void ApplySlot(int index, bool on, bool force)
        {
            if (!force && appliedState[index] == on) return;

            appliedState[index] = on;
            if (lamps == null || index >= lamps.Length) return;

            LampSlot slot = lamps[index];
            bool headlight = IsHeadlight(slot.id);
            Color color = headlight ? headlightColor : brakeColor;
            float emission = headlight ? headlightEmission : brakeEmission;

            Renderer renderer = lampRenderers[index];
            if (renderer != null)
            {
                if (propertyBlock == null) propertyBlock = new MaterialPropertyBlock();

                propertyBlock.Clear();

                // 模型自带灯具只改自发光，保留灯罩本色；生成的方块连底色一起改
                if (!usesModelLamp[index])
                {
                    // 生成的灯体是虚拟几何，关灯时整块隐藏，避免车身外露出一块暗方块
                    renderer.enabled = on;

                    Color baseColor = on ? color : new Color(
                        color.r * LampOffBrightness,
                        color.g * LampOffBrightness,
                        color.b * LampOffBrightness,
                        1f);
                    propertyBlock.SetColor(ColorId, baseColor);
                }

                if (slotSupportsEmission[index])
                {
                    propertyBlock.SetColor(EmissionColorId, on ? color * emission : Color.black);
                }

                renderer.SetPropertyBlock(propertyBlock);
            }

            Light lampLight = lampLights[index];
            if (lampLight != null) lampLight.enabled = on;
        }

        private void BuildLamps()
        {
            if (lampRoot == null)
            {
                Transform existing = LampFrame.Find(LampRootName);
                if (existing != null)
                {
                    lampRoot = existing;
                }
                else
                {
                    var rootObject = new GameObject(LampRootName);
                    rootObject.transform.SetParent(LampFrame, false);
                    lampRoot = rootObject.transform;
                }
            }

            if (headlightMaterial == null) headlightMaterial = CreateLampMaterial("VehicleHeadLight");
            if (brakeMaterial == null) brakeMaterial = CreateLampMaterial("VehicleBrakeLight");

            materialsSupportEmission = headlightMaterial.HasProperty(EmissionColorId);

            for (int i = 0; i < lamps.Length; i++)
            {
                if (lampRenderers[i] != null) continue;

                LampSlot slot = lamps[i];
                bool headlight = IsHeadlight(slot.id);
                bool wantsLight = headlight ? headlightBeam : brakeGlow;

                Renderer modelLamp = GetModelLamp(i);
                if (modelLamp != null)
                {
                    usesModelLamp[i] = true;
                    lampRenderers[i] = modelLamp;
                    slotSupportsEmission[i] = PrepareModelLamp(modelLamp);
                    if (wantsLight) lampLights[i] = CreateSlotLampLight(slot, headlight);
                    continue;
                }

                GameObject lampObject = CreateLampObject(slot);
                var renderer = lampObject.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = headlight ? headlightMaterial : brakeMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                lampRenderers[i] = renderer;
                slotSupportsEmission[i] = materialsSupportEmission;

                if (wantsLight) lampLights[i] = CreateLampLight(lampObject.transform, headlight);
            }
        }

        private Renderer GetModelLamp(int index)
        {
            if (modelLampRenderers == null || index >= modelLampRenderers.Length) return null;
            return modelLampRenderers[index];
        }

        /// <summary>为模型自带灯具打开自发光通道（生成材质实例，不污染共享材质），返回是否支持自发光。</summary>
        private bool PrepareModelLamp(Renderer renderer)
        {
            Material material = renderer.material;
            if (material == null) return false;

            modelLampMaterials.Add(material);
            if (!material.HasProperty(EmissionColorId)) return false;

            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor(EmissionColorId, Color.black);
            return true;
        }

        /// <summary>模型自带灯具没有独立的灯体位，按槽位锚点建一个只放光源的空节点。</summary>
        private Light CreateSlotLampLight(LampSlot slot, bool headlight)
        {
            var anchorObject = new GameObject("LampLight_" + slot.id);
            Transform anchorTransform = anchorObject.transform;
            anchorTransform.SetParent(lampRoot, false);
            anchorTransform.localPosition = slot.anchor;
            anchorTransform.localRotation = Quaternion.identity;
            anchorTransform.localScale = Vector3.one;
            return CreateLampLight(anchorTransform, headlight);
        }

        private GameObject CreateLampObject(LampSlot slot)
        {
            GameObject lampObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lampObject.name = "Lamp_" + slot.id;

            Collider collider = lampObject.GetComponent<Collider>();
            if (collider != null) DestroySafely(collider);

            Transform lampTransform = lampObject.transform;
            lampTransform.SetParent(lampRoot, false);
            lampTransform.localPosition = slot.anchor;
            lampTransform.localRotation = Quaternion.identity;
            lampTransform.localScale = SanitizeSize(slot.size);

            return lampObject;
        }

        private Light CreateLampLight(Transform lampTransform, bool headlight)
        {
            var lightObject = new GameObject("Light");
            lightObject.transform.SetParent(lampTransform, false);

            var lampLight = lightObject.AddComponent<Light>();
            lampLight.shadows = LightShadows.None;
            lampLight.enabled = false;

            if (headlight)
            {
                lampLight.type = LightType.Spot;
                lampLight.color = headlightColor;
                lampLight.range = headlightRange;
                lampLight.spotAngle = headlightAngle;
                lampLight.intensity = headlightIntensity;

                // 车模在局部空间里 -Y 是车头、+Z 向上；把灯光的 +Z 转到 -Y、+Y 转到 +Z。
                lightObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                lightObject.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            }
            else
            {
                lampLight.type = LightType.Point;
                lampLight.color = brakeColor;
                lampLight.range = brakeRange;
                lampLight.intensity = brakeIntensity;
            }

            return lampLight;
        }

        private static Material CreateLampMaterial(string materialName)
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var material = new Material(shader) { name = materialName };
            if (material.HasProperty(EmissionColorId))
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor(EmissionColorId, Color.black);
            }

            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.35f);
            material.SetColor(ColorId, Color.black);
            return material;
        }

        private bool TryGetBodyBounds(out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                if (lampRoot != null && renderer.transform.IsChildOf(lampRoot)) continue;

                Bounds world = renderer.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var worldPoint = new Vector3(
                        (corner & 1) == 0 ? world.min.x : world.max.x,
                        (corner & 2) == 0 ? world.min.y : world.max.y,
                        (corner & 4) == 0 ? world.min.z : world.max.z);

                    Vector3 local = LampFrame.InverseTransformPoint(worldPoint);
                    if (!hasBounds)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }

            return hasBounds;
        }

        private bool TryGetWheelGeometry(out Vector3 center, out float radius)
        {
            center = Vector3.zero;
            radius = 0f;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                if (!renderer.name.StartsWith("Wheel_", StringComparison.OrdinalIgnoreCase)) continue;

                center = LampFrame.InverseTransformPoint(renderer.bounds.center);
                radius = Vector3.Dot(renderer.bounds.extents, Vector3.up);
                return radius > 0.01f;
            }

            return false;
        }

        private static Vector3 SanitizeSize(Vector3 size)
        {
            return new Vector3(
                size.x > 0.001f ? size.x : 0.3f,
                size.y > 0.001f ? size.y : 0.06f,
                size.z > 0.001f ? size.z : 0.12f);
        }

        private static void DestroySafely(UnityEngine.Object target)
        {
            if (target == null) return;

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        #endregion
    }
}
