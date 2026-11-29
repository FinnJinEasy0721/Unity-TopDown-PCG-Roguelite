using UnityEngine;

namespace TopDown.Config
{
    /// <summary>
    /// 角色移动与体力的可调参数。作为资产存在，便于按角色/关卡替换而不改代码。
    /// </summary>
    [CreateAssetMenu(fileName = "MovementConfig", menuName = "TopDown/Movement Config")]
    public sealed class MovementConfig : ScriptableObject
    {
        [Header("移动速度 (m/s)")]
        [SerializeField, Min(0f)] private float walkSpeed = 3f;
        [SerializeField, Min(0f)] private float runSpeed = 5f;

        [Header("速度变化 (m/s²)")]
        [SerializeField, Min(0f)] private float acceleration = 45f;
        [SerializeField, Min(0f)] private float deceleration = 60f;

        [Header("体力")]
        [SerializeField, Min(1f)] private float maxStamina = 100f;
        [SerializeField, Min(0f)] private float sprintDrainPerSecond = 20f;
        [SerializeField, Min(0f)] private float staminaRegenPerSecond = 12f;
        [Tooltip("体力耗尽后，恢复到该值才允许再次奔跑")]
        [SerializeField, Min(0f)] private float exhaustedRecoverThreshold = 25f;

        public float WalkSpeed => walkSpeed;
        public float RunSpeed => runSpeed;
        public float Acceleration => acceleration;
        public float Deceleration => deceleration;
        public float MaxStamina => maxStamina;
        public float SprintDrainPerSecond => sprintDrainPerSecond;
        public float StaminaRegenPerSecond => staminaRegenPerSecond;
        public float ExhaustedRecoverThreshold => exhaustedRecoverThreshold;

        private void OnValidate()
        {
            walkSpeed = Mathf.Max(0f, walkSpeed);
            runSpeed = Mathf.Max(walkSpeed, runSpeed);
            maxStamina = Mathf.Max(1f, maxStamina);
            exhaustedRecoverThreshold = Mathf.Clamp(exhaustedRecoverThreshold, 0f, maxStamina);
        }
    }
}
