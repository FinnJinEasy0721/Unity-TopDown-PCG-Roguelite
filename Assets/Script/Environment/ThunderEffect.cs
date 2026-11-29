using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using TopDown.Core;
using TopDown.View;

namespace TopDown.Environment
{
    /// <summary>
    /// 雷雨落雷：按间隔在「相机可见范围内」随机挑一个地面点，生成折线闪电 + 高亮闪光点光源。
    /// 频率范围、亮度、范围、高度、宽度、离玩家的最小距离都由 TimeWeatherController 下发；
    /// 强度为 0 时不打雷。只在运行时工作，对象与材质都是临时的，闪完自毁。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThunderEffect : MonoBehaviour
    {
        private const int BoltSegments = 22;
        private const int BranchSegments = 8;
        private const int BranchCount = 3;
        private const float FlashDuration = 0.55f;

        private static readonly Color BoltColor = new Color(0.88f, 0.93f, 1f, 1f);
        private static readonly Color FlashColor = new Color(0.84f, 0.90f, 1f, 1f);

        private float intensity;
        private float intervalMin = 3.5f;
        private float intervalMax = 9f;
        private float flashBrightness = 8f;
        private float flashRange = 50f;
        private float boltHeight = 9f;
        private float boltWidth = 0.16f;
        private float minDistanceFromPlayer = 3f;

        private float countdown;
        private bool hasCountdown;
        private Camera targetCamera;

        private AudioClip thunderClip;
        private float thunderVolume = 0.75f;
        private AudioSource thunderAudio;

        /// <summary>累计落雷次数。</summary>
        public int StrikeCount { get; private set; }

        /// <summary>最近一次落雷的世界坐标。</summary>
        public Vector3 LastStrikePoint { get; private set; }

        /// <summary>最近一次落雷的屏幕坐标（0~1，左下为原点），用来验证只在视野内生成。</summary>
        public Vector3 LastStrikeViewport { get; private set; }

        /// <summary>此刻闪光光源的亮度（0 表示没在闪）。</summary>
        public float CurrentFlashIntensity { get; private set; }

        /// <summary>距离下一次落雷的秒数。</summary>
        public float TimeToNextStrike => hasCountdown ? countdown : -1f;

        /// <summary>立刻打一次雷（调试或剧情脚本用）。</summary>
        public void StrikeNow() => Strike();

        /// <summary>由控制器下发雷声片段与音量（留空则只有闪电没有声音）。</summary>
        public void SetThunderAudio(AudioClip clip, float volume)
        {
            thunderClip = clip;
            thunderVolume = Mathf.Clamp01(volume);
        }

        /// <summary>由控制器每帧下发：强度、间隔范围、亮度、范围、高度、宽度、与玩家的最小距离。</summary>
        public void Configure(
            float amount,
            float minInterval,
            float maxInterval,
            float brightness,
            float range,
            float height,
            float width,
            float minDistance)
        {
            intensity = Mathf.Clamp01(amount);
            intervalMin = Mathf.Max(0.2f, minInterval);
            intervalMax = Mathf.Max(intervalMin, maxInterval);
            flashBrightness = Mathf.Max(0f, brightness);
            flashRange = Mathf.Max(1f, range);
            boltHeight = Mathf.Max(1f, height);
            boltWidth = Mathf.Max(0.01f, width);
            minDistanceFromPlayer = Mathf.Max(0f, minDistance);
        }

        private void Update()
        {
            if (intensity <= 0.001f)
            {
                hasCountdown = false;
                return;
            }

            if (!hasCountdown)
            {
                ResetCountdown();
                hasCountdown = true;
            }

            countdown -= Time.deltaTime;
            if (countdown > 0f) return;

            ResetCountdown();
            Strike();
        }

        private void ResetCountdown()
        {
            // 间隔就以配置范围为准；强度只影响闪烁亮度，不拉伸时间，
            // 否则从晴天平滑过渡进雷雨时（强度从 0 慢慢升起）第一声雷会被推迟好几秒
            countdown = Mathf.Max(0.35f, Random.Range(intervalMin, intervalMax));
        }

        private void Strike()
        {
            Camera camera = ResolveCamera();
            if (camera == null) return;
            if (!TryPickStrikePoint(camera, out Vector3 point, out Vector3 viewport)) return;

            StrikeCount++;
            LastStrikePoint = point;
            LastStrikeViewport = viewport;

            StartCoroutine(RunFlash(point));
        }

        /// <summary>只在相机可见范围内选点：随机取视口坐标后与地面 y=0 求交。</summary>
        private bool TryPickStrikePoint(Camera camera, out Vector3 point, out Vector3 viewport)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            Transform player = PlayerTarget.Current;
            Vector3 playerPosition = player != null ? player.position : Vector3.zero;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                float u = Random.Range(0.15f, 0.85f);
                float v = Random.Range(0.2f, 0.8f);

                Ray ray = camera.ViewportPointToRay(new Vector3(u, v, 0f));
                if (!ground.Raycast(ray, out float distance)) continue;

                Vector3 candidate = ray.GetPoint(distance);
                if (player != null &&
                    Vector2.Distance(
                        new Vector2(candidate.x, candidate.z),
                        new Vector2(playerPosition.x, playerPosition.z)) < minDistanceFromPlayer)
                {
                    continue;
                }

                point = candidate;
                viewport = new Vector3(u, v, 0f);
                return true;
            }

