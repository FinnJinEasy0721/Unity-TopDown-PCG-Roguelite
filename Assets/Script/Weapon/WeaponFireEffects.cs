using UnityEngine;
using UnityEngine.Rendering;
using TopDown.Core;
using TopDown.View;

namespace TopDown.Weapon
{
    /// <summary>
    /// 射击表现层：只订阅 <see cref="PlayerWeaponFire.ShotFired"/>，负责枪口闪光、曳光、命中火花/弹孔、
    /// 音效与镜头抖动。它不参与命中判定，也不回写任何战斗状态，删掉它射击逻辑照常工作。
    /// 所有特效都是运行时用内置 Quad / LineRenderer 拼的，不依赖外部美术资源。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponFireEffects : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("射击逻辑；留空则在本物体上查找")]
        [SerializeField] private PlayerWeaponFire fire;
        [Tooltip("镜头抖动；留空则运行时查找场景中的抖动组件")]
        [SerializeField] private TopDown.View.CameraShakeView cameraShake;
        [Tooltip("播放开火音效的音源；留空则在本物体上查找或新建")]
        [SerializeField] private AudioSource audioSource;

        [Header("音效")]
        [SerializeField] private AudioClip rifleShot;
        [SerializeField] private AudioClip pistolShot;
        [SerializeField] private AudioClip heavyShot;
        [SerializeField] private AudioClip shotgunShot;
        [SerializeField] private AudioClip impactHard;
        [SerializeField] private AudioClip impactFlesh;
        [SerializeField, Range(0f, 1f)] private float shotVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float impactVolume = 0.45f;
        [SerializeField, Range(0.5f, 1.5f)] private float pitchJitter = 0.05f;

        [Header("曳光")]
        [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.42f, 0.9f);
        [SerializeField, Min(0.01f)] private float tracerSeconds = 0.05f;
        [SerializeField, Min(0.001f)] private float tracerWidth = 0.032f;
        [SerializeField, Min(1)] private int tracerPoolSize = 16;

        [Header("枪口闪光")]
        [SerializeField] private Color flashColor = new Color(1f, 0.9f, 0.6f, 1f);
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.045f;
        [SerializeField, Min(0.01f)] private float flashSize = 0.3f;
        [Tooltip("枪口光的强度，0 表示不用光")]
        [SerializeField, Min(0f)] private float flashLightIntensity = 2.4f;
        [Tooltip("枪口光的照射距离（米），只照亮枪口前方一小片")]
        [SerializeField, Min(0.1f)] private float flashLightRange = 3f;
        [Tooltip("枪口光锥角（度），越小越像一束向前的火光")]
        [SerializeField, Range(10f, 179f)] private float flashLightAngle = 60f;
        [Tooltip("枪口光相对射击方向的下俯角（度），让火光能落到前方地面")]
        [SerializeField, Range(0f, 60f)] private float flashLightPitch = 22f;

        [Header("击杀顿帧")]
        [Tooltip("击杀瞬间压低时间流速的时间（真实秒），0 表示关闭")]
        [SerializeField, Min(0f)] private float killStopSeconds = 0.055f;
        [Tooltip("击杀瞬间的时间缩放，越小越顿")]
        [SerializeField, Range(0.01f, 1f)] private float killStopScale = 0.12f;

        [Header("枪口烟")]
        [SerializeField] private Color smokeColor = new Color(0.74f, 0.74f, 0.74f, 0.3f);
        [Tooltip("每发基础烟团数量")]
        [SerializeField, Min(0f)] private float smokePerShot = 3f;
        [SerializeField, Min(0.01f)] private float smokeSizeMin = 0.09f;
        [SerializeField, Min(0.01f)] private float smokeSizeMax = 0.19f;
        [SerializeField, Min(0.01f)] private float smokeLifeMin = 0.8f;
        [SerializeField, Min(0.01f)] private float smokeLifeMax = 1.4f;
        [Tooltip("烟团的漂移速度（米/秒）")]
        [SerializeField, Min(0f)] private float smokeSpeed = 0.9f;
        [Tooltip("每发累积的热度，连射时烟更大")]
        [SerializeField, Range(0f, 1f)] private float smokeHeatPerShot = 0.18f;
        [SerializeField, Min(0.01f)] private float smokeHeatDecay = 1.4f;

