using UnityEngine;
using TopDown.View;

namespace TopDown.Weapon
{
    /// <summary>
    /// 弹道武器的执行/表现层：订阅 <see cref="PlayerWeaponFire.ProjectileRequested"/> 生成弹头，
    /// 并在爆炸时播放火球、点光、镜头震动与音效。射击逻辑本身不知道弹头是怎么被造出来的。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponProjectileLauncher : MonoBehaviour
    {
        [SerializeField] private PlayerWeaponFire fire;
        [Tooltip("弹头碰撞检测层，默认全开（会自动忽略自己）")]
        [SerializeField] private LayerMask hitMask = ~0;

        [Header("爆炸表现")]
        [SerializeField] private Color explosionColor = new Color(1f, 0.55f, 0.2f, 0.9f);
        [Tooltip("最近处的镜头抖动强度")]
        [SerializeField, Min(0f)] private float shakeStrength = 0.45f;
        [Tooltip("超过这个距离的爆炸不再抖动镜头（米）")]
        [SerializeField, Min(0.1f)] private float shakeRange = 22f;
        [SerializeField] private CameraShakeView cameraShake;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField, Range(0f, 1f)] private float explosionVolume = 0.9f;

        private void Awake()
        {
            if (fire == null) fire = GetComponent<PlayerWeaponFire>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            if (cameraShake == null) cameraShake = FindObjectOfType<CameraShakeView>();

            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void OnEnable()
        {
            if (fire != null) fire.ProjectileRequested += HandleProjectileRequested;
        }

        private void OnDisable()
        {
            if (fire != null) fire.ProjectileRequested -= HandleProjectileRequested;
        }

        private void HandleProjectileRequested(ProjectileRequest request)
        {
            if (request.Weapon == null) return;

            var projectileObject = new GameObject($"Projectile_{request.Weapon.DisplayName}");
            var projectile = projectileObject.AddComponent<WeaponProjectile>();
            projectile.Exploded += HandleExploded;
            projectile.Launch(in request, hitMask);
        }

        private void HandleExploded(Vector3 center, float radius)
        {
            WeaponExplosionVfx.Spawn(center, radius, explosionColor);

            Camera camera = Camera.main;
            if (cameraShake != null && camera != null)
            {
                float distance = Vector3.Distance(camera.transform.position, center);
                float falloff = Mathf.Clamp01(1f - distance / shakeRange);
                cameraShake.Shake(shakeStrength * falloff);
            }

            if (audioSource != null && explosionClip != null)
            {
                audioSource.pitch = Random.Range(0.92f, 1.05f);
                audioSource.PlayOneShot(explosionClip, explosionVolume);
            }
        }
    }
}
