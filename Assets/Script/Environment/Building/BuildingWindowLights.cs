using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 窗户亮灯：不克隆材质，用 MaterialPropertyBlock 覆盖 Openings 材质的自发光强度，
    /// 所以同一栋楼里「哪几扇窗亮」由顶点色 alpha 决定，这里只管总开关。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildingWindowLights : MonoBehaviour
    {
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");

        [SerializeField] private bool lightsOn;
        [SerializeField, Min(0f)] private float emissionStrength = 1.15f;

        private MeshRenderer target;
        private MaterialPropertyBlock block;

        public bool LightsOn => lightsOn;
        public float EmissionStrength => emissionStrength;

        public void Configure(MeshRenderer renderer)
        {
            target = renderer;
            Apply();
        }

        public void SetLightsOn(bool on)
        {
            lightsOn = on;
            Apply();
        }

        public void SetEmissionStrength(float value)
        {
            emissionStrength = Mathf.Max(0f, value);
            Apply();
        }

        public void Apply()
        {
            if (target == null) return;
            if (block == null) block = new MaterialPropertyBlock();

            target.GetPropertyBlock(block);
            block.SetFloat(EmissionStrengthId, lightsOn ? emissionStrength : 0f);
            target.SetPropertyBlock(block);
        }

        private void OnEnable()
        {
            Apply();
        }
    }
}