            point = Vector3.zero;
            viewport = Vector3.zero;
            return false;
        }

        private Camera ResolveCamera()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            return targetCamera;
        }

        private IEnumerator RunFlash(Vector3 point)
        {
            Material material = CreateBoltMaterial();
            GameObject bolt = BuildBolt(point, material);
            Light flashLight = BuildLight(point, bolt.transform);

            float elapsed = 0f;
            while (elapsed < FlashDuration)
            {
                elapsed += Time.deltaTime;

                float curve = FlashCurve(elapsed);
                float value = flashBrightness * intensity * curve;

                if (flashLight != null) flashLight.intensity = value;
                CurrentFlashIntensity = value;

                ApplyBoltFade(material, curve);
                yield return null;
            }

            CurrentFlashIntensity = 0f;
            if (flashLight != null) flashLight.intensity = 0f;

            // 闪光走完才补上雷声：先看到闪电、再听到雷
            PlayThunder(point);

            if (bolt != null) Destroy(bolt);
            if (material != null) Destroy(material);
        }

        /// <summary>在落点播一次雷声；略偏向 2D，避免雷在画面边缘时听不见。</summary>
        private void PlayThunder(Vector3 point)
        {
            if (thunderClip == null) return;

            EnsureThunderAudio();
            if (thunderAudio == null) return;

            thunderAudio.transform.position = point + Vector3.up * 2f;
            thunderAudio.pitch = Random.Range(0.94f, 1.06f);
            thunderAudio.clip = thunderClip;
            thunderAudio.PlayOneShot(thunderClip, thunderVolume);
        }

        private void EnsureThunderAudio()
        {
            if (thunderAudio != null) return;

            var audioObject = new GameObject("ThunderAudio");
            audioObject.transform.SetParent(transform, false);

            thunderAudio = audioObject.AddComponent<AudioSource>();
            thunderAudio.playOnAwake = false;
            thunderAudio.spatialBlend = 1f;
            thunderAudio.dopplerLevel = 0f;
            thunderAudio.rolloffMode = AudioRolloffMode.Linear;
            thunderAudio.minDistance = 6f;
            thunderAudio.maxDistance = 90f;

            // 雷声本来就来自远处：近处也带一点闷与回响，越远越只剩低频隆隆。
            // 阈值按俯视可见范围（约 10~15m 半径）取，否则永远听不出差别
            var depth = audioObject.AddComponent<TopDown.Audio.SpatialAudioDepth>();
            depth.Configure(
                4f, 35f, 9000f, 350f, 0.9f,
                4.5f, 0.09f, -4200f, -600f);
        }

        /// <summary>双闪：主闪 → 短暗 → 回闪 → 衰减。</summary>
        private static float FlashCurve(float time)
        {
            if (time < 0.07f) return 1f;
            if (time < 0.12f) return 0.15f;
            if (time < 0.20f) return 0.8f;

            return Mathf.Lerp(0.8f, 0f, Mathf.InverseLerp(0.20f, FlashDuration, time));
        }

        private GameObject BuildBolt(Vector3 point, Material material)
        {
            var root = new GameObject("LightningBolt");
            root.transform.SetParent(transform, false);
            root.transform.position = point;

            var mainLine = root.AddComponent<LineRenderer>();
            ConfigureLine(mainLine, material, boltWidth);

            Vector3 top = point + Vector3.up * boltHeight;
            var positions = new Vector3[BoltSegments];
            float jitterAmount = Mathf.Clamp(boltHeight * 0.09f, 0.8f, 2.4f);

            for (int i = 0; i < BoltSegments; i++)
            {
                float t = i / (BoltSegments - 1f);
                Vector3 current = Vector3.Lerp(top, point, t);

                // 中段抖动最大，两端收拢到落点；闪电越高，抖动也跟着放大
                float jitter = Mathf.Sin(t * Mathf.PI) * jitterAmount;
                current += new Vector3(
                    Random.Range(-jitter, jitter),
                    Random.Range(-jitter * 0.2f, jitter * 0.2f),
                    Random.Range(-jitter, jitter));

                positions[i] = current;
            }

            mainLine.positionCount = positions.Length;
            mainLine.SetPositions(positions);

            for (int branch = 0; branch < BranchCount; branch++)
            {
                var branchObject = new GameObject("Branch" + branch);
                branchObject.transform.SetParent(root.transform, false);

                var branchLine = branchObject.AddComponent<LineRenderer>();
                ConfigureLine(branchLine, material, boltWidth * 0.55f);

                int startIndex = Random.Range(3, BoltSegments - 4);
                Vector3 start = positions[startIndex];
                float branchLength = boltHeight * Random.Range(0.12f, 0.24f);
                Vector3 end = start + new Vector3(
                    Random.Range(-branchLength, branchLength),
                    -Random.Range(branchLength * 0.5f, branchLength),
                    Random.Range(-branchLength, branchLength));

                var branchPositions = new Vector3[BranchSegments];
                for (int i = 0; i < BranchSegments; i++)
                {
                    float t = i / (BranchSegments - 1f);
                    Vector3 current = Vector3.Lerp(start, end, t);

                    float jitter = 0.35f * (1f - t);
                    current += new Vector3(
                        Random.Range(-jitter, jitter),
                        Random.Range(-jitter, jitter),
                        Random.Range(-jitter, jitter));

                    branchPositions[i] = current;
                }

                branchLine.positionCount = branchPositions.Length;
                branchLine.SetPositions(branchPositions);
            }

            return root;
        }

        private Light BuildLight(Vector3 point, Transform parent)
        {
            var lightObject = new GameObject("LightningLight");
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.position = point + Vector3.up * (boltHeight * 0.4f);

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = FlashColor;
            light.range = flashRange;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;
            return light;
        }

        private static void ConfigureLine(LineRenderer line, Material material, float width)
        {
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.useWorldSpace = true;
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = Color.white;
            line.endColor = Color.white;
        }

        /// <summary>同时压暗 RGB 与 alpha，兼容加法混合与普通透明两种材质。</summary>
        private static void ApplyBoltFade(Material material, float factor)
        {
            if (material == null) return;

            float k = Mathf.Clamp01(factor);
            material.color = new Color(BoltColor.r * k, BoltColor.g * k, BoltColor.b * k, k);
        }

        private static Material CreateBoltMaterial()
        {
            Shader shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) shader = Shader.Find("Particles/Additive");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var material = new Material(shader)
            {
                name = "LightningBolt (Runtime)",
                hideFlags = HideFlags.DontSave,
            };
            material.color = BoltColor;
            return material;
        }
    }
}
