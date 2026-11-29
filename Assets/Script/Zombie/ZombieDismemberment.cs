using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TopDown.Core;
using TopDown.Effects;
using TopDown.View;

namespace TopDown.Zombie
{
    /// <summary>可以被断开的部位。左右成对的部位互斥（同一条胳膊/腿只能断一处）。</summary>
    public enum ZombieSeveredPart
    {
        Head = 0,
        LeftUpperArm = 1,
        LeftLowerArm = 2,
        RightUpperArm = 3,
        RightLowerArm = 4,
        LeftUpperLeg = 5,
        LeftLowerLeg = 6,
        RightUpperLeg = 7,
        RightLowerLeg = 8,
    }

    /// <summary>
    /// 一个可断开部位的数据：网格已经烘焙在 <see cref="anchorBone"/> 的绑定空间里，
    /// 断开时只要把残块放到该骨骼的当前世界变换上，几何就与身体完全对齐。
    /// </summary>
    [Serializable]
    public struct ZombieSeveredLimb
    {
        public ZombieSeveredPart kind;

        [Tooltip("承担这块几何的骨骼；断开时把它缩到极小，肢体就从身体上消失了")]
        public string anchorBone;

        [Tooltip("烘焙在 anchorBone 空间的肢体网格")]
        public Mesh mesh;

        [Tooltip("断开处的截面盖片（同样是 anchorBone 空间），盖住身体上的破口")]
        public Mesh capMesh;

        [Tooltip("截面中心在 anchorBone 空间的位置（四肢为原点，头部在颈根）")]
        public Vector3 cutLocalPosition;

        [Tooltip("截面朝外的方向（anchorBone 空间），也就是残块飞离的方向")]
        public Vector3 cutLocalNormal;

        [Tooltip("残块质量（千克）")]
        public float mass;
    }

