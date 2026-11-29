using TopDown.Core;
using TopDown.Environment;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.View
{
    /// <summary>
    /// 角色整个身体被摄像机与身体之间的小物件（车辆、集装箱、树木、铁丝网等）挡住时，
    /// 在头顶显示一个上下浮动的三角形箭头作为位置提示：玩家绿色、敌人红色。
    /// 任意采样点还能看见就不显示；已经淡出成半透明的建筑不算遮挡。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OcclusionIndicator : MonoBehaviour
    {
        [Header("遮挡检测")]
        [Tooltip("视线检测间隔（秒）")]
        [SerializeField, Min(0.01f)] private float checkInterval = 0.05f;
        [Tooltip("头部采样点高度（米，相对角色根节点）")]
        [SerializeField, Min(0f)] private float sampleHeadHeight = 1.62f;
        [Tooltip("胸口采样点高度（米）")]
        [SerializeField, Min(0f)] private float sampleChestHeight = 1.05f;
        [Tooltip("脚部采样点高度（米）")]
        [SerializeField, Min(0f)] private float sampleFootHeight = 0.35f;
        [Tooltip("左右肩采样点的横向半宽（米）；五个点全部被挡才显示箭头")]
        [SerializeField, Min(0f)] private float sampleHalfWidth = 0.22f;
        [Tooltip("命中点至少比角色近这么多才认为被挡住，避免把角色自己的胶囊算进去")]
        [SerializeField, Min(0f)] private float minOccluderGap = 0.3f;
        [Tooltip("相机与角色的距离超过该值就不检测，0 表示不限制（敌人多时用来省开销）")]
        [SerializeField, Min(0f)] private float maxCheckDistance = 0f;
        [Tooltip("死亡后不再显示箭头（敌人用，避免尸体泄露信息）")]
        [SerializeField] private bool hideWhenDead;

        [Header("箭头")]
        [SerializeField] private Shader arrowShader;
        [SerializeField] private Color arrowColor = new Color(0.25f, 1f, 0.4f, 1f);
        [Tooltip("箭头基准高度（米，相对角色根节点）")]
        [SerializeField, Min(0f)] private float arrowHeight = 2.12f;
        [Tooltip("三角形宽度（米），高度同宽")]
        [SerializeField, Min(0.01f)] private float arrowSize = 0.42f;
        [Tooltip("上下浮动幅度（米）")]
        [SerializeField, Min(0f)] private float bobAmplitude = 0.22f;
        [Tooltip("上下浮动速度（弧度/秒）")]
        [SerializeField, Min(0f)] private float bobSpeed = 1.8f;

        private readonly RaycastHit[] hits = new RaycastHit[24];

        private IDamageable damageable;
        private Transform arrow;
        private MeshRenderer arrowRenderer;
        private Material arrowMaterial;
        private Mesh arrowMesh;
        private float bobPhase;
        private bool occluded;
        private float timer;

        /// <summary>当前是否正显示头顶箭头。</summary>
        public bool IsOccluded => occluded;

        private void Awake()
        {
            damageable = GetComponentInParent<IDamageable>(true);
            bobPhase = Random.value * Mathf.PI * 2f;
            BuildArrow();
        }

        private void OnEnable()
        {
            timer = Random.value * Mathf.Max(0.01f, checkInterval);
        }

        private void OnDisable()
        {
            if (!occluded) return;

            occluded = false;
            SetArrowVisible(false);
        }

        private void OnDestroy()
        {
            if (arrowMesh != null) Destroy(arrowMesh);
            if (arrowMaterial != null) Destroy(arrowMaterial);
        }

        private void LateUpdate()
        {
            timer -= Time.unscaledDeltaTime;
            if (timer <= 0f)
            {
                timer = Mathf.Max(0.01f, checkInterval);
                SetOccluded(EvaluateOcclusion());
            }

            if (occluded) UpdateArrow();
        }

        private void SetOccluded(bool value)
        {
            if (occluded == value) return;
            occluded = value;
            SetArrowVisible(occluded);
        }

        private void SetArrowVisible(bool value)
        {
            if (arrow != null && arrow.gameObject.activeSelf != value) arrow.gameObject.SetActive(value);
        }

        private void UpdateArrow()
        {
            if (arrow == null) return;

            Camera camera = Camera.main;
            float bob = Mathf.Sin(Time.unscaledTime * bobSpeed + bobPhase) * bobAmplitude;
            arrow.position = transform.position + Vector3.up * (arrowHeight + bob);

            // 面片与屏幕平行，三角形始终指向屏幕上方
            arrow.rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
        }

        /// <summary>
        /// 头、胸、脚与左右肩五个点全部被挡住才认为「整个身体都被遮住」，
        /// 只要有一点还能看见（例如只露出头或脚），就不显示箭头。
        /// </summary>
        private bool EvaluateOcclusion()
        {
            if (hideWhenDead && damageable != null && damageable.IsDead) return false;

            Camera camera = Camera.main;
            if (camera == null) return false;

            Vector3 from = camera.transform.position;
            Vector3 origin = transform.position;
            Vector3 right = transform.right;
            float chest = Mathf.Max(0.1f, sampleChestHeight);

            Vector3 chestPoint = origin + Vector3.up * chest;
            if ((chestPoint - from).sqrMagnitude < 0.04f) return false;
            if (maxCheckDistance > 0.01f && (chestPoint - from).magnitude > maxCheckDistance) return false;

            if (!IsPointBlocked(from, origin + Vector3.up * sampleHeadHeight)) return false;
            if (!IsPointBlocked(from, chestPoint)) return false;
            if (!IsPointBlocked(from, origin + Vector3.up * sampleFootHeight)) return false;
            if (!IsPointBlocked(from, origin + right * sampleHalfWidth + Vector3.up * (chest * 0.7f))) return false;
            if (!IsPointBlocked(from, origin - right * sampleHalfWidth + Vector3.up * (chest * 0.7f))) return false;

            return true;
        }

        private bool IsPointBlocked(Vector3 from, Vector3 point)
        {
            Vector3 delta = point - from;
            float distance = delta.magnitude;
            if (distance < 0.2f) return false;

            float maxDistance = distance - Mathf.Max(0.05f, minOccluderGap);
            if (maxDistance <= 0f) return false;

            int count = Physics.RaycastNonAlloc(
                from, delta / distance, hits, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null || collider.transform.IsChildOf(transform)) continue;
                if (IsSeeThrough(collider)) continue;

                return true;
            }

            return false;
        }

        /// <summary>已经淡出成半透明的建筑在画面上能看到角色，不算遮挡。</summary>
        private static bool IsSeeThrough(Collider collider)
        {
            BuildingOcclusionFader fader = collider.GetComponentInParent<BuildingOcclusionFader>();
            return fader != null && fader.IsOccluded;
        }

        private void BuildArrow()
        {
            var go = new GameObject("OcclusionArrow");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;

            arrowMesh = CreateTriangleMesh(arrowSize);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = arrowMesh;

            arrowRenderer = go.AddComponent<MeshRenderer>();
            arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            arrowRenderer.receiveShadows = false;

            arrowMaterial = CreateArrowMaterial();
            arrowRenderer.sharedMaterial = arrowMaterial;

            arrow = go.transform;
            arrow.gameObject.SetActive(false);
        }

        private Material CreateArrowMaterial()
        {
            Shader shader = arrowShader != null ? arrowShader : Shader.Find("TopDown/OcclusionArrow");
            if (shader == null)
            {
                Debug.LogWarning($"[{nameof(OcclusionIndicator)}] 找不到箭头着色器，遮挡提示已禁用。", this);
                return null;
            }

            var material = new Material(shader)
            {
                name = "OcclusionArrow (Runtime)",
                hideFlags = HideFlags.DontSave
            };

            material.SetColor("_Color", arrowColor);
            return material;
        }

        /// <summary>尖角朝下的等腰三角形（指向角色头顶），宽度与高度同为 size，原点在尖端。</summary>
        private static Mesh CreateTriangleMesh(float size)
        {
            float half = size * 0.5f;
            var mesh = new Mesh
            {
                name = "OcclusionArrow",
                hideFlags = HideFlags.DontSave
            };

            mesh.vertices = new[]
            {
                new Vector3(-half, size, 0f),
                new Vector3(half, size, 0f),
                new Vector3(0f, 0f, 0f)
            };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