        [Header("命中")]
        [SerializeField] private Color impactColor = new Color(1f, 0.62f, 0.2f, 1f);
        [SerializeField] private Color bloodColor = new Color(0.85f, 0.1f, 0.1f, 1f);
        [SerializeField] private Color decalColor = new Color(0.04f, 0.04f, 0.04f, 0.85f);
        [SerializeField, Min(0.01f)] private float impactSeconds = 0.12f;
        [SerializeField, Min(0.01f)] private float impactSize = 0.16f;
        [Tooltip("弹孔停留时间，0 表示不留弹孔")]
        [SerializeField, Min(0f)] private float decalSeconds = 8f;
        [SerializeField, Min(1)] private int decalPoolSize = 24;

        [Header("溅血（命中可受伤目标）")]
        [SerializeField] private Color bloodSprayColor = new Color(0.78f, 0.06f, 0.06f, 1f);
        [Tooltip("单发基础血滴数量（会按伤害缩放）")]
        [SerializeField, Min(0)] private int bloodParticles = 12;
        [SerializeField, Min(0f)] private float bloodSpeedMin = 2.2f;
        [SerializeField, Min(0f)] private float bloodSpeedMax = 5f;
        [SerializeField, Min(0.001f)] private float bloodSizeMin = 0.055f;
        [SerializeField, Min(0.001f)] private float bloodSizeMax = 0.15f;
        [SerializeField, Min(0.01f)] private float bloodLifeMin = 0.35f;
        [SerializeField, Min(0.01f)] private float bloodLifeMax = 0.7f;
        [Tooltip("喷射锥的随机扩散程度，0 表示完全沿法线")]
        [SerializeField, Min(0f)] private float bloodSpread = 0.75f;
        [Tooltip("血滴受到的重力倍数")]
        [SerializeField, Min(0f)] private float bloodGravity = 1.8f;

        [Header("地面血迹")]
        [SerializeField] private Color bloodStainColor = new Color(0.6f, 0.04f, 0.03f, 1f);
        [Tooltip("血迹在目标脚下散开的半径（米）")]
        [SerializeField, Min(0f)] private float bloodStainRadius = 1.1f;
        [SerializeField, Min(0.02f)] private float bloodStainSizeMin = 0.4f;
        [SerializeField, Min(0.02f)] private float bloodStainSizeMax = 0.8f;
        [Tooltip("每次命中在地面上留下的血迹数量（0 表示不落地）")]
        [SerializeField, Range(0, 4)] private int bloodStainsPerHit = 3;

        private TracerFx[] tracers;
        private QuadFx[] decals;
        private QuadFx[] impacts;
        private QuadFx muzzleFlash;
        private Light muzzleLight;
        private Transform fxRoot;

        private ParticleSystem bloodBurst;
        private Material bloodMaterial;
        private Texture2D bloodTexture;
        private Material bloodStainMaterial;
        private Mesh bloodStainMesh;
        private Texture2D bloodStainTexture;

        private ParticleSystem muzzleSmoke;
        private Material smokeMaterial;
        private Texture2D smokeTexture;
        private float smokeHeat;

        private void Awake()
        {
            if (fire == null) fire = GetComponent<PlayerWeaponFire>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            if (cameraShake == null) cameraShake = FindObjectOfType<CameraShakeView>();

            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            BuildPools();
        }

        private void OnEnable()
        {
            if (fire != null) fire.ShotFired += HandleShot;
        }

        private void OnDisable()
        {
            if (fire != null) fire.ShotFired -= HandleShot;
        }

        private void OnDestroy()
        {
            foreach (TracerFx tracer in tracers ?? System.Array.Empty<TracerFx>())
            {
                if (tracer?.Line != null && tracer.Line.sharedMaterial != null) Destroy(tracer.Line.sharedMaterial);
            }

            DestroyQuadPool(impacts);
            DestroyQuadPool(decals);
            if (muzzleFlash != null)
            {
                Destroy(muzzleFlash.Material);
                muzzleFlash = null;
            }

            if (fxRoot != null)
            {
                Destroy(fxRoot.gameObject);
                fxRoot = null;
            }

            if (bloodMaterial != null)
            {
                Destroy(bloodMaterial);
                bloodMaterial = null;
            }

            if (bloodTexture != null)
            {
                Destroy(bloodTexture);
                bloodTexture = null;
            }

            if (bloodStainMaterial != null)
            {
                Destroy(bloodStainMaterial);
                bloodStainMaterial = null;
            }

            if (smokeMaterial != null)
            {
                Destroy(smokeMaterial);
                smokeMaterial = null;
            }

            if (smokeTexture != null)
            {
                Destroy(smokeTexture);
                smokeTexture = null;
            }
        }

