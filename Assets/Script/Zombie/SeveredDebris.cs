using UnityEngine;

namespace TopDown.Zombie
{
    /// <summary>
    /// 断肢残块：被抛出后翻滚落地，静止一小会儿就冻结成静态物件并关掉碰撞体，
    /// 这样地上的残肢不会挡住后续子弹，也不会继续参与物理模拟。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SeveredDebris : MonoBehaviour
    {
        private const float RestSeconds = 0.3f;
        private const float MinAgeSeconds = 0.4f;

        private Rigidbody body;
        private Collider bodyCollider;
        private float restTimer;
        private float age;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            bodyCollider = GetComponent<Collider>();
        }

        private void FixedUpdate()
        {
            if (body == null || body.isKinematic) return;

            age += Time.fixedDeltaTime;

            bool resting = body.velocity.sqrMagnitude < 0.04f && body.angularVelocity.sqrMagnitude < 0.09f;
            restTimer = resting ? restTimer + Time.fixedDeltaTime : 0f;

            if (restTimer >= RestSeconds && age >= MinAgeSeconds) Settle();
        }

        private void Settle()
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;

            if (bodyCollider != null) bodyCollider.enabled = false;

            enabled = false;
        }
    }
}
