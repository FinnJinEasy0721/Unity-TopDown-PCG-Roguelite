using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 玩家补光：只照亮玩家自身（含手里的武器），不照亮环境。
    /// 做法是把玩家所有渲染器放到专用层，并把补光的 cullingMask 限定到这一层——
    /// 内置管线里没有「只照单个物体」的开关，层过滤是唯一可靠的方式。
    /// 补光本身只是普通 Light，不参与任何逻辑，删掉它不影响玩法。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterFillLight : MonoBehaviour
    {
        [Tooltip("玩家渲染器所在的专用层名（需要在 ProjectSettings/TagManager 里存在）")]
        [SerializeField] private string characterLayerName = "PlayerCharacter";
        [Tooltip("补光；留空则在本物体或子物体里查找")]
        [SerializeField] private Light fillLight;
        [Tooltip("补光在本物体局部空间的位置")]
        [SerializeField] private Vector3 lightOffset = new Vector3(0f, 1.15f, 0f);
        [Tooltip("方向光式补光：每帧与主相机同向，保证朝向相机的面都能受光")]
        [SerializeField] private bool followCameraRotation = true;
        [Tooltip("重新把新出现的渲染器（例如换上的武器）纳入补光层的间隔，秒")]
        [SerializeField, Min(0.05f)] private float refreshInterval = 0.5f;

        private int characterLayer = -1;
        private float nextRefresh;
        private Camera cachedCamera;

        public Light FillLight => fillLight;

        private void Awake()
        {
            if (fillLight == null) fillLight = GetComponentInChildren<Light>(true);
            Apply();
        }

        private void OnEnable()
        {
            nextRefresh = 0f;
            Apply();
        }

        private void LateUpdate()
        {
            AlignToCamera();

            // 武器是运行时实例化的，隔一会儿把新出现的渲染器补进层里
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshInterval;
            Apply();
        }

        private void OnValidate()
        {
            if (Application.isPlaying) return;

            if (fillLight == null) fillLight = GetComponentInChildren<Light>(true);
            RefreshLayer();
            ApplyLightMask();
        }

        /// <summary>把玩家自身的渲染器与补光的遮罩重新同步一次。</summary>
        [ContextMenu("补光/立即刷新")]
        public void Apply()
        {
            RefreshLayer();
            ApplyLightMask();
        }

        private void RefreshLayer()
        {
            if (characterLayer < 0) characterLayer = LayerMask.NameToLayer(characterLayerName);
            if (characterLayer < 0) return;

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                if (renderer.gameObject.layer != characterLayer) renderer.gameObject.layer = characterLayer;
            }
        }

        private void ApplyLightMask()
        {
            if (fillLight == null) return;

            if (characterLayer < 0) characterLayer = LayerMask.NameToLayer(characterLayerName);

            // 层不存在时宁可不限制遮罩，也不要让补光整体失效
            fillLight.cullingMask = characterLayer >= 0 ? 1 << characterLayer : ~0;

            // 光挂在本物体上时不要动它，否则会把玩家移走
            if (fillLight.transform != transform) fillLight.transform.localPosition = lightOffset;
        }

        /// <summary>
        /// 俯视相机下若补光方向固定，角色背对光的一侧会全黑。
        /// 让光与相机同向，等于永远从观察者身后补光，可见面都有亮度。
        /// </summary>
        private void AlignToCamera()
        {
            if (!followCameraRotation || fillLight == null) return;

            if (cachedCamera == null) cachedCamera = Camera.main;
            if (cachedCamera == null) return;

            fillLight.transform.rotation = cachedCamera.transform.rotation;
        }
    }
}
