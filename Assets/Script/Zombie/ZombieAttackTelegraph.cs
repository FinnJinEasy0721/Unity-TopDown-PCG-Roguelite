using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸攻击预警：抬手阶段双手亮起橙红色光芒（加法面片 + 一盏跟随点光），
    /// 让玩家在掉血前有肉眼可辨的反应窗口。死亡或没有攻击时自动熄灭。
    /// </summary>
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed class ZombieAttackTelegraph : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private ZombieProceduralAnimator animator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightHand;

        [Header("外观")]
        [SerializeField] private Color color = new Color(1f, 0.3f, 0.06f, 1f);
        [SerializeField, Min(0.01f)] private float size = 0.28f;
        [SerializeField, Range(0f, 1f)] private float maxAlpha = 0.9f;
        [SerializeField] private bool createLight = true;
        [SerializeField, Min(0f)] private float lightIntensity = 1.2f;
        [SerializeField, Min(0.1f)] private float lightRange = 2f;

        private static Material sharedMaterial;
        private static Texture2D sharedTexture;

        private Renderer[] glows;
        private Light glowLight;
        private MaterialPropertyBlock block;
        private float alpha;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<ZombieProceduralAnimator>();
            if (visualRoot == null) visualRoot = transform;
            if (leftHand == null) leftHand = FindDeep(visualRoot, "LeftHand");
            if (rightHand == null) rightHand = FindDeep(visualRoot, "RightHand");

            glows = new Renderer[2];
            glows[0] = CreateGlow("Telegraph_L", leftHand);
            glows[1] = CreateGlow("Telegraph_R", rightHand);

            if (createLight && glowLight == null)
            {
                var lightObject = new GameObject("TelegraphLight");
                lightObject.transform.SetParent(rightHand != null ? rightHand : transform, false);

                glowLight = lightObject.AddComponent<Light>();
                glowLight.type = LightType.Point;
                glowLight.color = color;
                glowLight.range = lightRange;
                glowLight.intensity = 0f;
                glowLight.shadows = LightShadows.None;
            }

            Apply(0f);
        }

        private Renderer CreateGlow(string glowName, Transform parent)
        {
            if (parent == null) return null;

            var go = new GameObject(glowName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * size;

            go.AddComponent<MeshFilter>().sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = EnsureMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return renderer;
        }

        private void LateUpdate()
        {
            if (animator == null) return;

            float progress = animator.AttackProgress;
            bool active = !animator.IsDead && progress > 0.01f;
            float target = active ? Mathf.Clamp01(progress * 1.25f) : 0f;

            alpha = Mathf.MoveTowards(alpha, target, Time.deltaTime * 9f);
            Apply(alpha);

            bool visible = alpha > 0.01f;

            // 面片始终朝向相机，保证俯视角度下也看得到
            Camera camera = Camera.main;
            if (visible && camera != null)
            {
                Quaternion rotation = camera.transform.rotation;
                for (int i = 0; i < glows.Length; i++)
                {
                    if (glows[i] != null) glows[i].transform.rotation = rotation;
                }
            }

            if (glowLight != null)
            {
                glowLight.enabled = visible;
                glowLight.intensity = alpha * lightIntensity;
            }
        }

        private void Apply(float value)
        {
            if (glows == null) return;

            bool visible = value > 0.01f;
            Color tint = color;
            tint.a *= value * maxAlpha;

            block ??= new MaterialPropertyBlock();
            block.SetColor("_Color", tint);

            for (int i = 0; i < glows.Length; i++)
            {
                if (glows[i] == null) continue;

                glows[i].enabled = visible;
                if (visible) glows[i].SetPropertyBlock(block);
            }
        }

        private static Material EnsureMaterial()
        {
            if (sharedMaterial != null) return sharedMaterial;

            sharedTexture = RuntimePrimitives.CreateRadialTexture(64, 0.15f, "HandTelegraph");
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
