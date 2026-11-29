using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 玩家死亡布娃娃：死亡瞬间在骨架的关键骨骼上补 <see cref="Rigidbody"/>、碰撞体与关节，
    /// 之后倒地过程完全由 PhysX 模拟（不再有手工关键帧）。
    ///
    /// 只覆盖有蒙皮权重的骨骼：Hips（根/盆骨）、Chest（躯干）、Head、左右上下臂、左右上下腿。
    /// 肩/颈/脊柱/手/脚没有顶点权重，作为普通子变换跟随物理父骨，不会拉扯蒙皮。
    /// 肘与膝用 <see cref="HingeJoint"/> 限定只能向一个方向弯曲，其余用 <see cref="CharacterJoint"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerRagdoll : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("承载骨架的视觉根节点；留空自动查找名为 Visual 的子物体")]
        [SerializeField] private Transform visualRoot;

        [Header("物理")]
        [Tooltip("整体质量（按各段体积分配，仅用于手感）")]
        [SerializeField, Min(10f)] private float totalMass = 63f;
        [Tooltip("死亡瞬间朝伤害方向的初速度（米/秒）")]
        [SerializeField, Min(0f)] private float knockSpeed = 1.3f;
        [Tooltip("撞击地面时的相对速度阈值，用于触发闷响")]
        [SerializeField, Min(0f)] private float impactVelocityThreshold = 0.6f;

        private const string ChestBoneName = "Chest";

        private readonly List<RagdollBody> bodies = new List<RagdollBody>();
        private RagdollBody chestBody;
        private bool active;
        private bool impactReported;

        /// <summary>布娃娃是否正在模拟。</summary>
        public bool IsActive => active;

        /// <summary>躯干第一次砸到地面时触发，参数为相对速度。</summary>
        public event Action<float> Impact;

        private sealed class RagdollBody
        {
            public string Name;
            public Transform Bone;
            public Rigidbody Body;
            public Collider Collider;
        }

        private enum JointKind
        {
            Ball = 0,
            Hinge = 1,
        }

        private sealed class BoneSpec
        {
            public string Name;
            public string ParentName;
            public float MassShare;
            public Vector3 BoxSize;
            public float BoxCenterY;
            public float CapsuleRadius;
            public float CapsuleLength;
            public JointKind Joint;
            public float TwistDegrees;
            public float Swing1Degrees;
            public float Swing2Degrees;
        }

        // 质量份额按骨段粗略分配（总质量由 totalMass 归一化）
        private static readonly BoneSpec[] Specs =
        {
            new BoneSpec
            {
                Name = "Hips", ParentName = null, MassShare = 0.16f,
                BoxSize = new Vector3(0.26f, 0.20f, 0.22f), BoxCenterY = 0.04f,
            },
            new BoneSpec
            {
                Name = "Chest", ParentName = "Hips", MassShare = 0.26f,
                BoxSize = new Vector3(0.34f, 0.48f, 0.24f), BoxCenterY = 0.24f,
                Joint = JointKind.Ball, TwistDegrees = 25f, Swing1Degrees = 45f, Swing2Degrees = 45f,
            },
            new BoneSpec
            {
                Name = "Head", ParentName = "Chest", MassShare = 0.08f,
                BoxSize = new Vector3(0.30f, 0.30f, 0.30f), BoxCenterY = 0.15f,
                Joint = JointKind.Ball, TwistDegrees = 45f, Swing1Degrees = 55f, Swing2Degrees = 45f,
            },
            new BoneSpec
            {
                Name = "LeftUpperArm", ParentName = "Chest", MassShare = 0.05f,
                CapsuleRadius = 0.052f, CapsuleLength = 0.338f,
                Joint = JointKind.Ball, TwistDegrees = 40f, Swing1Degrees = 110f, Swing2Degrees = 60f,
            },
            new BoneSpec
            {
                Name = "RightUpperArm", ParentName = "Chest", MassShare = 0.05f,
                CapsuleRadius = 0.052f, CapsuleLength = 0.338f,
                Joint = JointKind.Ball, TwistDegrees = 40f, Swing1Degrees = 110f, Swing2Degrees = 60f,
            },
            new BoneSpec
            {
                Name = "LeftLowerArm", ParentName = "LeftUpperArm", MassShare = 0.035f,
                CapsuleRadius = 0.046f, CapsuleLength = 0.225f,
                Joint = JointKind.Hinge,
            },
            new BoneSpec
            {
                Name = "RightLowerArm", ParentName = "RightUpperArm", MassShare = 0.035f,
                CapsuleRadius = 0.046f, CapsuleLength = 0.225f,
                Joint = JointKind.Hinge,
            },
            new BoneSpec
            {
                Name = "LeftUpperLeg", ParentName = "Hips", MassShare = 0.11f,
                CapsuleRadius = 0.072f, CapsuleLength = 0.338f,
                Joint = JointKind.Ball, TwistDegrees = 30f, Swing1Degrees = 95f, Swing2Degrees = 45f,
            },
            new BoneSpec
            {
                Name = "RightUpperLeg", ParentName = "Hips", MassShare = 0.11f,
                CapsuleRadius = 0.072f, CapsuleLength = 0.338f,
                Joint = JointKind.Ball, TwistDegrees = 30f, Swing1Degrees = 95f, Swing2Degrees = 45f,
            },
            new BoneSpec
            {
                Name = "LeftLowerLeg", ParentName = "LeftUpperLeg", MassShare = 0.055f,
                CapsuleRadius = 0.062f, CapsuleLength = 0.225f,
                Joint = JointKind.Hinge,
            },
            new BoneSpec
            {
                Name = "RightLowerLeg", ParentName = "RightUpperLeg", MassShare = 0.055f,
                CapsuleRadius = 0.062f, CapsuleLength = 0.225f,
                Joint = JointKind.Hinge,
            },
        };

        private void Awake()
        {
            if (visualRoot == null) visualRoot = transform.Find("Visual");
        }

        /// <summary>
        /// 构建并启动布娃娃。<paramref name="knockDirection"/> 为伤害传播方向（世界空间水平向量），
        /// 用于给尸体一个朝远离枪口的初速度。返回 false 表示缺骨、无法构建，调用方应回退到程序化倒地。
        /// </summary>
        public bool Begin(Vector3 knockDirection, Collider playerCollider)
        {
            if (active) return true;
            if (visualRoot == null) visualRoot = transform.Find("Visual");
            if (visualRoot == null) return false;

            var lookup = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!lookup.ContainsKey(t.name)) lookup.Add(t.name, t);
            }

            if (!lookup.TryGetValue("Hips", out Transform hips) || !lookup.TryGetValue(ChestBoneName, out Transform chest))
            {
                return false;
            }

            float totalShare = 0f;
            foreach (BoneSpec spec in Specs) totalShare += spec.MassShare;
            if (totalShare <= 0f) return false;

            // 1) 刚体与碰撞体
            foreach (BoneSpec spec in Specs)
            {
                if (!lookup.TryGetValue(spec.Name, out Transform bone)) continue;

                RagdollBody body = CreateBody(spec, bone, totalMass * (spec.MassShare / totalShare));
                if (body == null) continue;

                bodies.Add(body);
                if (body.Name == ChestBoneName) chestBody = body;
            }

            if (bodies.Count < 6)
            {
                DestroyBodies();
                return false;
            }

            // 2) 关节（子骨连到最近的、已参战的父骨）
            for (int i = 0; i < bodies.Count; i++)
            {
                RagdollBody child = bodies[i];
                BoneSpec spec = FindSpec(child.Name);
                if (spec == null || string.IsNullOrEmpty(spec.ParentName)) continue;

                RagdollBody parent = FindBody(spec.ParentName);
                if (parent == null) continue;

                CreateJoint(child, parent, spec);
            }

            // 3) 布娃娃内部互相不碰撞（避免初始姿势重叠把尸体弹飞），只和世界碰撞
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Collider == null) continue;
                for (int j = i + 1; j < bodies.Count; j++)
                {
                    if (bodies[j].Collider == null) continue;
                    Physics.IgnoreCollision(bodies[i].Collider, bodies[j].Collider, true);
                }

                if (playerCollider != null)
                {
                    Physics.IgnoreCollision(bodies[i].Collider, playerCollider, true);
                }
            }

            // 4) 初速度：上半身比髋部走得更快，配合绕「向前倒下」轴的自转，尸体才会真正扑出去，
            //    否则只会在原地跪伏成一团。
            Vector3 direction = knockDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
            direction.Normalize();

            Vector3 tipAxis = Vector3.Cross(Vector3.up, direction);
            if (tipAxis.sqrMagnitude < 1e-6f) tipAxis = Vector3.right;
            tipAxis.Normalize();

            float hipsHeight = FindBody("Hips") != null ? FindBody("Hips").Bone.position.y : 0.7f;
            for (int i = 0; i < bodies.Count; i++)
            {
                RagdollBody entry = bodies[i];
                Rigidbody body = entry.Body;

                float aboveHips = Mathf.Clamp01(Mathf.Max(0f, entry.Bone.position.y - hipsHeight) / 0.9f);
                float speedScale = 0.55f + aboveHips * 1.35f;

                body.velocity = direction * (knockSpeed * speedScale)
                                + Vector3.up * 0.12f
                                + UnityEngine.Random.insideUnitSphere * 0.18f;
                body.angularVelocity = tipAxis * (1.4f * speedScale)
                                       + UnityEngine.Random.insideUnitSphere * 1.2f;
            }

            active = true;
            impactReported = false;
            return true;
        }

        private void Update()
        {
            if (!active || impactReported || chestBody == null) return;

            // 躯干高度落到接近地面且竖直速度足够时触发落地闷响
            float height = chestBody.Bone.position.y;
            float vertical = chestBody.Body != null ? Mathf.Abs(chestBody.Body.velocity.y) : 0f;
            if (height < 0.55f && vertical >= impactVelocityThreshold)
            {
                impactReported = true;
                Impact?.Invoke(vertical);
            }
        }

        private RagdollBody CreateBody(BoneSpec spec, Transform bone, float mass)
        {
            // 不允许同一根骨重复构建（异常情况下不炸）
            if (FindBody(spec.Name) != null) return null;

            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.1f, mass);
            body.drag = 0.02f;
            body.angularDrag = 0.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.maxDepenetrationVelocity = 1.5f;
            body.sleepThreshold = 0.05f;

            Collider collider;
            if (spec.CapsuleRadius > 0f)
            {
                var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                capsule.direction = 1; // 骨骼本地 +Y 是长度轴
                capsule.radius = spec.CapsuleRadius;
                capsule.height = Mathf.Max(spec.CapsuleLength, spec.CapsuleRadius * 2.1f);
                capsule.center = new Vector3(0f, spec.CapsuleLength * 0.5f, 0f);
                collider = capsule;
            }
            else
            {
                var box = bone.gameObject.AddComponent<BoxCollider>();
                box.size = spec.BoxSize;
                box.center = new Vector3(0f, spec.BoxCenterY, 0f);
                collider = box;
            }

            return new RagdollBody { Name = spec.Name, Bone = bone, Body = body, Collider = collider };
        }

        private void CreateJoint(RagdollBody child, RagdollBody parent, BoneSpec spec)
        {
            Vector3 connectedAnchor = parent.Bone.InverseTransformPoint(child.Bone.position);

            if (spec.Joint == JointKind.Hinge)
            {
                var hinge = child.Bone.gameObject.AddComponent<HingeJoint>();
                hinge.connectedBody = parent.Body;
                hinge.autoConfigureConnectedAnchor = false;
                hinge.anchor = Vector3.zero;
                hinge.connectedAnchor = connectedAnchor;
                hinge.axis = ResolveHingeAxis(child, spec);

                JointLimits limits = hinge.limits;
                limits.min = -12f;
                limits.max = 145f;
                hinge.limits = limits;
                hinge.useLimits = true;
                return;
            }

            var joint = child.Bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent.Body;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = connectedAnchor;
            joint.axis = Vector3.up;
            joint.swingAxis = Vector3.right;

            SoftJointLimit twistLow = joint.lowTwistLimit;
            twistLow.limit = -spec.TwistDegrees;
            joint.lowTwistLimit = twistLow;

            SoftJointLimit twistHigh = joint.highTwistLimit;
            twistHigh.limit = spec.TwistDegrees;
            joint.highTwistLimit = twistHigh;

            SoftJointLimit swing1 = joint.swing1Limit;
            swing1.limit = spec.Swing1Degrees;
            joint.swing1Limit = swing1;

            SoftJointLimit swing2 = joint.swing2Limit;
            swing2.limit = spec.Swing2Degrees;
            joint.swing2Limit = swing2;

            joint.enableProjection = true;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 35f;
        }

        /// <summary>
        /// 铰链轴向：肘/膝只允许朝生理方向弯。手臂用当前姿势的弯曲平面求轴（叉乘即屈曲轴），
        /// 腿在站立时几乎伸直、平面退化，按「小腿向后」直接取角色右向。
        /// </summary>
        private Vector3 ResolveHingeAxis(RagdollBody child, BoneSpec spec)
        {
            bool isLeg = spec.Name.EndsWith("LowerLeg", StringComparison.Ordinal);
            Vector3 worldAxis;

            if (isLeg)
            {
                worldAxis = visualRoot != null ? visualRoot.right : Vector3.right;
            }
            else
            {
                string upperName = spec.ParentName;
                string handName = spec.Name.Replace("LowerArm", "Hand");
                Transform upper = FindBone(upperName);
                Transform hand = FindBone(handName);

                if (upper != null && hand != null)
                {
                    Vector3 upperDirection = (child.Bone.position - upper.position).normalized;
                    Vector3 lowerDirection = (hand.position - child.Bone.position).normalized;
                    worldAxis = Vector3.Cross(upperDirection, lowerDirection);
                }
                else
                {
                    worldAxis = Vector3.zero;
                }

                // 手臂伸直时叉乘退化：肘关节朝前弯，用 -右向兜底
                if (worldAxis.sqrMagnitude < 0.02f)
                {
                    worldAxis = visualRoot != null ? -visualRoot.right : Vector3.left;
                }
            }

            worldAxis.Normalize();
            Vector3 localAxis = child.Bone.InverseTransformDirection(worldAxis);
            return localAxis.sqrMagnitude > 1e-6f ? localAxis.normalized : Vector3.forward;
        }

        private Transform FindBone(string name)
        {
            if (string.IsNullOrEmpty(name) || visualRoot == null) return null;

            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }

        private RagdollBody FindBody(string name)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Name == name) return bodies[i];
            }
            return null;
        }

        private static BoneSpec FindSpec(string name)
        {
            for (int i = 0; i < Specs.Length; i++)
            {
                if (Specs[i].Name == name) return Specs[i];
            }
            return null;
        }

        private void OnDestroy()
        {
            DestroyBodies();
        }

        private void DestroyBodies()
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                RagdollBody body = bodies[i];
                if (body.Bone == null) continue;

                if (body.Body != null) Destroy(body.Body);
                if (body.Collider != null) Destroy(body.Collider);

                Joint joint = body.Bone.GetComponent<Joint>();
                if (joint != null) Destroy(joint);
            }

            bodies.Clear();
            chestBody = null;
            active = false;
        }
    }
}