    /// <summary>
    /// 丧尸死亡时的肢解表现：按伤害来源掷概率，选出若干部位后把烘焙好的肢体网格
    /// 变成带刚体的残块抛出去，同时把原骨骼缩到极小、在断口盖上截面片并持续喷血。
    /// 只影响表现，不参与伤害结算；没有配置部位时整个组件静默失效。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class ZombieDismemberment : MonoBehaviour
    {
        /// <summary>骨骼塌陷比例。刚性权重下整条肢体一起缩到该尺寸，视觉上等于消失。</summary>
        private const float CollapsedScale = 0.001f;

        [Header("数据")]
        [SerializeField] private ZombieDismembermentSettings settings;

        [Header("引用")]
        [Tooltip("承担模型与骨骼的视觉根；留空则用自身")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private ZombieSeveredLimb[] parts = Array.Empty<ZombieSeveredLimb>();

        [Header("表现")]
        [Tooltip("肢解瞬间的镜头抖动强度（0 表示不抖）")]
        [SerializeField, Min(0f)] private float shakeStrength = 0.06f;
        [Tooltip("距离相机超过这个水平距离就不抖（米）")]
        [SerializeField, Min(0f)] private float shakeMaxDistance = 20f;

        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Vector3> restBoneScales = new Dictionary<string, Vector3>();
        private readonly List<GameObject> debris = new List<GameObject>();
        private readonly List<GameObject> caps = new List<GameObject>();
        private readonly List<Transform> sockets = new List<Transform>();
        private readonly HashSet<ZombieSeveredPart> severed = new HashSet<ZombieSeveredPart>();

        private SkinnedMeshRenderer skin;
        private Material bodyMaterial;
        private static CameraShakeView shake;
        private Color tint = Color.white;
        private Vector3 fallDirection = Vector3.forward;
        private bool cached;
        private bool poolCreated;

        /// <summary>已经断开的部位数量，便于调试与测试。</summary>
        public int SeveredCount { get; private set; }

        /// <summary>该部位是否已经断开。</summary>
        public bool IsSevered(ZombieSeveredPart kind) => severed.Contains(kind);

        /// <summary>已断部位打包成 bitmask（位号 = 枚举值），联机广播用。</summary>
        public int SeveredMask
        {
            get
            {
                int mask = 0;
                foreach (ZombieSeveredPart kind in severed) mask |= 1 << (int)kind;
                return mask;
            }
        }

        /// <summary>本次死亡抛出的残块，供清理与验证使用。</summary>
        public IReadOnlyList<GameObject> Debris => debris;

        public bool HasParts => parts != null && parts.Length > 0;

        private void Awake() => Cache();

        /// <summary>由 <see cref="ZombieActor"/> 在死亡瞬间调用，传入致死的那次伤害。</summary>
        public void OnDeath(in DamageInfo info)
        {
            if (!Application.isPlaying || !HasParts || settings == null) return;

            // 记下倒下方向：倒地动画是绕本地 X 负向旋转，头朝本地 -Z 倒，
            // 血泊要落在尸体躺下的位置而不是脚底
            Cache();
            if (visualRoot != null)
            {
                fallDirection = -visualRoot.forward;
                fallDirection.y = 0f;
                if (fallDirection.sqrMagnitude < 1e-4f) fallDirection = -transform.forward;
                fallDirection.Normalize();
            }

            settings.Resolve(info.Kind, out float chance, out int maxParts);

            // 关掉断肢：不打散肢体，但照样在致死点喷血、在倒下位置留一滩血泊
            if (!GameplaySettings.DismembermentEnabled)
            {
                BleedWithoutSevering(info);
                return;
            }

            if (chance <= 0f || UnityEngine.Random.value > chance) return;

            var chosen = new List<int>(maxParts + 1);
            int severedCount = 0;

            // 霰弹与爆炸：必定断一条手臂和一条腿（部位不够时退化为能断几条算几条）
            if (info.Kind == DamageKind.Shotgun || info.Kind == DamageKind.Explosion)
            {
                severedCount += SeverGroup(chosen, info, LimbGroup.Arm);
                severedCount += SeverGroup(chosen, info, LimbGroup.Leg);
            }
            else
            {
                severedCount += SeverGroup(chosen, info, LimbGroup.Any);
            }

            while (severedCount < maxParts && UnityEngine.Random.value < settings.ExtraPartChance)
            {
                int added = SeverGroup(chosen, info, LimbGroup.Any);
                if (added == 0) break;
                severedCount += added;
            }
        }

        /// <summary>
        /// 关闭断肢时的死亡出血：只在致死点喷一簇血、在尸体倒下的位置留一滩血泊，不生成残块。
        /// 这样即使关掉肢解，命中反馈依然是"打穿了、在流血"而不是干巴巴地倒下。
        /// </summary>
        private void BleedWithoutSevering(in DamageInfo info)
        {
            if (!GameplaySettings.BloodEnabled) return;

            float scale = GameplaySettings.BloodScale;

            Vector3 point = info.Point;
            if (point.sqrMagnitude < 1e-4f) point = transform.position + Vector3.up;

            Vector3 direction = info.Direction;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f)
            {
                direction = visualRoot != null ? -visualRoot.forward : -transform.forward;
                direction.y = 0f;
            }
            if (direction.sqrMagnitude < 1e-4f) direction = Vector3.forward;
            direction.Normalize();

            BloodEffects.EmitJet(
                point,
                direction,
                Mathf.RoundToInt(26f * scale),
                settings.SpraySpeedMin,
                settings.SpraySpeedMax,
                settings.SpraySizeMin,
                settings.SpraySizeMax);

            Vector3 center = transform.position + fallDirection * 0.55f;
            if (!TryFindGround(center, out Vector3 ground)) ground = new Vector3(center.x, 0f, center.z);

            BloodEffects.SpawnPool(
                gameObject,
                ground,
                direction,
                settings.PoolRadius * Mathf.Clamp(scale, 0.3f, 1.5f),
                settings.PoolGrowSeconds,
                settings.PoolStreakCount);
        }

        /// <summary>按部位组挑一个部位并断开，成功返回 1，找不到可断部位返回 0。</summary>
        private int SeverGroup(List<int> chosen, in DamageInfo info, LimbGroup group)
        {
            int index = PickPart(chosen, info, group);
            if (index < 0) return 0;

            chosen.Add(index);
            if (!Sever(index, info)) return 0;

            SeveredCount++;
            return 1;
        }

        /// <summary>调试/测试用：强制断开指定部位，不做概率判定。</summary>
        public bool SeverPart(ZombieSeveredPart kind, in DamageInfo info)
        {
            if (!HasParts || severed.Contains(kind)) return false;

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].kind != kind) continue;
                if (IsConflicting(kind, severed)) return false;
                if (!Sever(i, info)) return false;

