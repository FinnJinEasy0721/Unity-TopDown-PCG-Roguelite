using System.Collections;
using TopDown.UI.Airdrop;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Interaction
{
    /// <summary>
    /// 空投箱：从高空坠落到红烟附近，落地后才允许长按 F 领取。
    /// 领取时弹出三选一奖励面板；选完保留一个空箱（与普通补给箱一致）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirdropCrate : SupplyCrateBase
    {
        [Header("坠落")]
        [Tooltip("落地时的镜头抖动强度")]
        [SerializeField, Min(0f)] private float landingShake = 0.22f;
        [Tooltip("超出这个距离的相机不做落地抖动（俯视相机离地约 10m，用水平距离判断）")]
        [SerializeField, Min(0f)] private float shakeMaxDistance = 45f;
        [Tooltip("落地扬尘的整体尺寸倍率")]
        [SerializeField, Min(0.1f)] private float dustScale = 1f;
        [Tooltip("落地闷响；留空则使用运行时合成的闷响")]
        [SerializeField] private AudioClip impactClip;

        private Collider[] colliders;
        private AudioSource audioSource;
        private GameObject dropShadow;
        private Material dropShadowMaterial;
        private Texture2D dropShadowTexture;
        private bool landed = true;
        private bool dropping;
        private Vector3 dropStart;
        private Vector3 landingPoint;
        private float dropDuration = 1f;
        private float dropElapsed;

        private static AudioClip proceduralThud;

        /// <summary>已经落地（落地前不可交互、也没有碰撞体）。</summary>
        public bool IsLanded => landed;

        /// <summary>坠落进度 0..1（未在下落时为 1）。</summary>
        public float DropProgress => dropping ? Mathf.Clamp01(dropElapsed / Mathf.Max(0.01f, dropDuration)) : 1f;

        protected override bool CanInteract => landed && !Consumed;

        protected override string LabelText
        {
            get
            {
                if (dropping) return "空投补给\n降落中";
                if (Consumed) return "空投补给\n已取走";
                return Focused ? "空投补给\n长按 F 领取" : "空投补给";
            }
        }

        protected override void Awake()
        {
            base.Awake();

            colliders = GetComponentsInChildren<Collider>(true);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.minDistance = 4f;
            audioSource.maxDistance = 60f;
            audioSource.volume = 0.85f;
            audioSource.dopplerLevel = 0f;
        }

        protected override void Update()
        {
            base.Update();

            if (!dropping) return;

            dropElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(dropElapsed / Mathf.Max(0.01f, dropDuration));

            // 越落越快，比匀速更像自由落体
            float eased = t * t;
            transform.position = Vector3.Lerp(dropStart, landingPoint, eased);
            UpdateDropShadow(t);

            if (t >= 1f) Land();
        }

        /// <summary>由 <see cref="TopDown.Gameplay.AirstrikeController"/> 调用，开始从天而降。</summary>
        public void BeginDrop(Vector3 landing, float height, float seconds)
        {
            landingPoint = landing;
            dropStart = landing + Vector3.up * Mathf.Max(1f, height);
            dropDuration = Mathf.Max(0.5f, seconds);
            dropElapsed = 0f;
            dropping = true;
            landed = false;

            transform.position = dropStart;
            SetCollidersEnabled(false);
            CreateDropShadow();
            RefreshLabel();
        }

        protected override void HandleComplete(GameObject player)
        {
            AirdropRewardModal modal = player != null
                ? player.GetComponentInChildren<AirdropRewardModal>(true)
                : null;

            if (modal == null) modal = FindObjectOfType<AirdropRewardModal>();
            if (modal == null)
            {
                Debug.LogError($"[{nameof(AirdropCrate)}] 找不到 {nameof(AirdropRewardModal)}，空投奖励无法发放。", this);
                return;
            }

            modal.Show(claimed =>
            {
                if (!claimed) return;
                Deplete();
                RefreshLabel();
            });
        }

        private void Land()
        {
            dropping = false;
            landed = true;
            dropElapsed = dropDuration;
            transform.position = landingPoint;

            SetCollidersEnabled(true);
            RefreshLabel();

            DestroyDropShadow();
            SpawnDust();
            PlayImpact();
            ShakeCamera();
        }

        private void SetCollidersEnabled(bool value)
        {
            if (colliders == null) return;

            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null) continue;
                colliders[i].enabled = value;
            }
        }

        // ───────────────────────── 下落阴影 ─────────────────────────

        /// <summary>
        /// 空投在 30m 高时完全在俯视相机画面之上，光看箱子会以为「没有东西掉下来」。
        /// 落点处放一块随高度放大的软边阴影，给玩家一个明确的坠落提示。
        /// </summary>
        private void CreateDropShadow()
        {
            DestroyDropShadow();

            dropShadowTexture = RuntimePrimitives.CreateRadialTexture(64, 0.55f, "AirdropDropShadow");
            dropShadow = RuntimePrimitives.CreateQuad(null, "AirdropDropShadow", new Color(0f, 0f, 0f, 0.16f),
                out dropShadowMaterial);

            dropShadowMaterial.mainTexture = dropShadowTexture;
            dropShadowMaterial.color = new Color(0f, 0f, 0f, 0.16f);
            dropShadow.transform.position = landingPoint + Vector3.up * 0.03f;
            dropShadow.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            dropShadow.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
        }

        private void UpdateDropShadow(float t)
        {
            if (dropShadow == null || dropShadowMaterial == null) return;

            float scale = Mathf.Lerp(0.45f, 1.35f, t);
            dropShadow.transform.localScale = new Vector3(scale, scale, 1f);
            dropShadowMaterial.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.10f, 0.42f, t));
        }

        private void DestroyDropShadow()
        {
            if (dropShadow != null) Destroy(dropShadow);
            if (dropShadowMaterial != null) Destroy(dropShadowMaterial);
            if (dropShadowTexture != null) Destroy(dropShadowTexture);

            dropShadow = null;
            dropShadowMaterial = null;
            dropShadowTexture = null;
        }

        // ───────────────────────── 落地表现 ─────────────────────────

        private void SpawnDust()
        {
            var go = new GameObject("AirdropDust");
            go.transform.position = landingPoint + Vector3.up * 0.08f;

            var texture = RuntimePrimitives.CreateRadialTexture(64, 0.2f, "AirdropDustPuff");
            var material = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            material.mainTexture = texture;
            material.hideFlags = HideFlags.DontSave;

            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.duration = 0.4f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.95f);
            main.startColor = new Color(0.46f, 0.42f, 0.36f, 0.55f);
            main.gravityModifier = 0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;

            var emission = system.emission;
            emission.enabled = false;

            var shape = system.shape;
            shape.enabled = false;

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));

            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(0.52f, 0.47f, 0.40f), 0f), new GradientColorKey(new Color(0.30f, 0.28f, 0.25f), 1f) },
                new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var emit = new ParticleSystem.EmitParams
            {
                position = Vector3.zero,
                velocity = Vector3.zero,
            };

            system.Play(true);

            for (int i = 0; i < 34; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(1.8f, 3.6f) * dustScale;
                emit.position = new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(0f, 0.2f), Random.Range(-0.25f, 0.25f));
                emit.velocity = new Vector3(Mathf.Cos(angle) * speed, Random.Range(0.5f, 1.3f), Mathf.Sin(angle) * speed);
                emit.startSize = Random.Range(0.45f, 0.95f) * dustScale;
                emit.startLifetime = Random.Range(0.55f, 1.1f);
                emit.startColor = new Color(0.46f, 0.42f, 0.36f, Random.Range(0.4f, 0.6f));
                system.Emit(emit, 1);
            }

            StartCoroutine(ReleaseDust(go, material, texture));
        }

        private static IEnumerator ReleaseDust(GameObject go, Material material, Texture2D texture)
        {
            yield return new WaitForSeconds(2.2f);

            if (go != null) Destroy(go);
            if (material != null) Destroy(material);
            if (texture != null) Destroy(texture);
        }

        private void PlayImpact()
        {
            if (audioSource == null) return;

            AudioClip clip = impactClip != null ? impactClip : GetProceduralThud();
            if (clip != null) audioSource.PlayOneShot(clip);
        }

        private void ShakeCamera()
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            Vector3 delta = camera.transform.position - landingPoint;
            delta.y = 0f;
            if (delta.magnitude > shakeMaxDistance) return;

            CameraShakeView shake = camera.GetComponent<CameraShakeView>();
            if (shake == null) shake = FindObjectOfType<CameraShakeView>();
            if (shake != null) shake.Shake(landingShake);
        }

        /// <summary>没有现成音效时合成一个 0.55 秒的低频闷响，避免空投落地完全无声。</summary>
        private static AudioClip GetProceduralThud()
        {
            if (proceduralThud != null) return proceduralThud;

            const int sampleRate = 44100;
            const float duration = 0.55f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            var samples = new float[count];

            var random = new System.Random(20261122);
            float lowPass = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Exp(-t * 7.5f);
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                lowPass = Mathf.Lerp(lowPass, noise, 0.06f);

                float thump = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.72f;
                float rattle = lowPass * 0.55f;
                samples[i] = (thump + rattle) * envelope * 0.85f;
            }

            proceduralThud = AudioClip.Create("AirdropThud", count, 1, sampleRate, false);
            proceduralThud.SetData(samples, 0);
            return proceduralThud;
        }
    }
}
