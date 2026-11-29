using System;
using System.Collections;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.View;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Player
{
    /// <summary>
    /// 玩家死亡演出（失败模式专用）：布娃娃倒地 → 手持武器脱手落地 → 镜头抬高拉远 → 交回结算页。
    ///
    /// 倒地由 <see cref="PlayerRagdoll"/> 在死亡瞬间把骨架交给 PhysX（缺骨时回退到
    /// <see cref="ProceduralLimbAnimator"/> 的关键帧倒地）；武器由
    /// <see cref="PlayerWeaponView.DetachWeapon"/> 摘下后在这里补物理，镜头借
    /// <see cref="TopDownCameraFollow.PoseOverrideActive"/> 接管，结算页仍然由
    /// <see cref="TopDown.Gameplay.GameModeDirector"/> 在回调里打开。
    ///
    /// 自由模式（4 秒自动重生）不触发这里，保持原有表现。
    /// </summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class PlayerDeathSequence : MonoBehaviour
    {
        [Header("引用（留空自动查找）")]
        [SerializeField] private PlayerHealth health;
        [SerializeField] private ProceduralLimbAnimator limbAnimator;
        [SerializeField] private PlayerFacingView facingView;
        [SerializeField] private PlayerWeaponView weaponView;
        [SerializeField] private PlayerRagdoll ragdoll;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private OcclusionIndicator occlusionIndicator;
        [SerializeField] private Rigidbody body;

        [Header("节奏")]
        [Tooltip("倒地多久后开始拉镜头（秒），布娃娃此时还在继续沉降")]
        [SerializeField, Min(0.1f)] private float fallSeconds = 0.9f;
        [Tooltip("镜头拉远时长（秒）")]
        [SerializeField, Min(0.1f)] private float cameraSeconds = 1.2f;

        [Header("镜头终点")]
        [Tooltip("镜头到焦点的距离（米）")]
        [SerializeField, Min(1f)] private float cameraDistance = 26f;
        [Tooltip("终点俯角（度），越大越接近俯视")]
        [SerializeField, Range(20f, 89f)] private float cameraPitchDegrees = 65f;
        [Tooltip("终点在焦点平面上的可见半高（米），决定画面能看到多大范围")]
        [SerializeField, Min(1f)] private float cameraViewHalfHeight = 18f;
        [Tooltip("焦点离地面的高度（米），尸体躺在地上时用较小的值")]
        [SerializeField, Min(0f)] private float cameraFocusHeight = 0.5f;

        [Header("武器掉落")]
        [Tooltip("倒地开始后多久脱手（秒）")]
        [SerializeField, Min(0f)] private float dropDelaySeconds = 0.22f;
        [SerializeField, Min(0f)] private float dropUpwardSpeed = 1.15f;
        [SerializeField, Min(0f)] private float dropForwardSpeed = 0.85f;
        [SerializeField, Min(0f)] private float dropSideSpeed = 0.45f;
        [Tooltip("脱手时的随机自转速度（度/秒）")]
        [SerializeField, Min(0f)] private float dropSpinDegreesPerSecond = 260f;
        [SerializeField, Min(0.1f)] private float dropMass = 1.2f;
        [Tooltip("掉落物保留多久后自动清理（秒），避免长期留在场景里")]
        [SerializeField, Min(0f)] private float dropLifetimeSeconds = 60f;

        [Header("音效")]
        [SerializeField] private AudioClip fallClip;
        [SerializeField] private AudioClip weaponDropClip;
        [SerializeField, Range(0f, 1f)] private float fallVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float weaponVolume = 0.7f;

        private HudRoot hud;
        private CrosshairHud crosshair;
        private ScopeVignetteHud scopeVignette;
        private PauseRoot pauseRoot;
        private TopDownCameraFollow cameraFollow;
        private AudioSource audioSource;

        private bool playing;

        /// <summary>死亡演出是否正在播放。</summary>
        public bool IsPlaying => playing;

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (limbAnimator == null) limbAnimator = GetComponentInChildren<ProceduralLimbAnimator>();
            if (facingView == null) facingView = GetComponentInChildren<PlayerFacingView>();
            if (weaponView == null) weaponView = GetComponentInChildren<PlayerWeaponView>();
            if (ragdoll == null) ragdoll = GetComponent<PlayerRagdoll>();
            if (motor == null) motor = GetComponent<PlayerMotor>();
            if (occlusionIndicator == null) occlusionIndicator = GetComponentInChildren<OcclusionIndicator>(true);
            if (body == null) body = GetComponent<Rigidbody>();
        }

        /// <summary>
        /// 播放整套死亡演出，结束后调用 <paramref name="onFinished"/>（结算页）。
        /// 已经在播放时返回 false，调用方应立刻走兜底流程。
        /// </summary>
        public bool Play(Action onFinished = null)
        {
            if (playing) return false;

            playing = true;
            StartCoroutine(Run(onFinished));
            return true;
        }

        private IEnumerator Run(Action onFinished)
        {
            ResolveSceneReferences();

            // 尸体不再受物理推动：先停掉移动逻辑，否则它每步都会写刚体速度
            if (motor != null) motor.enabled = false;
            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            // 倒地一开始就收掉局内 HUD 与准星，画面只留角色与场景
            if (hud != null) hud.SetVisible(false);
            if (crosshair != null) crosshair.enabled = false;
            if (scopeVignette != null) scopeVignette.enabled = false;
            if (pauseRoot != null) pauseRoot.SetSuppressed(true);
            // 头顶遮挡箭头是按站立高度画的，尸体躺下后会悬在半空
            if (occlusionIndicator != null) occlusionIndicator.enabled = false;

            // 先摘枪（需要武器表现层还在），再让武器/朝向表现退出，最后把骨架交给布娃娃
            GameObject droppedWeapon = weaponView != null ? weaponView.DetachWeapon() : null;
            if (weaponView != null) weaponView.enabled = false;
            if (facingView != null) facingView.enabled = false;

            Vector3 knockDirection = health != null ? health.LastDamage.Direction : transform.forward;
            bool ragdollStarted = ragdoll != null && ragdoll.Begin(knockDirection, GetComponent<Collider>());

            bool impactHeard = false;
            void OnRagdollImpact(float speed)
            {
                if (impactHeard) return;
                impactHeard = true;
                PlayClip(fallClip, fallVolume, Mathf.Clamp(1.08f - speed * 0.04f, 0.88f, 1.1f));
            }

            if (ragdollStarted)
            {
                // 布娃娃接管骨架，程序化步态必须完全停掉，否则两者会互相覆盖骨骼
                if (limbAnimator != null) limbAnimator.enabled = false;
                ragdoll.Impact += OnRagdollImpact;
            }
            else if (limbAnimator != null)
            {
                limbAnimator.BeginDeath();
                limbAnimator.SetDeathProgress(0f);
            }

            bool dropped = false;
            float elapsed = 0f;
            while (elapsed < fallSeconds)
            {
                elapsed += Time.deltaTime;

                if (!ragdollStarted && limbAnimator != null)
                {
                    limbAnimator.SetDeathProgress(elapsed / fallSeconds);
                }

                if (!dropped && elapsed >= dropDelaySeconds)
                {
                    dropped = true;
                    DropWeapon(droppedWeapon);
                }

                yield return null;
            }

            if (!dropped) DropWeapon(droppedWeapon);

            if (ragdollStarted)
            {
                ragdoll.Impact -= OnRagdollImpact;
                // 物理上还没砸到地面（例如软着陆）时补一次闷响，避免没有声音
                if (!impactHeard) PlayClip(fallClip, fallVolume, 1f);
            }
            else
            {
                if (limbAnimator != null) limbAnimator.SetDeathProgress(1f);
                PlayClip(fallClip, fallVolume, 1f);
            }

            yield return PullCameraToSky();

            playing = false;
            onFinished?.Invoke();
        }

        private void ResolveSceneReferences()
        {
            if (hud == null) hud = FindObjectOfType<HudRoot>(true);
            if (crosshair == null) crosshair = GetComponentInChildren<CrosshairHud>(true);
            if (crosshair == null) crosshair = FindObjectOfType<CrosshairHud>(true);
            if (scopeVignette == null) scopeVignette = GetComponentInChildren<ScopeVignetteHud>(true);
            if (scopeVignette == null) scopeVignette = FindObjectOfType<ScopeVignetteHud>(true);
            if (pauseRoot == null) pauseRoot = FindObjectOfType<PauseRoot>(true);
            if (cameraFollow == null) cameraFollow = FindObjectOfType<TopDownCameraFollow>();

            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
                audioSource.ignoreListenerPause = true;
            }
        }

        // ───────────────────────── 武器掉落 ─────────────────────────

        private void DropWeapon(GameObject weapon)
        {
            if (weapon == null) return;

            weapon.transform.SetParent(null, true);

            Collider weaponCollider = weapon.GetComponent<Collider>();
            if (weaponCollider == null) weaponCollider = BuildBoundsCollider(weapon);

            Rigidbody weaponBody = weapon.GetComponent<Rigidbody>();
            if (weaponBody == null) weaponBody = weapon.AddComponent<Rigidbody>();
            weaponBody.mass = dropMass;
            weaponBody.drag = 0.05f;
            weaponBody.angularDrag = 0.5f;
            weaponBody.interpolation = RigidbodyInterpolation.Interpolate;
            weaponBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // 不与玩家自己的胶囊互相推挤：枪是从手心脱出的，否则会立刻被弹开
            if (weaponCollider != null)
            {
                Collider[] selfColliders = GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < selfColliders.Length; i++)
                {
                    if (selfColliders[i] != null) Physics.IgnoreCollision(weaponCollider, selfColliders[i], true);
                }
            }

            Vector3 velocity = transform.forward * dropForwardSpeed
                               + Vector3.up * dropUpwardSpeed
                               + transform.right * (dropSideSpeed * 0.6f);
            weaponBody.velocity = velocity;
            weaponBody.angularVelocity = new Vector3(
                UnityEngine.Random.Range(-0.6f, 0.6f),
                UnityEngine.Random.Range(0.6f, 1f),
                UnityEngine.Random.Range(-1f, 1f)) * dropSpinDegreesPerSecond * Mathf.Deg2Rad;

            PlayClip(weaponDropClip, weaponVolume, UnityEngine.Random.Range(0.95f, 1.05f));

            if (dropLifetimeSeconds > 0f) Destroy(weapon, dropLifetimeSeconds);
        }

        /// <summary>按渲染包围盒给掉落物补一个贴合碰撞体（模型本身没有 Collider）。</summary>
        private static BoxCollider BuildBoundsCollider(GameObject target)
        {
            Transform root = target.transform;
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            bool hasBounds = false;
            Bounds localBounds = default;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Bounds worldBounds = renderer.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = new Vector3(
                        (corner & 1) == 0 ? worldBounds.min.x : worldBounds.max.x,
                        (corner & 2) == 0 ? worldBounds.min.y : worldBounds.max.y,
                        (corner & 4) == 0 ? worldBounds.min.z : worldBounds.max.z);
                    Vector3 localPoint = root.InverseTransformPoint(point);

                    if (!hasBounds)
                    {
                        localBounds = new Bounds(localPoint, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(localPoint);
                    }
                }
            }

            BoxCollider box = target.AddComponent<BoxCollider>();
            if (hasBounds)
            {
                box.center = localBounds.center;
                box.size = localBounds.size;
            }
            return box;
        }

        // ───────────────────────── 镜头 ─────────────────────────

        private IEnumerator PullCameraToSky()
        {
            if (cameraFollow == null) cameraFollow = FindObjectOfType<TopDownCameraFollow>();

            Camera camera = cameraFollow != null ? cameraFollow.GetComponent<Camera>() : Camera.main;
            if (camera == null) yield break;

            if (cameraFollow != null)
            {
                cameraFollow.Aiming = false;
                cameraFollow.ClearAimProfile();
                cameraFollow.PoseOverrideActive = true;
            }

            Vector3 startPosition = camera.transform.position;
            Quaternion startRotation = camera.transform.rotation;
            float startFieldOfView = camera.fieldOfView;

            float yaw = cameraFollow != null ? cameraFollow.YawDegrees : 0f;
            float pitch = cameraPitchDegrees * Mathf.Deg2Rad;
            float distance = Mathf.Max(1f, cameraDistance);
            Vector3 endOffset = Quaternion.Euler(0f, yaw, 0f) * new Vector3(
                0f,
                Mathf.Sin(pitch) * distance,
                -Mathf.Cos(pitch) * distance);

            Vector3 focus = transform.position + Vector3.up * cameraFocusHeight;
            Vector3 endPosition = focus + endOffset;
            Quaternion endRotation = Quaternion.LookRotation(-endOffset.normalized, Vector3.up);
            float endFieldOfView = TopDownCameraFollow.HalfHeightToFieldOfView(cameraViewHalfHeight, distance);

            float elapsed = 0f;
            while (elapsed < cameraSeconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / cameraSeconds));

                camera.transform.position = Vector3.LerpUnclamped(startPosition, endPosition, t);
                camera.transform.rotation = Quaternion.SlerpUnclamped(startRotation, endRotation, t);
                camera.fieldOfView = Mathf.LerpUnclamped(startFieldOfView, endFieldOfView, t);
                yield return null;
            }

            camera.transform.position = endPosition;
            camera.transform.rotation = endRotation;
            camera.fieldOfView = endFieldOfView;
        }

        private void PlayClip(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || audioSource == null) return;

            audioSource.pitch = pitch;
            audioSource.PlayOneShot(clip, volume);
        }
    }
}