                SeveredCount++;
                return true;
            }

            return false;
        }

        #region 选择部位

        private enum LimbGroup
        {
            Any = 0,
            Arm = 1,
            Leg = 2,
        }

        private int PickPart(List<int> chosen, in DamageInfo info, LimbGroup group)
        {
            float total = 0f;
            for (int i = 0; i < parts.Length; i++) total += WeightOf(i, chosen, info, group);
            if (total <= 0f) return -1;

            float roll = UnityEngine.Random.value * total;
            for (int i = 0; i < parts.Length; i++)
            {
                float weight = WeightOf(i, chosen, info, group);
                if (weight <= 0f) continue;

                roll -= weight;
                if (roll <= 0f) return i;
            }

            return -1;
        }

        private float WeightOf(int index, List<int> chosen, in DamageInfo info, LimbGroup group)
        {
            ZombieSeveredLimb part = parts[index];
            if (severed.Contains(part.kind)) return 0f;
            if (IsConflicting(part.kind, chosen)) return 0f;
            if (group == LimbGroup.Arm && !IsArm(part.kind)) return 0f;
            if (group == LimbGroup.Leg && !IsLeg(part.kind)) return 0f;

            Transform anchor = FindBone(part.anchorBone);
            if (anchor == null) return 0f;

            // 命中点离断口越近，这个部位越容易被选中
            Vector3 cutWorld = anchor.TransformPoint(part.cutLocalPosition);
            float distance = Vector3.Distance(info.Point, cutWorld);
            float weight = PartWeight(part.kind) / (0.45f + distance * distance);

            if (part.kind == ZombieSeveredPart.Head && info.Kind != DamageKind.Explosion)
            {
                Vector3 centerWorld = anchor.TransformPoint(part.mesh != null ? part.mesh.bounds.center : Vector3.zero);
                if (Vector3.Distance(info.Point, centerWorld) <= settings.HeadshotRadius)
                {
                    weight *= settings.HeadshotWeight;
                }
            }

            return weight;
        }

        private bool IsConflicting(ZombieSeveredPart candidate, List<int> chosen)
        {
            for (int i = 0; i < chosen.Count; i++)
            {
                ZombieSeveredPart other = parts[chosen[i]].kind;
                if (candidate == other) return true;
                if (SameLimb(candidate, other)) return true;
            }

            return false;
        }

        private static bool IsConflicting(ZombieSeveredPart candidate, HashSet<ZombieSeveredPart> others)
        {
            foreach (ZombieSeveredPart other in others)
            {
                if (candidate == other) return true;
                if (SameLimb(candidate, other)) return true;
            }

            return false;
        }

        private static bool IsArm(ZombieSeveredPart kind)
        {
            return kind == ZombieSeveredPart.LeftUpperArm
                   || kind == ZombieSeveredPart.LeftLowerArm
                   || kind == ZombieSeveredPart.RightUpperArm
                   || kind == ZombieSeveredPart.RightLowerArm;
        }

        private static bool IsLeg(ZombieSeveredPart kind)
        {
            return kind == ZombieSeveredPart.LeftUpperLeg
                   || kind == ZombieSeveredPart.LeftLowerLeg
                   || kind == ZombieSeveredPart.RightUpperLeg
                   || kind == ZombieSeveredPart.RightLowerLeg;
        }

        private static bool SameLimb(ZombieSeveredPart a, ZombieSeveredPart b)
        {
            return (a, b) switch
            {
                (ZombieSeveredPart.LeftUpperArm, ZombieSeveredPart.LeftLowerArm) => true,
                (ZombieSeveredPart.LeftLowerArm, ZombieSeveredPart.LeftUpperArm) => true,
                (ZombieSeveredPart.RightUpperArm, ZombieSeveredPart.RightLowerArm) => true,
                (ZombieSeveredPart.RightLowerArm, ZombieSeveredPart.RightUpperArm) => true,
                (ZombieSeveredPart.LeftUpperLeg, ZombieSeveredPart.LeftLowerLeg) => true,
                (ZombieSeveredPart.LeftLowerLeg, ZombieSeveredPart.LeftUpperLeg) => true,
                (ZombieSeveredPart.RightUpperLeg, ZombieSeveredPart.RightLowerLeg) => true,
                (ZombieSeveredPart.RightLowerLeg, ZombieSeveredPart.RightUpperLeg) => true,
                _ => false,
            };
        }

        private static float PartWeight(ZombieSeveredPart kind)
        {
            switch (kind)
            {
                case ZombieSeveredPart.Head:
                    return 1.1f;
                case ZombieSeveredPart.LeftLowerArm:
                case ZombieSeveredPart.RightLowerArm:
                case ZombieSeveredPart.LeftLowerLeg:
                case ZombieSeveredPart.RightLowerLeg:
                    return 1.15f;
                default:
                    return 0.9f;
            }
        }

        #endregion

        #region 断开

        private bool Sever(int index, in DamageInfo info)
        {
            ZombieSeveredLimb part = parts[index];
            if (severed.Contains(part.kind)) return false;

            Transform anchor = FindBone(part.anchorBone);
            if (anchor == null || part.mesh == null)
            {
                Debug.LogWarning($"[{nameof(ZombieDismemberment)}] 部位 {part.kind} 缺少骨骼或网格，已跳过。", this);
                return false;
            }

            Cache();

            Vector3 cutWorld = anchor.TransformPoint(part.cutLocalPosition);
            Vector3 outwardWorld = anchor.TransformDirection(part.cutLocalNormal);
            Vector3 worldScale = anchor.lossyScale;
            Quaternion worldRotation = anchor.rotation;

            SpawnDebris(part, anchor, outwardWorld, info);
            SpawnCap(part, anchor, worldScale);

            // 断开瞬间先来一簇更大的血，隔着镜头也能一眼看到
            BloodEffects.EmitJet(
                cutWorld,
                outwardWorld,
                Mathf.RoundToInt(28f * GameplaySettings.BloodScale),
                settings.SpraySpeedMin,
                settings.SpraySpeedMax,
                settings.SpraySizeMin * 2.2f,
                settings.SpraySizeMax * 2.2f);

            ApplyShake();

            // 刚性权重：把骨骼缩到极小，整条肢体一起塌陷成一个点，等于从身体上消失。
            anchor.localScale = Vector3.one * CollapsedScale;
            severed.Add(part.kind);

            Transform socketParent = anchor.parent != null ? anchor.parent : visualRoot;
            var socket = new GameObject($"Stump_{part.kind}").transform;
            socket.SetParent(socketParent, true);
            socket.position = cutWorld;
            socket.rotation = worldRotation;
            sockets.Add(socket);

            Vector3 localOutward = Quaternion.Inverse(worldRotation) * outwardWorld;
            StartCoroutine(Bleed(socket, localOutward));

            return true;
        }

        private void SpawnDebris(ZombieSeveredLimb part, Transform anchor, Vector3 outwardWorld, in DamageInfo info)
        {
            var go = new GameObject($"Severed_{part.kind}");
            go.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            go.transform.localScale = anchor.lossyScale;

            go.AddComponent<MeshFilter>().sharedMesh = part.mesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = bodyMaterial != null ? bodyMaterial : skin != null ? skin.sharedMaterial : null;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", tint);
            block.SetColor("_BaseColor", tint);
            renderer.SetPropertyBlock(block);

            // 飞出去的残块也贴一张断面：断口一侧是红的一眼就能认出是被撕下来的
            if (part.capMesh != null)
            {
                var face = new GameObject("CutFace");
                face.transform.SetParent(go.transform, false);
                face.transform.localPosition = -part.cutLocalNormal * 0.002f;

                face.AddComponent<MeshFilter>().sharedMesh = part.capMesh;

                var faceRenderer = face.AddComponent<MeshRenderer>();
                faceRenderer.sharedMaterial = BloodEffects.FleshMaterial;
                faceRenderer.shadowCastingMode = ShadowCastingMode.Off;
                faceRenderer.receiveShadows = false;
            }

            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = part.mesh;
            collider.convex = true;

            var body = go.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.5f, part.mass);
            body.drag = 0.02f;
            body.angularDrag = 0.8f;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            Vector3 direction = info.Direction;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f)
            {
                direction = outwardWorld;
                direction.y = 0f;
            }

            direction = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector3.forward;

            body.velocity =
                direction * UnityEngine.Random.Range(settings.DebrisSpeedMin, settings.DebrisSpeedMax)
                + Vector3.up * UnityEngine.Random.Range(settings.DebrisUpSpeed * 0.7f, settings.DebrisUpSpeed * 1.2f);

            body.angularVelocity = UnityEngine.Random.insideUnitSphere * (settings.DebrisSpin * Mathf.Deg2Rad);

            go.AddComponent<SeveredDebris>();

            debris.Add(go);
        }

        private void SpawnCap(ZombieSeveredLimb part, Transform anchor, Vector3 worldScale)
        {
            if (part.capMesh == null) return;

            var go = new GameObject($"StumpCap_{part.kind}");
            go.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            go.transform.localScale = worldScale;

            go.AddComponent<MeshFilter>().sharedMesh = part.capMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = BloodEffects.FleshMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // 挂到上一级骨骼上：塌陷的是 anchor 自己，盖片要跟着还活着的身体走
            Transform parent = anchor.parent != null ? anchor.parent : visualRoot;
            if (parent != null) go.transform.SetParent(parent, true);
            caps.Add(go);
        }

        #endregion

        #region 断口出血

        private IEnumerator Bleed(Transform socket, Vector3 localOutward)
        {
            // 飙血档位调到「关」时断口不再出血，也不留血泊（肢体仍会断落）
            if (!GameplaySettings.BloodEnabled) yield break;

            float bloodScale = GameplaySettings.BloodScale;
            float elapsed = 0f;
            float accumulator = 0f;

            while (elapsed < settings.DripSeconds)
            {
                elapsed += Time.deltaTime;
                if (socket == null) yield break;

                float rate;
                if (elapsed < settings.SpraySeconds)
                {
                    rate = settings.SprayRateStart;
                }
                else if (elapsed < settings.BleedSeconds)
                {
                    rate = Mathf.Lerp(
                        settings.SprayRateStart,
                        settings.SprayRateEnd,
                        Mathf.InverseLerp(settings.SpraySeconds, settings.BleedSeconds, elapsed));
                }
                else
                {
                    rate = settings.DripRate;
                }

                accumulator += rate * bloodScale * Time.deltaTime;
                int count = Mathf.FloorToInt(accumulator);
                if (count > 0)
                {
                    accumulator -= count;
                    Vector3 direction = socket.rotation * localOutward;
                    BloodEffects.EmitJet(
                        socket.position,
                        direction,
                        Mathf.Min(count, 40),
                        settings.SpraySpeedMin,
                        settings.SpraySpeedMax,
                        settings.SpraySizeMin,
                        settings.SpraySizeMax);
                }

                // 一具尸体只留一滩血，多部位同时断时不会叠出好几滩
                if (!poolCreated && elapsed >= settings.PoolDelay)
                {
                    poolCreated = true;
                    SpawnPool(socket, localOutward);
                }

                yield return null;
            }
        }

        private void SpawnPool(Transform socket, Vector3 localOutward)
        {
            // 血泊落在尸体倒下的位置（把身体前倾的偏移算进去）
            Vector3 center = transform.position + fallDirection * 0.55f;
            Vector3 flow = socket.rotation * localOutward;
            if (!TryFindGround(center, out Vector3 ground)) ground = new Vector3(center.x, 0f, center.z);

            BloodEffects.SpawnPool(
                gameObject,
                ground,
                flow,
                settings.PoolRadius * Mathf.Clamp(GameplaySettings.BloodScale, 0.4f, 1.5f),
                settings.PoolGrowSeconds,
                settings.PoolStreakCount);
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];

        /// <summary>从断口向下找地面，跳过自身与已经落地的残块。</summary>
        private bool TryFindGround(Vector3 position, out Vector3 ground)
        {
            ground = default;

            int count = Physics.RaycastNonAlloc(
                position + Vector3.up * 0.5f,
                Vector3.down,
                GroundHits,
                position.y + 5f,
                ~0,
                QueryTriggerInteraction.Ignore);

            float lowest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.collider == null) continue;
                if (IsOwnCollider(hit.collider)) continue;
                if (hit.point.y >= position.y + 0.05f) continue;
                if (hit.point.y >= lowest) continue;

                lowest = hit.point.y;
                ground = hit.point;
                found = true;
            }

            return found;
        }

        private bool IsOwnCollider(Collider collider)
        {
            Transform target = collider.transform;
            if (target.IsChildOf(transform)) return true;

            for (int i = 0; i < debris.Count; i++)
            {
                if (debris[i] == null) continue;
                if (target.IsChildOf(debris[i].transform)) return true;
            }

            return false;
        }

        #endregion

        #region 缓存与清理

        /// <summary>
        /// 对象池复用：把上一具尸体造成的肢解全部还原——骨骼缩放复原、残块/盖片/断口销毁、
        /// 断肢状态清空。调用后这具模型和刚生成时一样，可以重新站起来。
        /// </summary>
        public void RestoreForReuse()
        {
            StopAllCoroutines();

            for (int i = 0; i < sockets.Count; i++)
            {
                if (sockets[i] == null) continue;
                // Destroy 延迟到帧末，先隐藏避免复用那一帧看到悬空的断口
                sockets[i].gameObject.SetActive(false);
                Destroy(sockets[i].gameObject);
            }
            sockets.Clear();

            for (int i = 0; i < caps.Count; i++)
            {
                if (caps[i] == null) continue;
                caps[i].SetActive(false);
                Destroy(caps[i]);
            }
            caps.Clear();

            for (int i = 0; i < debris.Count; i++)
            {
                if (debris[i] == null) continue;
                debris[i].SetActive(false);
                Destroy(debris[i]);
            }
            debris.Clear();

            foreach (KeyValuePair<string, Vector3> pair in restBoneScales)
            {
                if (bones.TryGetValue(pair.Key, out Transform bone) && bone != null)
                {
                    bone.localScale = pair.Value;
                }
            }

            severed.Clear();
            poolCreated = false;
            SeveredCount = 0;
        }

        /// <summary>肢解瞬间给一点镜头抖动，靠近相机时才有，远处的尸体不会干扰操作。</summary>
        private void ApplyShake()
        {
            if (shakeStrength <= 0f) return;

            if (shake == null) shake = UnityEngine.Object.FindObjectOfType<CameraShakeView>();
            if (shake == null) return;

            Camera camera = Camera.main;
            if (camera != null)
            {
                // 俯视相机本身离地 ~10m，用水平距离判断远近
                Vector3 offset = camera.transform.position - transform.position;
                offset.y = 0f;
                if (offset.magnitude > shakeMaxDistance) return;
            }

            shake.Shake(shakeStrength);
        }

        private void Cache()
        {
            if (cached) return;
            cached = true;

            if (visualRoot == null) visualRoot = transform;

            bones.Clear();
            restBoneScales.Clear();
            foreach (Transform bone in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (bones.ContainsKey(bone.name)) continue;

                bones[bone.name] = bone;
                restBoneScales[bone.name] = bone.localScale;
            }

            skin = visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin != null) bodyMaterial = skin.sharedMaterial;

            ZombieActor actor = GetComponent<ZombieActor>();
            if (actor != null && actor.Definition != null) tint = actor.Definition.Tint;
        }

        private Transform FindBone(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return null;
            Cache();

            return bones.TryGetValue(boneName, out Transform bone) ? bone : null;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < debris.Count; i++)
            {
                if (debris[i] != null) Destroy(debris[i]);
            }

            for (int i = 0; i < caps.Count; i++)
            {
                if (caps[i] != null) Destroy(caps[i]);
            }

            for (int i = 0; i < sockets.Count; i++)
            {
                if (sockets[i] != null) Destroy(sockets[i].gameObject);
            }

            debris.Clear();
            caps.Clear();
            sockets.Clear();
        }

        #endregion
    }
}
