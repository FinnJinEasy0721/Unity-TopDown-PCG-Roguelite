using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 在 Scene 视图里用鼠标放火堆：左键点一下就生成一团程序化火焰。
    /// 落点自动贴合鼠标下方的碰撞体（地面、道路、平台都算），火堆自身没有碰撞体。
    /// 窗口里可以调火焰高度、灼烧半径与表现开关，并显示灼烧范围预览。
    /// 菜单：TopDown/火堆/鼠标放置火堆
    /// </summary>
    public sealed class FireDrawTool : EditorWindow
    {
        private const string ContainerName = "Fires";
        private const float RayLength = 2000f;

        private static FireDrawTool window;

        private static bool drawing = true;
        private static float fireHeight = 0.8f;
        private static float damageRadius = 2.2f;
        private static bool castLight = true;
        private static bool emitSmoke = true;
        private static bool emitEmbers = true;
        private static bool drawScorch = true;
        private static bool randomSize = true;
        private static int placedCount;

        [MenuItem("TopDown/火堆/鼠标放置火堆")]
        private static void Open()
        {
            window = GetWindow<FireDrawTool>("火堆放置");
            window.minSize = new Vector2(340f, 400f);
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
                "在 Scene 视图里点一下就放一团火：\n" +
                "· 左键点击地面（道路、平台、天花板之外的表面同样生效）→ 在该位置生成火堆\n" +
                "· 按住 Alt 拖动仍是旋转视角，不会误放\n" +
                "· 火堆没有碰撞体，子弹和角色都能穿过；只有玩家与丧尸会被灼烧\n" +
                "· 想改某一团：在 Hierarchy 里选中它，改 Inspector 参数即可实时重建",
                MessageType.Info);

            if (!FireAssetBuilder.MaterialsExist())
            {
                EditorGUILayout.HelpBox("火堆材质还没生成（会先用运行时临时材质，重载后可能变粉）。",
                    MessageType.Warning);
                if (GUILayout.Button("生成火堆材质", GUILayout.Height(26f))) FireAssetBuilder.BuildAll();
            }

            bool newDrawing = EditorGUILayout.ToggleLeft("启用放置（左键放火）", drawing);
            if (newDrawing != drawing)
            {
                drawing = newDrawing;
                SceneView.RepaintAll();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("火焰", EditorStyles.boldLabel);
            fireHeight = EditorGUILayout.Slider("火焰高度（米）", fireHeight, 0.4f, 2f);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("灼烧", EditorStyles.boldLabel);
            damageRadius = EditorGUILayout.Slider("灼烧半径（米）", damageRadius, 1f, 5f);
            EditorGUILayout.LabelField(" ", "核心 0.75m 内满伤，向边缘衰减到 35%，离开后余烬再烧 1.2s",
                EditorStyles.miniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("附加表现", EditorStyles.boldLabel);
            castLight = EditorGUILayout.Toggle("点光", castLight);
            emitSmoke = EditorGUILayout.Toggle("烟", emitSmoke);
            emitEmbers = EditorGUILayout.Toggle("火星", emitEmbers);
            drawScorch = EditorGUILayout.Toggle("地面焦痕", drawScorch);
            randomSize = EditorGUILayout.Toggle("尺寸随机浮动 ±15%", randomSize);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("场景中的火堆", CountFiresInScene().ToString());
            EditorGUILayout.LabelField("本次已放置", placedCount.ToString());

            EditorGUILayout.Space();
            if (GUILayout.Button("重建场景中所有火堆", GUILayout.Height(26f)))
            {
                FireAssetBuilder.BuildAll();
                RebuildAllInScene();
            }

            if (GUILayout.Button("清除场景中所有火堆", GUILayout.Height(26f)))
            {
                ClearAllInScene();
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

            PlaceFire(point);
            current.Use();
            sceneView.Repaint();
            window?.Repaint();
        }

        private static void DrawCursor(Vector3 point)
        {
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;

            Handles.color = new Color(1f, 0.48f, 0.14f, 0.85f);
            Handles.DrawWireDisc(point + Vector3.up * 0.02f, Vector3.up, damageRadius);
            Handles.color = new Color(1f, 0.78f, 0.35f, 0.55f);
            Handles.DrawWireDisc(point + Vector3.up * 0.02f, Vector3.up, 0.75f);

            Handles.color = new Color(1f, 0.62f, 0.24f, 0.7f);
            Handles.DrawDottedLine(point, point + Vector3.up * fireHeight, 4f);

            Handles.color = Color.white;
            Handles.Label(point + Vector3.up * (fireHeight + 0.35f),
                $"火堆 {fireHeight:F1} m · 灼烧 {damageRadius:F1} m");
        }

        /// <summary>从 Scene 视图鼠标位置发射线，取鼠标正下方的表面点；打不到碰撞体就退回 y=0 地面。</summary>
        private static bool TryGetSurfacePoint(Vector2 mousePosition, out Vector3 worldPoint)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);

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

        private static void PlaceFire(Vector3 surfacePoint)
        {
            Transform container = GetOrCreateContainer(out GameObject createdContainer);
            if (createdContainer != null) Undo.RegisterCreatedObjectUndo(createdContainer, "创建火堆容器");

            var fireObject = new GameObject($"Fire_{NextIndex(container):000}");
            fireObject.transform.position = surfacePoint;
            fireObject.transform.SetParent(container, true);

            var fire = fireObject.AddComponent<ProceduralFire>();

            float height = randomSize ? fireHeight * Random.Range(0.85f, 1.15f) : fireHeight;
            float radius = randomSize ? damageRadius * Random.Range(0.9f, 1.1f) : damageRadius;

            fire.Configure(height, radius, castLight, emitSmoke, emitEmbers, drawScorch);
            if (FireAssetBuilder.LoadMaterials(out Material flame, out Material ember,
                    out Material smoke, out Material scorch))
            {
                fire.SetMaterials(flame, ember, smoke, scorch);
            }

            fire.Rebuild();
            EditorUtility.SetDirty(fire);

            Undo.RegisterCreatedObjectUndo(fireObject, "放置火堆");
            EditorSceneManager.MarkSceneDirty(fireObject.scene);

            placedCount++;
            if (!FireAssetBuilder.MaterialsExist())
            {
                Debug.LogWarning($"[{nameof(FireDrawTool)}] 火堆材质尚未生成，" +
                                 "当前使用的是运行时临时材质（重载后会丢失）。");
            }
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

        #endregion

        #region 维护

        private static ProceduralFire[] FindFiresInActiveScene()
        {
            ProceduralFire[] fires = Object.FindObjectsOfType<ProceduralFire>(true);
            var scene = EditorSceneManager.GetActiveScene();
            int count = 0;

            for (int i = 0; i < fires.Length; i++)
                if (fires[i].gameObject.scene == scene) count++;

            var result = new ProceduralFire[count];
            int index = 0;
            for (int i = 0; i < fires.Length; i++)
                if (fires[i].gameObject.scene == scene) result[index++] = fires[i];

            return result;
        }

        private static int CountFiresInScene() => FindFiresInActiveScene().Length;

        private static void RebuildAllInScene()
        {
            ProceduralFire[] fires = FindFiresInActiveScene();
            foreach (ProceduralFire fire in fires)
            {
                Undo.RegisterFullObjectHierarchyUndo(fire.gameObject, "重建火堆");
                FireAssetBuilder.LoadMaterials(out Material flame, out Material ember,
                    out Material smoke, out Material scorch);
                fire.SetMaterials(flame, ember, smoke, scorch);
                fire.Rebuild();
                EditorUtility.SetDirty(fire);
            }

            if (fires.Length > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(FireDrawTool)}] 已重建 {fires.Length} 个火堆。");
        }

        private static void ClearAllInScene()
        {
            ProceduralFire[] fires = FindFiresInActiveScene();
            if (fires.Length == 0)
            {
                Debug.Log($"[{nameof(FireDrawTool)}] 当前场景没有火堆。");
                return;
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "清除火堆",
                $"将删除当前场景中的 {fires.Length} 个火堆，此操作可以撤销。是否继续？",
                "删除", "取消");
            if (!confirmed) return;

            foreach (ProceduralFire fire in fires)
                Undo.DestroyObjectImmediate(fire.gameObject);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(FireDrawTool)}] 已清除 {fires.Length} 个火堆。");
        }

        private static void OnUndoRedo()
        {
            SceneView.RepaintAll();
            window?.Repaint();
        }

        #endregion
    }
}
