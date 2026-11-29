using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 在 Scene 视图里用鼠标种树：左键点一下地面，就在那个位置长出一棵随机形态的树。
    /// 树种可选「随机」或指定某一种，高度/冠幅/粗细可整体缩放，落点自动贴合鼠标下方的碰撞体
    /// （地面、道路、平台都算），朝向与尺寸默认随机。
    /// 菜单：TopDown/植被/树木绘制工具
    /// </summary>
    public sealed class TreeDrawTool : EditorWindow
    {
        private const string ContainerName = "Trees";
        private const float RayLength = 2000f;

        private static readonly string[] ModeLabels = { "随机", "阔叶", "针叶", "枯树", "棕榈", "灌木" };

        private static TreeDrawTool window;

        private static bool drawing = true;
        private static int modeIndex;
        private static float heightScale = 1f;
        private static float canopyScale = 1f;
        private static float trunkThickness = 1f;
        private static bool randomRotation = true;
        private static bool randomSize = true;
        private static float groundSink = 0.03f;
        private static int placedCount;

        [MenuItem("TopDown/植被/树木绘制工具")]
        private static void Open()
        {
            window = GetWindow<TreeDrawTool>("树木绘制");
            window.minSize = new Vector2(340f, 380f);
            window.Show();
        }

        private void OnEnable()
        {
            window = this;
            SceneView.duringSceneGui += OnSceneGui;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            Undo.undoRedoPerformed -= OnUndoRedo;
            if (window == this) window = null;
        }

        #region 窗口 UI

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "在 Scene 视图里点一下就种一棵树：\n" +
                "· 左键点击地面（道路、平台、建筑顶面同样生效）→ 在该位置生成一棵\n" +
                "· 按住 Alt 拖动仍是旋转视角，不会误种\n" +
                "· 落点自动贴到鼠标下方的碰撞体表面，默认随机朝向与尺寸\n" +
                "· 想改某一棵：在 Hierarchy 里选中它，改参数或用右键菜单「树木/换一棵」",
                MessageType.Info);

            if (!TreeAssetBuilder.MaterialsExist())
            {
                EditorGUILayout.HelpBox("树木材质还没生成（树会退化成纯色兜底材质）。", MessageType.Warning);
                if (GUILayout.Button("生成树木材质", GUILayout.Height(26f))) TreeAssetBuilder.BuildAll();
            }

            bool newDrawing = EditorGUILayout.ToggleLeft("启用绘制（左键种树）", drawing);
            if (newDrawing != drawing)
            {
                drawing = newDrawing;
                SceneView.RepaintAll();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("树种", EditorStyles.boldLabel);
            modeIndex = GUILayout.Toolbar(modeIndex, ModeLabels, GUILayout.Height(24f),
                GUILayout.Width(position.width - 16f));

            if (modeIndex == 0)
            {
                EditorGUILayout.LabelField(" ", "每次点击从五种树里随机挑一种", EditorStyles.miniLabel);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("尺寸", EditorStyles.boldLabel);
            heightScale = EditorGUILayout.Slider("高度倍率", heightScale, 0.5f, 1.6f);
            canopyScale = EditorGUILayout.Slider("冠幅倍率", canopyScale, 0.6f, 1.5f);
            trunkThickness = EditorGUILayout.Slider("树干粗细", trunkThickness, 0.7f, 1.5f);

            EditorGUILayout.Space();
            randomRotation = EditorGUILayout.Toggle("随机朝向", randomRotation);
            randomSize = EditorGUILayout.Toggle("尺寸再随机浮动 ±10%", randomSize);
            groundSink = EditorGUILayout.Slider("下沉量（米）", groundSink, 0f, 0.2f);

            EditorGUILayout.Space();
            int existing = CountTreesInScene();
            EditorGUILayout.LabelField("场景中的树", existing.ToString());
            EditorGUILayout.LabelField("本次已种", placedCount.ToString());

            EditorGUILayout.Space();
            if (GUILayout.Button("重建场景中所有树", GUILayout.Height(26f)))
            {
                RebuildAllInScene();
            }

            if (drawing) Repaint();
        }

        #endregion

        #region Scene 视图交互

        private static void OnSceneGui(SceneView sceneView)
        {
            if (!drawing) return;

            Event current = Event.current;
            if (current == null) return;

            if (current.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            bool hasPoint = TryGetSurfacePoint(current.mousePosition, out Vector3 point);
            if (hasPoint) DrawCursor(point);

            if (current.type != EventType.MouseDown || current.button != 0) return;

            // Alt + 左键是旋转视角，别抢
            if (current.alt) return;

            if (!hasPoint) return;

            PlaceTree(point);
            current.Use();
            sceneView.Repaint();
            window?.Repaint();
        }

        private static void DrawCursor(Vector3 point)
        {
            float height = PreviewHeight();
            float radius = height * 0.22f;

            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;

            Handles.color = new Color(0.52f, 0.86f, 0.36f, 0.9f);
            Handles.DrawWireDisc(point, Vector3.up, radius);
            Handles.color = new Color(0.52f, 0.86f, 0.36f, 0.45f);
            Handles.DrawWireDisc(point, Vector3.up, radius * 0.34f);
            Handles.DrawDottedLine(point, point + Vector3.up * height, 4f);

            Handles.color = Color.white;
            Handles.Label(point + Vector3.up * (height + 0.35f),
                $"{KindLabel()}  {height:F1} m");
        }

        /// <summary>从 Scene 视图鼠标位置发射线，取鼠标正下方的表面点；打不到碰撞体就退回 y=0 地面。</summary>
        private static bool TryGetSurfacePoint(Vector2 mousePosition, out Vector3 worldPoint)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);

            // 默认射线层，跳过 Ignore Raycast（隐形碰撞面不该成为落点）
            if (Physics.Raycast(ray, out RaycastHit hit, RayLength, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
            {
                worldPoint = hit.point;
                return true;
            }

            var groundPlane = new Plane(Vector3.up, Vector3.zero);
            if (groundPlane.Raycast(ray, out float distance) && distance > 0f)
            {
                worldPoint = ray.GetPoint(distance);
                return true;
            }

            worldPoint = Vector3.zero;
            return false;
        }

        #endregion

        #region 生成

        private static void PlaceTree(Vector3 surfacePoint)
        {
            TreeKind kind = PickKind();

            Transform container = GetOrCreateContainer(out GameObject createdContainer);
            if (createdContainer != null)
            {
                Undo.RegisterCreatedObjectUndo(createdContainer, "创建树木容器");
            }

            var settings = BuildSettings(kind);
            Quaternion rotation = randomRotation
                ? Quaternion.Euler(0f, Random.value * 360f, 0f)
                : Quaternion.identity;

            Vector3 position = surfacePoint + Vector3.up * -groundSink;
            string objectName = $"{kind}_{NextIndex(container):000}";

            ProceduralTree tree = ProceduralTree.Create(objectName, container, position, rotation, settings);

            Undo.RegisterCreatedObjectUndo(tree.gameObject, "生成树木");
            EditorSceneManager.MarkSceneDirty(tree.gameObject.scene);

            placedCount++;
        }

        private static TreeBuildSettings BuildSettings(TreeKind kind)
        {
            Vector2 range = TreeDefaults.HeightRange(kind);

            float height = Mathf.Lerp(range.x, range.y, Random.value) * heightScale;
            if (randomSize) height *= Random.Range(0.9f, 1.1f);
            height = Mathf.Clamp(height, 0.2f, 20f);

            float trunkRadius = TreeDefaults.AutoTrunkRadius(kind, height) * trunkThickness;

            float canopy = canopyScale;
            if (randomSize) canopy *= Random.Range(0.88f, 1.12f);

            float lean = kind == TreeKind.Palm
                ? Random.Range(0.5f, 1.2f)
                : Random.Range(0.05f, 0.85f);

            return new TreeBuildSettings
            {
                kind = kind,
                seed = Random.Range(1, 999999),
                height = height,
                trunkRadius = Mathf.Max(0.005f, trunkRadius),
                canopyScale = Mathf.Clamp(canopy, 0.3f, 2f),
                foliageDensity = Random.Range(0.85f, 1.2f),
                trunkLean = Mathf.Clamp01(lean),
                barkColor = VaryColor(TreeDefaults.BarkColor(kind), 0.12f),
                leafColor = PickLeafColor(kind),
            };
        }

        private static TreeKind PickKind()
        {
            if (modeIndex <= 0) return TreeDefaults.AllKinds[Random.Range(0, TreeDefaults.KindCount)];
            return TreeDefaults.AllKinds[Mathf.Clamp(modeIndex - 1, 0, TreeDefaults.KindCount - 1)];
        }

        /// <summary>阔叶有大约两成机会是枯黄/秋色，其余保持树种默认色再随机浮动。</summary>
        private static Color PickLeafColor(TreeKind kind)
        {
            Color baseColor = TreeDefaults.LeafColor(kind);

            if (kind == TreeKind.Broadleaf && Random.value < 0.18f)
            {
                var autumn = new Color(0.56f, 0.42f, 0.14f, 1f);
                baseColor = Color.Lerp(autumn, baseColor, Random.Range(0.15f, 0.4f));
            }

            return VaryColor(baseColor, 0.1f);
        }

        private static Color VaryColor(Color color, float amount)
        {
            float factor = 1f + Random.Range(-amount, amount);
            return new Color(
                Mathf.Clamp01(color.r * factor),
                Mathf.Clamp01(color.g * factor),
                Mathf.Clamp01(color.b * factor),
                1f);
        }

        private static Transform GetOrCreateContainer(out GameObject created)
        {
            GameObject existing = GameObject.Find(ContainerName);
            if (existing != null)
            {
                created = null;
                return existing.transform;
            }

            created = new GameObject(ContainerName);
            created.transform.position = Vector3.zero;
            return created.transform;
        }

        private static int NextIndex(Transform container)
        {
            int max = 0;
            for (int i = 0; i < container.childCount; i++)
            {
                string childName = container.GetChild(i).name;
                int underscore = childName.LastIndexOf('_');
                if (underscore < 0 || underscore == childName.Length - 1) continue;
                if (int.TryParse(childName.Substring(underscore + 1), out int value)) max = Mathf.Max(max, value);
            }

            return max + 1;
        }

        private static float PreviewHeight()
        {
            TreeKind kind = modeIndex <= 0 ? TreeKind.Broadleaf : PickKind();
            Vector2 range = TreeDefaults.HeightRange(kind);
            return Mathf.Lerp(range.x, range.y, 0.5f) * heightScale;
        }

        private static string KindLabel()
        {
            if (modeIndex <= 0) return "随机树种";
            return TreeDefaults.DisplayName(TreeDefaults.AllKinds[modeIndex - 1]);
        }

        #endregion

        #region 维护

        private static void RebuildAllInScene()
        {
            ProceduralTree[] trees = FindObjectsOfType<ProceduralTree>(true);
            foreach (ProceduralTree tree in trees)
            {
                Undo.RegisterFullObjectHierarchyUndo(tree.gameObject, "重建树木");
                tree.Rebuild();
                EditorUtility.SetDirty(tree);
            }

            if (trees.Length > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(TreeDrawTool)}] 已重建 {trees.Length} 棵树。");
        }

        private static int CountTreesInScene()
        {
            return FindObjectsOfType<ProceduralTree>(true).Length;
        }

        private static void OnUndoRedo()
        {
            SceneView.RepaintAll();
            window?.Repaint();
        }

        #endregion
    }
}