        private void Update()
        {
            TickTracers();
            TickQuads(impacts);
            TickQuads(decals);
            TickMuzzleFlash();

            smokeHeat = Mathf.Max(0f, smokeHeat - smokeHeatDecay * Time.deltaTime);
        }

        private void HandleShot(ShotReport report)
        {
            PlayShotSound(report);

            if (cameraShake != null && report.Weapon != null)
            {
                cameraShake.Shake(report.Weapon.Combat.CameraShakeStrength);
            }

            if (report.Killed && killStopSeconds > 0f)
            {
                HitStopView.Play(killStopSeconds, killStopScale);
            }

            ShowMuzzleFlash(report.Muzzle, report.Direction);
            EmitMuzzleSmoke(report.Muzzle, report.Direction);

            // 弹道武器自带弹头与尾迹，不再画曳光线
            if (report.Weapon != null && report.Weapon.Combat.IsProjectile) return;

            SpawnTracer(report.Muzzle, report.EndPoint);

            if (!report.Hit) return;

            if (report.Hits != null && report.Hits.Length > 0)
            {
                // 穿透子弹：沿途每个目标都按各自的命中点与结算伤害喷血（硬质目标只出火花）
                for (int i = 0; i < report.Hits.Length; i++)
                {
                    ShotHit pierced = report.Hits[i];
                    if (IsHardTarget(pierced.Victim)) continue;

                    EmitBlood(pierced.Point, pierced.Normal, report.Direction, pierced.Damage);
                    SpawnGroundBlood(pierced.Point, pierced.Victim, report.Direction);
                }
            }
            else if (report.HitDamageable && !IsHardTarget(report.Victim))
            {
                EmitBlood(report.EndPoint, report.HitNormal, report.Direction, report.Damage);
                SpawnGroundBlood(report.EndPoint, report.Victim, report.Direction);
            }

            // 铁丝网、钢板这类硬质目标走「非血肉」反馈：火花 + 弹孔 + 金属音
            bool flesh = report.HitDamageable && !IsHardTarget(report.Victim);
            SpawnImpact(report.EndPoint, report.HitNormal, flesh);
            PlayImpactSound(flesh);
        }

        private void PlayShotSound(ShotReport report)
        {
            AudioClip clip = ResolveShotClip(report.Weapon);
            if (clip == null) return;

            audioSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            audioSource.PlayOneShot(clip, shotVolume);
        }

        private void PlayImpactSound(bool flesh)
        {
            AudioClip clip = flesh ? impactFlesh : impactHard;
            if (clip == null) return;

            audioSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            audioSource.PlayOneShot(clip, impactVolume);
        }

        /// <summary>命中反馈是硬质火花而不是血的对象（铁丝网、钢板等）。</summary>
        private static bool IsHardTarget(GameObject target)
        {
            return target != null && target.GetComponent<IHardSurfaceTarget>() != null;
        }

        private AudioClip ResolveShotClip(WeaponDefinition weapon)
        {
            if (weapon == null) return rifleShot;

            switch (weapon.Combat.AudioKind)
            {
                case WeaponAudioKind.Pistol:
                    return pistolShot != null ? pistolShot : rifleShot;
                case WeaponAudioKind.Heavy:
                    return heavyShot != null ? heavyShot : rifleShot;
                case WeaponAudioKind.Shotgun:
                    return shotgunShot != null ? shotgunShot : rifleShot;
                default:
                    return rifleShot;
            }
        }

        #region 曳光

        private void SpawnTracer(Vector3 from, Vector3 to)
        {
            if (tracers == null || tracers.Length == 0) return;

            TracerFx tracer = RentTracer();
            if (tracer == null) return;

            tracer.Line.enabled = true;
            tracer.Line.SetPosition(0, from);
            tracer.Line.SetPosition(1, to);
            tracer.Line.widthMultiplier = tracerWidth;
            tracer.Active = true;
            tracer.StartTime = Time.time;
        }

