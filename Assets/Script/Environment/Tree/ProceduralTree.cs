using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>
    /// 一棵程序化树：按树种 + 种子 + 尺寸参数现场生成低多边形网格（无贴图，颜色写在顶点色里）。
    /// 网格标记为 DontSave，不随场景序列化，加载/重载时按同一份参数重建，所以场景不会因为树多而膨胀。
    /// 树干带一根胶囊碰撞体，挡角色也挡子弹。
    /// 菜单：TopDown/植被/树木绘制工具
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralTree : MonoBehaviour
    {
        public const string MaterialFolder = "Assets/Art/Trees";
        public const string BarkMaterialName = "TreeBark";
        public const string FoliageMaterialName = "TreeFoliage";
        public const string VisualObjectName = "Visual";

        [Header("形态")]
        [Tooltip("树种：阔叶/针叶/枯树/棕榈/灌木")]
        [SerializeField] private TreeKind kind = TreeKind.Broadleaf;

        [Tooltip("随机种子：换一个就得到另一棵树")]
        [SerializeField] private int seed = 2026;

        [Tooltip("总高（米），从地面到树梢")]
        [SerializeField, Range(0.2f, 20f)] private float height = 7f;

        [Tooltip("树干根部半径（米），0 = 按树高自动")]
        [SerializeField, Range(0f, 1.2f)] private float trunkRadius;

        [Tooltip("冠幅倍率")]
        [SerializeField, Range(0.3f, 2f)] private float canopyScale = 1f;

        [Tooltip("枝叶密度倍率")]
        [SerializeField, Range(0.3f, 1.6f)] private float foliageDensity = 1f;

        [Tooltip("主干倾斜程度（0 = 笔直）")]
        [SerializeField, Range(0f, 1f)] private float trunkLean = 0.5f;

        [Header("配色")]
        [Tooltip("树皮颜色：直接写进顶点色，不会产生材质副本")]
        [SerializeField] private Color barkColor = new Color(0.3f, 0.247f, 0.2f, 1f);

        [Tooltip("叶片颜色（枯树不用）")]
        [SerializeField] private Color leafColor = new Color(0.238f, 0.42f, 0.16f, 1f);

        [Header("材质")]
        [SerializeField] private Material barkMaterial;
        [SerializeField] private Material foliageMaterial;

        [Header("碰撞与生成")]
        [Tooltip("为树干生成胶囊碰撞体（挡角色、挡子弹）")]
        [SerializeField] private bool buildCollider = true;

        [Tooltip("碰撞半径相对树干半径的倍率：默认 2.6 倍，正好到阔叶树板根外沿")]
        [SerializeField, Range(0.8f, 4f)] private float colliderRadiusScale = 2.6f;

        [Tooltip("编辑期改参数后自动重建")]
        [SerializeField] private bool autoRebuild = true;

        private MeshFilter filter;
        private MeshRenderer meshRenderer;
        private CapsuleCollider capsule;
        private Mesh ownedMesh;
        private TreeMeshData data;

        #region 对外属性

        public TreeKind Kind => kind;
        public int Seed => seed;
        public float Height => height;
        public float CanopyScale => canopyScale;
        public float TrunkLean => trunkLean;
        public Color BarkColor => barkColor;
        public Color LeafColor => leafColor;

        public float TrunkHeight => data != null ? data.TrunkHeight : 0f;

        #endregion

        #region 参数

        /// <summary>一次性套用生成参数（绘制工具用）。</summary>
        public void Apply(in TreeBuildSettings settings)
        {
            kind = settings.kind;
            seed = settings.seed;
            height = Mathf.Clamp(settings.height, 0.2f, 20f);
            trunkRadius = Mathf.Max(0f, settings.trunkRadius);
            canopyScale = Mathf.Clamp(settings.canopyScale, 0.3f, 2f);
            foliageDensity = Mathf.Clamp(settings.foliageDensity, 0.3f, 1.6f);
            trunkLean = Mathf.Clamp01(settings.trunkLean);
            barkColor = settings.barkColor;
            leafColor = settings.leafColor;
        }

        /// <summary>换树种，并把配色重置成该树种的默认值。</summary>
        public void SetKind(TreeKind value)
        {
            kind = value;
            barkColor = TreeDefaults.BarkColor(value);
            leafColor = TreeDefaults.LeafColor(value);

            Vector2 range = TreeDefaults.HeightRange(value);
            height = Mathf.Clamp(height, range.x * 0.75f, range.y * 1.25f);
            Rebuild();
        }

        /// <summary>换一棵树（保持树种与尺寸，只换形态随机）。</summary>
        [ContextMenu("树木/换一棵")]
        public void RandomizeShape()
        {
            seed = Random.Range(1, 999999);
            Rebuild();
        }

        #endregion

        #region 重建

        [ContextMenu("树木/重建")]
        public void Rebuild()
        {
            EnsureMaterials();
            EnsureVisual();

            var settings = new TreeBuildSettings
            {
                kind = kind,
                seed = seed,
                height = Mathf.Max(0.2f, height),
                trunkRadius = trunkRadius > 0.001f
                    ? trunkRadius
                    : TreeDefaults.AutoTrunkRadius(kind, height),
                canopyScale = canopyScale,
                foliageDensity = foliageDensity,
                trunkLean = trunkLean,
                barkColor = barkColor,
                leafColor = leafColor,
            };

            data ??= new TreeMeshData();
            TreeMeshBuilder.Build(settings, data);

            if (ownedMesh == null)
            {
                ownedMesh = new Mesh
                {
                    name = $"{name}_Mesh",
                    hideFlags = HideFlags.DontSave,
                };
            }

            data.ApplyTo(ownedMesh);

            filter.sharedMesh = ownedMesh;
            meshRenderer.sharedMaterials = new[] { barkMaterial, foliageMaterial };
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            meshRenderer.receiveShadows = true;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            UpdateCollider();
        }

        private void UpdateCollider()
        {
            if (!buildCollider)
            {
                if (capsule != null) DestroySafely(capsule);
                capsule = null;
                return;
            }

            if (capsule == null) capsule = GetComponent<CapsuleCollider>();
            if (capsule == null)
            {
                capsule = gameObject.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
            }

            float visualRadius = Mathf.Max(0.02f, data != null ? data.TrunkRadius : 0f);
            float trunkHeight = Mathf.Max(0.2f, data != null ? data.TrunkHeight : 0f);

            capsule.direction = 1;
            capsule.isTrigger = false;
            capsule.radius = visualRadius * colliderRadiusScale;
            capsule.height = Mathf.Max(trunkHeight, capsule.radius * 2f + 0.05f);
            capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
        }

        private void EnsureVisual()
        {
            if (filter != null && meshRenderer != null) return;

            Transform visual = transform.Find(VisualObjectName);
            if (visual == null)
            {
                var visualObject = new GameObject(VisualObjectName);
                visual = visualObject.transform;
                visual.SetParent(transform, false);
            }

            filter = visual.GetComponent<MeshFilter>();
            if (filter == null) filter = visual.gameObject.AddComponent<MeshFilter>();

            meshRenderer = visual.GetComponent<MeshRenderer>();
            if (meshRenderer == null) meshRenderer = visual.gameObject.AddComponent<MeshRenderer>();
        }

        #endregion

        #region 材质

        private void EnsureMaterials()
        {
            if (barkMaterial == null) barkMaterial = LoadMaterial(BarkMaterialName);
            if (foliageMaterial == null) foliageMaterial = LoadMaterial(FoliageMaterialName);

            if (barkMaterial != null && foliageMaterial != null) return;

            // 材质资产还没生成时兜底：用同一个着色器现场建一份，标记 DontSave 避免写进场景
            Shader shader = Shader.Find("TopDown/TreeSurface");
            if (shader == null) shader = Shader.Find("Standard");

            if (barkMaterial == null)
            {
                barkMaterial = new Material(shader) { name = "TreeBark (Runtime)", hideFlags = HideFlags.DontSave };
                if (barkMaterial.HasProperty("_Glossiness")) barkMaterial.SetFloat("_Glossiness", 0.06f);
            }

            if (foliageMaterial == null)
            {
                foliageMaterial = new Material(shader) { name = "TreeFoliage (Runtime)", hideFlags = HideFlags.DontSave };
                if (foliageMaterial.HasProperty("_Glossiness")) foliageMaterial.SetFloat("_Glossiness", 0.13f);
            }
        }

        private static Material LoadMaterial(string materialName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{materialName}.mat");
#else
            return null;
#endif
        }

        #endregion

        #region 生命周期

        private void OnEnable()
        {
            // 网格是 DontSave 的，重载场景/重编译脚本后是空的，按同一份参数重建即可
            if (filter == null || filter.sharedMesh == null) Rebuild();
        }

        private void OnDestroy()
        {
            if (ownedMesh == null) return;

            if (Application.isPlaying) Destroy(ownedMesh);
            else DestroyImmediate(ownedMesh);

            ownedMesh = null;
        }

        private void Reset()
        {
            barkColor = TreeDefaults.BarkColor(kind);
            leafColor = TreeDefaults.LeafColor(kind);
            trunkRadius = 0f;

            Vector2 range = TreeDefaults.HeightRange(kind);
            height = Mathf.Lerp(range.x, range.y, 0.5f);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                Rebuild();
            };
#endif
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;

            UnityEditor.EditorApplication.delayCall -= DelayedRebuild;
            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

#if UNITY_EDITOR
        private void DelayedRebuild()
        {
            if (this == null || !autoRebuild || Application.isPlaying) return;

            UnityEditor.EditorUtility.SetDirty(this);
            Rebuild();
        }
#endif

        #endregion

        #region 工厂

        /// <summary>在指定位置生成一棵树并立即建好网格（撤销登记由调用方负责）。</summary>
        public static ProceduralTree Create(
            string objectName,
            Transform parent,
            Vector3 worldPosition,
            Quaternion rotation,
            in TreeBuildSettings settings)
        {
            var treeObject = new GameObject(objectName);
            if (parent != null) treeObject.transform.SetParent(parent, true);
            treeObject.transform.SetPositionAndRotation(worldPosition, rotation);

            var tree = treeObject.AddComponent<ProceduralTree>();
            tree.Apply(settings);
            tree.Rebuild();
            return tree;
        }

        #endregion

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
