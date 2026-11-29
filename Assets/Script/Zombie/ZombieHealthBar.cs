using UnityEngine;
using TopDown.View;

namespace TopDown.Zombie
{
    /// <summary>
    /// 世界空间血条：两片面片（底 + 填充），始终朝向相机，只在受伤后显示。
    /// 与丧尸逻辑解耦，只暴露数值接口，换 UI 样式不影响行为代码。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieHealthBar : MonoBehaviour
    {
        [SerializeField] private float width = 0.6f;
        [SerializeField] private float barHeight = 0.1f;
        [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.7f);
        [SerializeField] private Color fillColor = new Color(0.85f, 0.16f, 0.16f, 1f);
        [Tooltip("满血时是否隐藏")]
        [SerializeField] private bool hideWhenFull = true;

        private Transform barRoot;
        private Transform fill;
        private Material backgroundMaterial;
        private Material fillMaterial;
        private Camera viewCamera;
        private float normalized = 1f;
        private bool visible;
        private float height = 2.1f;

        private void Awake()
        {
            viewCamera = Camera.main;
            Build();
            Apply();
        }

        /// <summary>血条高度（米，相对丧尸根节点）。早于 Awake 调用也会被记住。</summary>
        public void SetHeight(float value)
        {
            height = value;
            if (barRoot != null) barRoot.localPosition = new Vector3(0f, height, 0f);
        }

        /// <summary>设置血量比例（0..1）。</summary>
        public void SetHealth(float value)
        {
            normalized = Mathf.Clamp01(value);
            Apply();
        }

        public void SetVisible(bool value)
        {
            visible = value;
            Apply();
        }

        private void LateUpdate()
        {
            if (barRoot == null || !visible) return;

            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera == null) return;

            barRoot.rotation = Quaternion.LookRotation(barRoot.position - viewCamera.transform.position, Vector3.up);
        }

        private void Apply()
        {
            if (barRoot == null) return;

            bool shouldShow = visible && (!hideWhenFull || normalized < 0.999f);
            barRoot.gameObject.SetActive(shouldShow);
            if (!shouldShow) return;

            float clamped = Mathf.Max(0.0001f, normalized);
            float w = width * clamped;
            fill.localScale = new Vector3(w, barHeight * 0.72f, 1f);
            fill.localPosition = new Vector3(-(width - w) * 0.5f, 0f, -0.004f);
        }

        private void Build()
        {
            if (barRoot != null) return;

            var rootObject = new GameObject("HealthBar");
            rootObject.transform.SetParent(transform, false);
            barRoot = rootObject.transform;
            barRoot.localPosition = new Vector3(0f, height, 0f);

            GameObject background = RuntimePrimitives.CreateQuad(barRoot, "Background", backgroundColor, out backgroundMaterial);
            background.transform.localScale = new Vector3(width, barHeight, 1f);

            GameObject fillObject = RuntimePrimitives.CreateQuad(barRoot, "Fill", fillColor, out fillMaterial);
            fill = fillObject.transform;
            fill.localScale = new Vector3(width, barHeight * 0.72f, 1f);
            fill.localPosition = new Vector3(0f, 0f, -0.004f);

            barRoot.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (backgroundMaterial != null) Destroy(backgroundMaterial);
            if (fillMaterial != null) Destroy(fillMaterial);
        }
    }
}