        private TracerFx RentTracer()
        {
            TracerFx oldest = null;
            foreach (TracerFx tracer in tracers)
            {
                if (!tracer.Active) return tracer;
                if (oldest == null || tracer.StartTime < oldest.StartTime) oldest = tracer;
            }

            return oldest;
        }

        private void TickTracers()
        {
            if (tracers == null) return;

            float now = Time.time;
            foreach (TracerFx tracer in tracers)
            {
                if (!tracer.Active) continue;

                float t = (now - tracer.StartTime) / tracerSeconds;
                if (t >= 1f || tracer.Seconds <= 0f)
                {
                    tracer.Active = false;
                    tracer.Line.enabled = false;
                    continue;
                }

                Color start = tracerColor;
                start.a *= 1f - t;
                Color end = tracerColor;
                end.a = 0f;
                tracer.Line.startColor = start;
                tracer.Line.endColor = end;
            }
        }

        #endregion

        #region 命中与弹孔

        private void SpawnImpact(Vector3 point, Vector3 normal, bool flesh)
        {
            QuadFx spark = RentQuad(impacts);
            if (spark != null)
            {
                Color color = flesh ? bloodColor : impactColor;

                spark.Go.SetActive(true);
                spark.Transform.position = point + normal * 0.02f;
                spark.Transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.001f ? normal : Vector3.up);
                spark.Transform.localScale = Vector3.one * (impactSize * Random.Range(0.8f, 1.3f));
                spark.Material.color = color;
                spark.Color = color;
                spark.StartTime = Time.time;
                spark.Duration = impactSeconds;
                spark.Active = true;
            }

            if (decalSeconds <= 0f || flesh) return;

            QuadFx decal = RentQuad(decals);
            if (decal == null) return;

