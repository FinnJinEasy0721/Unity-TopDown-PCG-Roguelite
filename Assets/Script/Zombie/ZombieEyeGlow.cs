using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸夜间眼睛反光：在头部正前方生成两颗加法发光的眼点，
    /// 亮度跟随太阳光强度（白天自动熄灭，黄昏/夜晚/阴雨自动渐显），带一点呼吸闪烁。
    /// 头部被砍掉时眼点会随骨骼一起缩没，不需要额外清理。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieEyeGlow : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform head;

        [Header("外观")]
        [SerializeField] private Color color = new Color(1f, 0.16f, 0.1f, 1f);
        [SerializeField, Min(0.005f)] private float size = 0.075f;
        [Tooltip("两颗眼点相对头部中线的左右距离（米）")]
        [SerializeField, Min(0f)] private float separation = 0.105f;
        [Tooltip("眼点相对头部原点的高度（米）")]
        [SerializeField] private float height = 0.08f;
        [Tooltip("眼点在头部前方的距离（米）")]
        [SerializeField, Min(0f)] private float forwardOffset = 0.248f;
        [Tooltip("完全黑夜时的亮度倍率")]
        [SerializeField, Min(0f)] private float maxBrightness = 1.6f;
        [Tooltip("呼吸闪烁速度")]
        [SerializeField, Min(0.01f)] private float pulseSpeed = 2.2f;

        private static Material sharedMaterial;
        private static Texture2D sharedTexture;

        private Renderer[] eyeRenderers;
        private MaterialPropertyBlock block;
        private float phase;

        private void Awake()
        {
            if (visualRoot == null) visualRoot = transform;
            if (head == null) head = FindDeep(visualRoot, "Head");
            if (head == null)
            {
                enabled = false;
                return;
            }

            Vector3 localForward = head.InverseTransformDirection(visualRoot.forward).normalized;
            Vector3 localUp = head.InverseTransformDirection(visualRoot.up).normalized;
            Vector3 localRight = head.InverseTransformDirection(visualRoot.right).normalized;
            Quaternion localRotation = Quaternion.LookRotation(localForward, localUp);

            eyeRenderers = new Renderer[2];
            for (int i = 0; i < eyeRenderers.Length; i++)
            {
                float side = i == 0 ? -1f : 1f;

                var go = new GameObject(i == 0 ? "EyeGlow_L" : "EyeGlow_R");
                go.transform.SetParent(head, false);
                go.transform.localPosition = localForward * forwardOffset
                                            + localUp * height
                                            + localRight * (separation * side);
                go.transform.localRotation = localRotation;
                go.transform.localScale = Vector3.one * size;

                go.AddComponent<MeshFilter>().sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = EnsureMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                eyeRenderers[i] = renderer;
            }

            phase = Random.Range(0f, Mathf.PI * 2f);
            Apply(0f);
        }

        private void LateUpdate()
        {
            if (eyeRenderers == null) return;

            float sunIntensity = RenderSettings.sun != null ? RenderSettings.sun.intensity : 0.5f;
            float darkness = 1f - Mathf.InverseLerp(0.3f, 0.9f, sunIntensity);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * pulseSpeed + phase);

            Apply(darkness * pulse * maxBrightness);
        }

        private void Apply(float brightness)
        {
            if (eyeRenderers == null) return;

            bool visible = brightness > 0.01f;
            Color tint = color;
            tint.a *= Mathf.Clamp01(brightness);

            block ??= new MaterialPropertyBlock();
            block.SetColor("_Color", tint);

            for (int i = 0; i < eyeRenderers.Length; i++)
            {
                if (eyeRenderers[i] == null) continue;

                eyeRenderers[i].enabled = visible;
                if (visible) eyeRenderers[i].SetPropertyBlock(block);
            }
        }

        private static Material EnsureMaterial()
        {
            if (sharedMaterial != null) return sharedMaterial;

            sharedTexture = RuntimePrimitives.CreateRadialTexture(64, 0.5f, "EyeGlow");
            sharedMaterial = RuntimePrimitives.CreateAdditiveMaterial(Color.white);
            sharedMaterial.mainTexture = sharedTexture;
            return sharedMaterial;
        }

        private static Transform FindDeep(Transform root, string boneName)
        {
            if (root.name == boneName) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), boneName);
                if (found != null) return found;
            }

            return null;
        }
    }
}
