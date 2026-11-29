using System.Collections.Generic;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 武器槽的 3D 缩略图：用一台正交相机把每把武器渲染到独立的透明 RenderTexture。
    /// 复用 <see cref="WeaponDefinition"/> 里已经标定好的朝向/缩放，缩略图与手持模型一致；
    /// 渲染装置放在远离场景的位置并使用专用层，主相机看不到它。
    /// </summary>
    public sealed class WeaponThumbnailRenderer : System.IDisposable
    {
        private const int TextureWidth = 320;
        private const int TextureHeight = 104;
        private const float CameraDistance = 6f;
        private const float FitMargin = 1.18f;

        /// <summary>
        /// 统一的取景高度：所有武器按同一世界尺度出图，手枪就该比步枪小。
        /// 只用「自动取景」会把每把枪都放大到满框，五张图看起来一样大。
        /// </summary>
        private const float ReferenceOrthoSize = 0.24f;

        private readonly Dictionary<WeaponDefinition, RenderTexture> cache = new Dictionary<WeaponDefinition, RenderTexture>();
        private Transform rig;
        private Transform pivot;
        private Camera camera;
        private GameObject instance;
        private int layer = 9;

        public WeaponThumbnailRenderer()
        {
            Build();
        }

        public RenderTexture GetIcon(WeaponDefinition definition)
        {
            if (definition == null || definition.Prefab == null) return null;
            if (cache.TryGetValue(definition, out RenderTexture cached) && cached != null) return cached;

            RenderTexture texture = Render(definition);
            cache[definition] = texture;
            return texture;
        }

        public void Dispose()
        {
            ClearInstance();

            if (camera != null) camera.targetTexture = null;

            if (rig != null)
            {
                Object.Destroy(rig.gameObject);
                rig = null;
            }

            foreach (RenderTexture texture in cache.Values)
            {
                if (texture == null) continue;
                texture.Release();
                Object.Destroy(texture);
            }

            cache.Clear();
        }

        private void Build()
        {
            int namedLayer = LayerMask.NameToLayer("MenuPreview");
            if (namedLayer >= 0) layer = namedLayer;

            var rigObject = new GameObject("HudThumbnailRig");
            rigObject.transform.position = new Vector3(0f, -3200f, 0f);
            rigObject.layer = layer;
            rig = rigObject.transform;

            var pivotObject = new GameObject("Pivot");
            pivotObject.transform.SetParent(rig, false);
            pivotObject.layer = layer;
            pivot = pivotObject.transform;

            var cameraObject = new GameObject("HudThumbnailCamera", typeof(Camera));
            cameraObject.transform.SetParent(rig, false);
            cameraObject.layer = layer;

            camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.cullingMask = 1 << layer;
            camera.orthographic = true;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 40f;
            camera.allowHDR = false;
            camera.allowMSAA = true;
            camera.depth = -50;
            camera.enabled = false;

            CreateLight("Key", new Color(1f, 0.95f, 0.88f), 2.15f, Quaternion.Euler(32f, -46f, 0f));
            CreateLight("Fill", new Color(0.62f, 0.74f, 0.94f), 0.85f, Quaternion.Euler(12f, 150f, 0f));
            CreateLight("Rim", new Color(1f, 0.85f, 0.64f), 1.35f, Quaternion.Euler(-26f, 74f, 0f));
        }

        private void CreateLight(string name, Color color, float intensity, Quaternion rotation)
        {
            var lightObject = new GameObject(name, typeof(Light));
            lightObject.transform.SetParent(rig, false);
            lightObject.transform.rotation = rotation;
            lightObject.layer = layer;

            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << layer;
        }

        private RenderTexture Render(WeaponDefinition definition)
        {
            if (rig == null) Build();
            ClearInstance();

            var texture = new RenderTexture(TextureWidth, TextureHeight, 16, RenderTextureFormat.ARGB32)
            {
                name = "HudWeaponIcon_" + definition.DisplayName,
                antiAliasing = 2,
                hideFlags = HideFlags.DontSave,
            };
            texture.Create();

            instance = Object.Instantiate(definition.Prefab, pivot, false);
            instance.name = "HudThumbnail_" + definition.DisplayName;
            SetLayerRecursively(instance, layer);
            DisablePhysics(instance);

            float scale = Mathf.Max(0.05f, definition.ModelScale);
            float girth = Mathf.Max(0.05f, definition.ModelGirthScale);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = definition.ModelOrientation;
            instance.transform.localScale = new Vector3(scale * girth, scale * girth, scale);

            // 略微俯视 + 侧前方 3/4 角度：既能读出枪身长度，也能看到弹匣与瞄具轮廓
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.Euler(0f, 104f, 0f);

            if (!TryGetBounds(instance, out Bounds bounds))
            {
                ClearInstance();
                return texture;
            }

            // 把包围盒中心挪到装置原点，相机才能按统一的取景规则摆放
            pivot.position -= bounds.center - rig.position;

            if (!TryGetBounds(instance, out bounds))
            {
                ClearInstance();
                return texture;
            }

            Quaternion rotation = Quaternion.Euler(11f, 0f, 0f);
            Vector3 center = bounds.center;
            Vector3 forward = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;

            Vector3 extents = bounds.extents;
            float halfWidth = 0f;
            float halfHeight = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y,
                    (i & 4) == 0 ? -extents.z : extents.z);
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(corner, right)));
                halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(corner, up)));
            }

            float aspect = TextureWidth / (float)TextureHeight;
            float fitted = Mathf.Max(halfHeight, halfWidth / aspect) * FitMargin;
            camera.orthographicSize = Mathf.Max(fitted, ReferenceOrthoSize);
            camera.transform.rotation = rotation;
            camera.transform.position = center - forward * CameraDistance;
            camera.targetTexture = texture;

            // 缩略图在进入游戏初期（可能是深夜/雷雨）渲染，环境光会偏暗；
            // 这里临时切到中性平光，渲染完立刻还原，画面帧不会看到这次切换。
            var ambientMode = RenderSettings.ambientMode;
            Color ambientColor = RenderSettings.ambientLight;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.44f, 0.45f, 0.48f);

            camera.Render();

            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambientColor;

            camera.targetTexture = null;
            ClearInstance();
            return texture;
        }

        private void ClearInstance()
        {
            if (instance == null) return;

            // Destroy 要等到帧末才生效，下一次 Render 会连带渲染到上一把武器；
            // 先失活再销毁，保证每张缩略图里只有一把枪。
            instance.SetActive(false);
            Object.Destroy(instance);
            instance = null;
        }

        private static void SetLayerRecursively(GameObject root, int target)
        {
            root.layer = target;
            foreach (Transform child in root.transform) SetLayerRecursively(child.gameObject, target);
        }

        private static void DisablePhysics(GameObject root)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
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
    }
}