            decal.Go.SetActive(true);
            decal.Transform.position = point + normal * 0.01f;
            decal.Transform.rotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.001f ? normal : Vector3.up);
            decal.Transform.localScale = Vector3.one * Random.Range(0.08f, 0.12f);
            decal.Material.color = decalColor;
            decal.Color = decalColor;
            decal.StartTime = Time.time;
            decal.Duration = decalSeconds;
            decal.Active = true;
        }

        #endregion

        #region 溅血

        private void BuildBloodBurst()
        {
            var go = new GameObject("BloodBurst");
            go.transform.SetParent(fxRoot, false);

            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.startLifetime = new ParticleSystem.MinMaxCurve(bloodLifeMin, bloodLifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(bloodSpeedMin, bloodSpeedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(bloodSizeMin, bloodSizeMax);
            main.startColor = bloodSprayColor;
            main.gravityModifier = bloodGravity;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            // 完全手动发射，避免自动喷
            var emission = particles.emission;
            emission.enabled = false;

            var shape = particles.shape;
            shape.enabled = false;

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            bloodTexture = CreateCircleTexture(0.35f, "BloodDrop");
            bloodMaterial = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            bloodMaterial.mainTexture = bloodTexture;
            renderer.sharedMaterial = bloodMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            particles.Play();
            bloodBurst = particles;
        }

        /// <summary>运行时生成圆形贴图：hardness 越大边缘越硬（0 很柔，1 接近实心圆）。</summary>
        private static Texture2D CreateCircleTexture(float hardness, string textureName, int size = 32)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = textureName,
            };

            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f;
            float exponent = Mathf.Lerp(2.5f, 0.35f, Mathf.Clamp01(hardness));
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(center, center)) / radius;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), exponent);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>命中可受伤目标时喷一簇血滴：以表面法线为主，叠加弹道方向与随机扩散。</summary>
        private void EmitBlood(Vector3 point, Vector3 normal, Vector3 travelDirection, float damage)
        {
            if (bloodBurst == null || bloodParticles <= 0 || !GameplaySettings.BloodEnabled) return;

            Vector3 surfaceNormal = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            Vector3 through = travelDirection.sqrMagnitude > 0.001f ? travelDirection.normalized : surfaceNormal;

            float scale = Mathf.Clamp(damage / 30f, 0.6f, 2.5f);
            int count = Mathf.Clamp(Mathf.RoundToInt(bloodParticles * scale * GameplaySettings.BloodScale), 1, 60);

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = surfaceNormal * 0.9f
                                    + through * 0.6f
                                    + Random.insideUnitSphere * bloodSpread;
                if (direction.sqrMagnitude < 1e-4f) direction = surfaceNormal;

                emit.position = point + surfaceNormal * 0.02f;
                emit.velocity = direction.normalized * Random.Range(bloodSpeedMin, bloodSpeedMax);
                emit.startSize = Random.Range(bloodSizeMin, bloodSizeMax);
                emit.startLifetime = Random.Range(bloodLifeMin, bloodLifeMax);
                emit.startColor = Color.Lerp(bloodSprayColor, bloodSprayColor * 0.55f, Random.value);
                emit.applyShapeToPosition = false;

                bloodBurst.Emit(emit, 1);
            }
        }

        private void BuildBloodStains()
        {
            bloodStainMaterial = RuntimePrimitives.CreateUnlitMaterial(bloodStainColor);

            // 地面血迹用更"实"的圆斑贴图，避免远看几乎没有
            bloodStainTexture = CreateCircleTexture(0.9f, "BloodStain");
            bloodStainMaterial.mainTexture = bloodStainTexture;

            var template = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bloodStainMesh = template.GetComponent<MeshFilter>().sharedMesh;
            Destroy(template);
        }

        /// <summary>
        /// 在目标脚下留几块贴地血迹，并登记到目标身上的 <see cref="BloodStainOwner"/>，
        /// 这样尸体销毁时血迹会一起消失。
        /// </summary>
        private void SpawnGroundBlood(Vector3 hitPoint, GameObject victim, Vector3 travelDirection)
        {
            if (bloodStainsPerHit <= 0 || victim == null || bloodStainMesh == null || !GameplaySettings.BloodEnabled) return;

            float bloodScale = GameplaySettings.BloodScale;
            int stainCount = Mathf.Clamp(Mathf.RoundToInt(bloodStainsPerHit * bloodScale), 1, 12);
            float stainRadius = bloodStainRadius * Mathf.Clamp(bloodScale, 0.55f, 1.5f);

            Vector3 center = Vector3.Lerp(victim.transform.position, hitPoint, 0.35f);
            center.y = 0f;

            if (TryFindGround(center, victim.transform, out Vector3 groundPoint)) center = groundPoint;

            // 血顺着弹道方向多溅一些，避免全被尸体挡住
            Vector3 bias = travelDirection;
            bias.y = 0f;
            if (bias.sqrMagnitude > 1e-4f) bias = bias.normalized * (stainRadius * 0.3f);
            else bias = Vector3.zero;

            var owner = victim.GetComponent<BloodStainOwner>();
            if (owner == null) owner = victim.AddComponent<BloodStainOwner>();

            for (int i = 0; i < stainCount; i++)
            {
                Vector2 offset = Random.insideUnitCircle * stainRadius;
                Vector3 position = center + new Vector3(offset.x, 0f, offset.y) + bias;
                position.y = center.y + 0.012f + 0.001f * i;

                var stain = new GameObject("BloodSplat");
                stain.transform.SetParent(fxRoot, false);
                stain.transform.position = position;
                stain.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
                stain.transform.localScale = new Vector3(
                    Random.Range(bloodStainSizeMin, bloodStainSizeMax),
                    Random.Range(bloodStainSizeMin, bloodStainSizeMax),
                    1f);

                var filter = stain.AddComponent<MeshFilter>();
                filter.sharedMesh = bloodStainMesh;

                var renderer = stain.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = bloodStainMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                owner.Add(stain);
            }
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        /// <summary>从目标位置向下找地面，跳过目标自己的身体。</summary>
        private static bool TryFindGround(Vector3 center, Transform ignoreRoot, out Vector3 groundPoint)
        {
            groundPoint = default;

            int count = Physics.RaycastNonAlloc(
                center + Vector3.up * 2f, Vector3.down, GroundHits, 8f, ~0, QueryTriggerInteraction.Ignore);

            float lowest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.collider == null) continue;
                if (ignoreRoot != null && hit.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (hit.point.y >= center.y + 0.1f) continue;
                if (hit.point.y >= lowest) continue;

                lowest = hit.point.y;
                groundPoint = hit.point;
                found = true;
            }

            return found;
        }

        #endregion

        #region 枪口闪光

        private void ShowMuzzleFlash(Vector3 position, Vector3 direction)
        {
            if (muzzleFlash != null)
            {
                Camera camera = Camera.main;
                Quaternion rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
                rotation *= Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

                muzzleFlash.Go.SetActive(true);
                muzzleFlash.Transform.position = position;
                muzzleFlash.Transform.rotation = rotation;
                muzzleFlash.Transform.localScale = Vector3.one * (flashSize * Random.Range(0.85f, 1.25f));
                muzzleFlash.Material.color = flashColor;
                muzzleFlash.StartTime = Time.time;
                muzzleFlash.Duration = flashSeconds;
                muzzleFlash.Active = true;
            }

            if (muzzleLight != null && flashLightIntensity > 0f)
            {
                muzzleLight.transform.position = position;
                muzzleLight.intensity = flashLightIntensity;

                // 光锥朝射击方向前照，并略微下俯，火光才会落在前方地面而不是直射水平空气
                if (direction.sqrMagnitude > 0.0001f)
                {
                    muzzleLight.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up)
                                                     * Quaternion.Euler(flashLightPitch, 0f, 0f);
                }
            }
        }

        private void TickMuzzleFlash()
        {
            if (muzzleFlash != null && muzzleFlash.Active)
            {
                float t = (Time.time - muzzleFlash.StartTime) / Mathf.Max(0.0001f, muzzleFlash.Duration);
                if (t >= 1f)
                {
                    muzzleFlash.Active = false;
                    muzzleFlash.Go.SetActive(false);
                }
                else
                {
                    Color color = muzzleFlash.Color;
                    color.a *= 1f - t;
                    muzzleFlash.Material.color = color;
                    muzzleFlash.Transform.localScale = Vector3.one * (flashSize * (1f - t * 0.5f));
                }
            }

            if (muzzleLight != null && muzzleLight.intensity > 0f)
            {
                muzzleLight.intensity = Mathf.MoveTowards(muzzleLight.intensity, 0f, 30f * Time.deltaTime);
            }
        }

        #endregion

        #region 枪口烟

        private void BuildMuzzleSmoke()
        {
            var go = new GameObject("MuzzleSmoke");
            go.transform.SetParent(fxRoot, false);

            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 320;
            main.startLifetime = new ParticleSystem.MinMaxCurve(smokeLifeMin, smokeLifeMax);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(smokeSizeMin, smokeSizeMax);
            main.startColor = smokeColor;
            main.gravityModifier = -0.04f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            // 完全手动发射，避免自动喷
            var emission = particles.emission;
            emission.enabled = false;

            var shape = particles.shape;
            shape.enabled = false;

            smokeTexture = CreateCircleTexture(0f, "MuzzleSmoke");
            smokeMaterial = RuntimePrimitives.CreateUnlitMaterial(Color.white);
            smokeMaterial.mainTexture = smokeTexture;

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = smokeMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            particles.Play();
            muzzleSmoke = particles;
        }

        /// <summary>枪口冒烟：烟沿射击方向漂一点再上升，连射时热度累积、烟更大更浓。</summary>
        private void EmitMuzzleSmoke(Vector3 position, Vector3 direction)
        {
            if (muzzleSmoke == null || smokePerShot <= 0f) return;

            smokeHeat = Mathf.Clamp01(smokeHeat + smokeHeatPerShot);

            int count = Mathf.Max(1, Mathf.RoundToInt(smokePerShot * (1f + smokeHeat)));
            Vector3 forward = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector3.forward;

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 velocity = forward * (Random.Range(0.3f, 1f) * smokeSpeed)
                                   + Vector3.up * (Random.Range(0.15f, 0.6f) * smokeSpeed)
                                   + Random.insideUnitSphere * 0.35f;

                emit.position = position + Random.insideUnitSphere * 0.05f;
                emit.velocity = velocity;
                emit.startSize = Random.Range(smokeSizeMin, smokeSizeMax) * (1f + smokeHeat * 0.7f);
                emit.startLifetime = Random.Range(smokeLifeMin, smokeLifeMax);
                emit.startColor = smokeColor;
                emit.applyShapeToPosition = false;

                muzzleSmoke.Emit(emit, 1);
            }
        }

        #endregion

        #region 池与材质

        private void BuildPools()
        {
            // 所有特效挂在场景根节点下的固定容器里：弹孔/火花是固定在世界坐标的，
            // 若挂在玩家身上会随玩家与相机一起漂移。
            var fxRootObject = new GameObject("WeaponFxRoot");
            fxRoot = fxRootObject.transform;

            tracers = new TracerFx[Mathf.Max(1, tracerPoolSize)];
            for (int i = 0; i < tracers.Length; i++) tracers[i] = CreateTracer(i);

            impacts = new QuadFx[Mathf.Max(1, tracerPoolSize)];
            for (int i = 0; i < impacts.Length; i++) impacts[i] = CreateQuad($"Impact{i}");

            decals = new QuadFx[Mathf.Max(1, decalPoolSize)];
            for (int i = 0; i < decals.Length; i++) decals[i] = CreateQuad($"Decal{i}");

            muzzleFlash = CreateQuad("MuzzleFlash");
            BuildBloodBurst();
            BuildBloodStains();
            BuildMuzzleSmoke();

            if (flashLightIntensity > 0f)
            {
                var lightObject = new GameObject("MuzzleLight");
                lightObject.transform.SetParent(fxRoot, false);
                muzzleLight = lightObject.AddComponent<Light>();
                muzzleLight.type = LightType.Spot;
                muzzleLight.spotAngle = flashLightAngle;
                muzzleLight.innerSpotAngle = flashLightAngle * 0.4f;
                muzzleLight.range = flashLightRange;
                muzzleLight.color = flashColor;
                muzzleLight.shadows = LightShadows.None;
                muzzleLight.intensity = 0f;
            }
        }

        private TracerFx CreateTracer(int index)
        {
            var go = new GameObject($"Tracer{index}");
            go.transform.SetParent(fxRoot != null ? fxRoot : transform, false);

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = tracerWidth;
            line.numCapVertices = 2;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            line.sharedMaterial = CreateUnlitMaterial(Color.white);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;

            return new TracerFx { Line = line, Seconds = tracerSeconds };
        }

        private QuadFx CreateQuad(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(fxRoot != null ? fxRoot : transform, false);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            var renderer = go.GetComponent<MeshRenderer>();
            var material = CreateUnlitMaterial(Color.white);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            go.SetActive(false);

            return new QuadFx
            {
                Go = go,
                Transform = go.transform,
                Material = material,
            };
        }

        private static QuadFx RentQuad(QuadFx[] pool)
        {
            if (pool == null || pool.Length == 0) return null;

            QuadFx oldest = null;
            foreach (QuadFx quad in pool)
            {
                if (!quad.Active) return quad;
                if (oldest == null || quad.StartTime < oldest.StartTime) oldest = quad;
            }

            return oldest;
        }

        private static void TickQuads(QuadFx[] pool)
        {
            if (pool == null) return;

            float now = Time.time;
            foreach (QuadFx quad in pool)
            {
                if (!quad.Active) continue;

                float t = (now - quad.StartTime) / Mathf.Max(0.0001f, quad.Duration);
                if (t >= 1f)
                {
                    quad.Active = false;
                    quad.Go.SetActive(false);
                    continue;
                }

                Color color = quad.Color;
                color.a *= 1f - t;
                quad.Material.color = color;
            }
        }

        private static Material CreateUnlitMaterial(Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");

            return new Material(shader) { color = color };
        }

        private void DestroyQuadPool(QuadFx[] pool)
        {
            if (pool == null) return;

            foreach (QuadFx quad in pool)
            {
                if (quad == null) continue;
                if (quad.Material != null) Destroy(quad.Material);
                if (quad.Go != null) Destroy(quad.Go);
            }
        }

        #endregion

        private sealed class TracerFx
        {
            public LineRenderer Line;
            public float Seconds;
            public float StartTime;
            public bool Active;
        }

        private sealed class QuadFx
        {
            public GameObject Go;
            public Transform Transform;
            public Material Material;
            public Color Color;
            public float StartTime;
            public float Duration;
            public bool Active;
        }
    }
}
