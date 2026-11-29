using TopDown.Weapon;
using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 装备配置里的 3D 武器预览台：一台独立相机把武器渲染到 RenderTexture，模型缓慢自转。
    /// 整个预览装置放在远离菜单的位置，并用专用层与主相机隔离，因此不会出现在 UI 背景里。
    /// </summary>
    public sealed class WeaponPreviewStage : MonoBehaviour
    {
        private const string PreviewLayerName = "MenuPreview";

        [Tooltip("左右摆动的幅度（度）：只在侧视两侧小幅转动，避免转到正对相机的细长端面")]
        [SerializeField] private float swayDegrees = 38f;
        [SerializeField] private float swaySpeed = 0.5f;
        [Tooltip("渲染纹理尺寸需与显示区比例一致，否则模型会被拉扁")]
        [SerializeField] private int textureWidth = 720;
        [SerializeField] private int textureHeight = 355;

        private RenderTexture target;
        private Camera previewCamera;
        private Transform rig;
        private Transform pivot;
        private GameObject instance;
        private WeaponDefinition currentDefinition;
        private int previewLayer = 31;
        private float swayTime;

        public RenderTexture Target => target;

        public void Build()
        {
            if (target != null) return;

            int namedLayer = LayerMask.NameToLayer(PreviewLayerName);
            if (namedLayer >= 0) previewLayer = namedLayer;

            target = new RenderTexture(textureWidth, textureHeight, 16, RenderTextureFormat.ARGB32)
            {
                name = "WeaponPreviewRT",
                antiAliasing = 4,
                hideFlags = HideFlags.DontSave
            };
            target.Create();

            // 装置放在场景根部而不是 UI 画布下：画布的 scaleFactor 会缩放子物体，
            // 让世界坐标里的模型尺寸和相机距离对不上。
            var rigObject = new GameObject("WeaponPreviewRig");
            rig = rigObject.transform;
            rig.position = new Vector3(0f, -3000f, 0f);
            rigObject.layer = previewLayer;

            var pivotObject = new GameObject("Pivot");
            pivot = pivotObject.transform;
            pivot.SetParent(rig, false);
            pivot.localPosition = Vector3.zero;
            pivotObject.layer = previewLayer;

            var cameraObject = new GameObject("PreviewCamera", typeof(Camera));
            cameraObject.transform.SetParent(rig, false);

            previewCamera = cameraObject.GetComponent<Camera>();
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            previewCamera.cullingMask = 1 << previewLayer;
            previewCamera.fieldOfView = 26f;
            previewCamera.nearClipPlane = 0.02f;
            previewCamera.farClipPlane = 30f;
            previewCamera.targetTexture = target;
            previewCamera.allowHDR = false;
            previewCamera.depth = -20;

            BuildLights();
        }

        private void BuildLights()
        {
            CreateLight("KeyLight", new Color(1f, 0.95f, 0.86f), 2.05f, Quaternion.Euler(34f, -42f, 0f));
            CreateLight("FillLight", new Color(0.60f, 0.72f, 0.92f), 0.55f, Quaternion.Euler(14f, 148f, 0f));
            CreateLight("RimLight", new Color(1f, 0.84f, 0.62f), 1.45f, Quaternion.Euler(-24f, 76f, 0f));
        }

        private void CreateLight(string name, Color color, float intensity, Quaternion rotation)
        {
            var lightObject = new GameObject(name, typeof(Light));
            lightObject.transform.SetParent(rig, false);
            lightObject.transform.rotation = rotation;
            lightObject.layer = previewLayer;

            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << previewLayer;
        }

        public void SetWeapon(WeaponDefinition definition)
        {
            // 焦点在同一个槽位的不同行之间移动时会重复调用，武器没变就不必重建模型
            if (definition == currentDefinition && instance != null) return;
            if (definition == null && instance == null) return;

            Clear();
            if (definition == null || definition.Prefab == null) return;
            if (pivot == null) Build();

            currentDefinition = definition;
            instance = Instantiate(definition.Prefab, pivot, false);
            instance.name = "Preview_" + definition.DisplayName;
            SetLayerRecursively(instance, previewLayer);

            float scale = Mathf.Max(0.05f, definition.ModelScale);
            float girth = Mathf.Max(0.05f, definition.ModelGirthScale);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = definition.ModelOrientation;
            instance.transform.localScale = new Vector3(scale * girth, scale * girth, scale);

            if (!TryGetBounds(instance, out Bounds bounds)) return;

            // 把模型包围盒中心搬到旋转轴上
            Vector3 size = bounds.size;
            pivot.position += rig.position - bounds.center;
            // 枪身长度方向在模型本地 Z 轴：先转 90° 让枪横在画面里，再从这个角度缓慢自转
            pivot.localRotation = Quaternion.Euler(0f, 90f, 0f);

            // 模型绕 Y 轴自转，横向按 XZ 对角线算，转到侧面时也不会贴边
            float halfWidth = Mathf.Max(0.02f, Mathf.Sqrt(size.x * size.x + size.z * size.z) * 0.5f);
            float halfHeight = Mathf.Max(0.02f, size.y * 0.5f);

            float aspect = Mathf.Max(0.1f, textureWidth / (float)textureHeight);
            float halfVertical = Mathf.Tan(previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfHorizontal = halfVertical * aspect;

            // 让最紧的一边刚好落在画面内；透视下靠近相机的一端还会放大，
            // 所以边距要留得比正交投影算出来的更宽一些
            const float margin = 1.42f;
            float distance = Mathf.Max(halfHeight / halfVertical, halfWidth / halfHorizontal) * margin;
            Vector3 center = rig.position;

            previewCamera.transform.position = center + new Vector3(0f, halfHeight * 0.6f, -distance);
            previewCamera.transform.rotation = Quaternion.LookRotation(center - previewCamera.transform.position, Vector3.up);
            previewCamera.nearClipPlane = Mathf.Max(0.01f, distance * 0.04f);
            previewCamera.farClipPlane = distance * 5f;
        }

        public void Clear()
        {
            currentDefinition = null;

            if (instance != null)
            {
                Destroy(instance);
                instance = null;
            }

            if (pivot != null)
            {
                pivot.localPosition = Vector3.zero;
                pivot.localRotation = Quaternion.identity;
            }
        }

        private void Update()
        {
            if (pivot == null) return;

            // 在侧视图两侧来回摆动：整圈自转会转到正对相机的端面，武器只剩一根细条
            swayTime += Time.unscaledDeltaTime * swaySpeed;
            float yaw = 90f + Mathf.Sin(swayTime) * swayDegrees;
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void OnDestroy()
        {
            Clear();

            if (previewCamera != null) previewCamera.targetTexture = null;

            if (rig != null)
            {
                Destroy(rig.gameObject);
                rig = null;
            }

            if (target != null)
            {
                target.Release();
                Destroy(target);
                target = null;
            }
        }

        private static bool TryGetBounds(GameObject root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            bounds = new Bounds(root.transform.position, Vector3.one * 0.1f);

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || renderer is ParticleSystemRenderer) continue;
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

            return hasBounds;
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            root.layer = layer;
            foreach (Transform child in root.transform) SetLayerRecursively(child.gameObject, layer);
        }
    }
}
