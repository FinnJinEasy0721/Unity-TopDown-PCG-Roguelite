using System.Collections.Generic;
using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 在 Scene 视图里用鼠标画道路：
    /// 左键点击/拖动添加控制点，拖动已有圆点调整走向，点击线段中间插入点，
    /// 滚轮改路宽（指向某个点就改那个点），回车/右键完成，Esc 撤销本次绘制。
    /// 菜单：TopDown/道路/鼠标绘制道路
    /// </summary>
    public sealed class RoadDrawTool : EditorWindow
    {
        private const float PointPickPixels = 16f;
        private const float SegmentPickPixels = 20f;
        private const float MinWidth = 2f;
        private const float MaxWidth = 20f;

        private static RoadDrawTool window;
        private static ProceduralRoad activeRoad;
        private static bool drawing;
        private static bool draggingPoint;
        private static bool createdByTool;
        private static int selectedPoint = -1;
        private static int hoverPoint = -1;
        private static float drawWidth = 9f;
        private static float pointSpacing = 1.5f;
        private static bool snapToGrid = true;
        private static float gridSize = 0.5f;
        private static List<RoadSplinePoint> cancelSnapshot;

        [MenuItem("TopDown/道路/鼠标绘制道路")]
        private static void Open()
        {
            window = GetWindow<RoadDrawTool>("道路绘制");
            window.minSize = new Vector2(330f, 300f);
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
                "在 Scene 视图里画路：\n" +
                "· 左键点击 = 加控制点；按住左键拖动 = 连续画\n" +
                "· 拖动已有圆点 = 改走向；点击线条中间 = 在该段插点\n" +
                "· 滚轮 = 改路宽（指向某个圆点就改那个点，否则改新画路宽）\n" +
                "· Delete = 删除选中点；回车/右键 = 完成；Esc = 取消本次绘制\n" +
                "· 按住 Ctrl 临时反转网格吸附",
                MessageType.Info);

            drawWidth = EditorGUILayout.Slider("新画路宽（米）", drawWidth, MinWidth, MaxWidth);
            pointSpacing = EditorGUILayout.Slider("拖动加点间距（米）", pointSpacing, 0.5f, 6f);
            snapToGrid = EditorGUILayout.Toggle("吸附网格", snapToGrid);
            using (new EditorGUI.DisabledScope(!snapToGrid))
            {
                gridSize = EditorGUILayout.Slider("网格大小（米）", gridSize, 0.1f, 2f);
            }

            EditorGUILayout.Space();

            if (!drawing)
            {
                if (GUILayout.Button("新建道路并开始绘制", GUILayout.Height(28f))) CreateNewRoad();

                ProceduralRoad selectedRoad = Selection.activeGameObject != null
                    ? Selection.activeGameObject.GetComponent<ProceduralRoad>()
                    : null;

                using (new EditorGUI.DisabledScope(selectedRoad == null))
                {
                    string label = selectedRoad != null
                        ? $"编辑「{selectedRoad.name}」（{selectedRoad.PointCount} 点）"
                        : "编辑选中的道路（先在场景里选中 Road）";
                    if (GUILayout.Button(label, GUILayout.Height(28f))) BeginDrawing(selectedRoad, false);
                }

                return;
            }

            if (activeRoad == null)
            {
                EditorGUILayout.HelpBox("道路对象已丢失，绘制已结束。", MessageType.Warning);
                if (GUILayout.Button("结束")) StopDrawing();
                return;
            }

            EditorGUILayout.LabelField("正在绘制", activeRoad.name);
            EditorGUILayout.LabelField("长度 / 控制点", $"{activeRoad.Length:F1} m / {activeRoad.PointCount}");

            RoadSplinePoint selectedPointData = activeRoad.GetPoint(selectedPoint);
            if (selectedPointData != null)
            {
                float width = EditorGUILayout.Slider($"选中点 #{selectedPoint} 宽度", selectedPointData.width, MinWidth, MaxWidth);
                if (!Mathf.Approximately(width, selectedPointData.width))
                {
                    activeRoad.SetPointWidth(selectedPoint, width);
                    activeRoad.RebuildPreview();
                    MarkDirty();
                }

                if (GUILayout.Button("删除选中点")) RemoveSelectedPoint();
            }

            if (GUILayout.Button("所有点统一宽度 = 新画路宽"))
            {
                activeRoad.SetAllWidths(drawWidth);
                activeRoad.RebuildPreview();
                MarkDirty();
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("完成绘制（回车）", GUILayout.Height(28f))) FinishDrawing();
            if (GUILayout.Button("取消本次绘制（Esc）")) CancelDrawing();

            Repaint();
        }

        #endregion

        #region 开始 / 结束

        private void CreateNewRoad()
        {
            Vector3 spawn = SceneView.lastActiveSceneView != null
                ? SceneView.lastActiveSceneView.pivot
                : Vector3.zero;
            spawn.y = 0f;

            var roadObject = new GameObject("Road");
            roadObject.transform.position = spawn;
            Undo.RegisterCreatedObjectUndo(roadObject, "新建道路");

            var road = roadObject.AddComponent<ProceduralRoad>();
            road.ApplyStyleDefaults();
            road.RestorePoints(null); // 清掉 Reset 的默认点，等鼠标画
            road.RebuildPreview();

            Selection.activeGameObject = roadObject;
            BeginDrawing(road, true);
            EditorSceneManager.MarkSceneDirty(roadObject.scene);
        }

        private static void BeginDrawing(ProceduralRoad road, bool created)
        {
            if (road == null) return;

            activeRoad = road;
            drawing = true;
            draggingPoint = false;
            createdByTool = created;
            selectedPoint = -1;
            hoverPoint = -1;
            cancelSnapshot = road.CapturePoints();

            if (road.PointCount > 0) drawWidth = Mathf.Clamp(road.GetPoint(0).width, MinWidth, MaxWidth);

            SceneView.lastActiveSceneView?.Focus();
            SceneView.RepaintAll();
            window?.Repaint();
        }

        private static void StopDrawing()
        {
            drawing = false;
            draggingPoint = false;
            cancelSnapshot = null;
            selectedPoint = -1;
            hoverPoint = -1;
            SceneView.RepaintAll();
            window?.Repaint();
        }

        private static void FinishDrawing()
        {
            if (activeRoad != null)
            {
                activeRoad.Rebuild(); // 用完整重建把碰撞体烘焙好
                MarkDirty();
            }

            StopDrawing();
        }

        private static void CancelDrawing()
        {
            if (activeRoad != null)
            {
                activeRoad.RestorePoints(cancelSnapshot);
                activeRoad.Rebuild();
                MarkDirty();

                if (createdByTool && activeRoad.PointCount == 0)
                {
                    GameObject roadObject = activeRoad.gameObject;
                    activeRoad = null;
                    Undo.DestroyObjectImmediate(roadObject);
                }
            }

            StopDrawing();
        }

        private static void RemoveSelectedPoint()
        {
            if (activeRoad == null || selectedPoint < 0) return;
            if (!activeRoad.RemovePoint(selectedPoint)) return;

            selectedPoint = Mathf.Clamp(selectedPoint, -1, activeRoad.PointCount - 1);
            activeRoad.RebuildPreview();
            MarkDirty();
            SceneView.RepaintAll();
        }

        #endregion

        #region Scene 视图交互

        private static void OnSceneGui(SceneView sceneView)
        {
            if (!drawing) return;

            if (activeRoad == null)
            {
                StopDrawing();
                return;
            }

            Event current = Event.current;
            if (current == null) return;

            if (current.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            bool hasCursor = TryGetGroundPoint(current.mousePosition, out Vector3 cursor);
            if (hasCursor) cursor = ApplySnap(cursor, current);

            DrawPathGizmos(hasCursor, cursor);

            if (current.type == EventType.Repaint) return;

            hoverPoint = FindPointUnderMouse(current.mousePosition);

            if (current.type == EventType.MouseDown && current.button == 0)
            {
                Undo.RegisterCompleteObjectUndo(activeRoad, "绘制道路");

                if (hoverPoint >= 0)
                {
                    selectedPoint = hoverPoint;
                    draggingPoint = true;
                }
                else if (hasCursor)
                {
                    int segment = FindSegmentUnderMouse(current.mousePosition);
                    if (segment >= 0)
                    {
                        activeRoad.InsertPoint(segment + 1, ToLocal(cursor), drawWidth);
                        selectedPoint = segment + 1;
                    }
                    else
                    {
                        activeRoad.AddPoint(ToLocal(cursor), drawWidth);
                        selectedPoint = activeRoad.PointCount - 1;
                    }

                    activeRoad.RebuildPreview();
                    MarkDirty();
                }

                current.Use();
                sceneView.Repaint();
                return;
            }

            if (current.type == EventType.MouseDrag && current.button == 0)
            {
                if (draggingPoint && selectedPoint >= 0 && hasCursor)
                {
                    activeRoad.MovePoint(selectedPoint, ToLocal(cursor));
                    activeRoad.RebuildPreview();
                    MarkDirty();
                    current.Use();
                }
                else if (hasCursor && !draggingPoint)
                {
                    Vector3 last = WorldOfPoint(activeRoad.PointCount - 1);
                    bool farEnough = activeRoad.PointCount == 0 ||
                                     Vector3.Distance(last, cursor) >= pointSpacing;

                    if (farEnough)
                    {
                        activeRoad.AddPoint(ToLocal(cursor), drawWidth);
                        selectedPoint = activeRoad.PointCount - 1;
                        activeRoad.RebuildPreview();
                        MarkDirty();
                        current.Use();
                    }
                }

                sceneView.Repaint();
                return;
            }

            if (current.type == EventType.MouseUp && current.button == 0)
            {
                draggingPoint = false;
                activeRoad.Rebuild();
                MarkDirty();
                current.Use();
                return;
            }

            if (current.type == EventType.MouseDown && current.button == 1)
            {
                FinishDrawing();
                current.Use();
                return;
            }

            if (current.type == EventType.ScrollWheel)
            {
                float step = Mathf.Sign(-current.delta.y) * 0.5f;
                if (hoverPoint >= 0)
                {
                    RoadSplinePoint point = activeRoad.GetPoint(hoverPoint);
                    float width = Mathf.Clamp(point.width + step, MinWidth, MaxWidth);
                    activeRoad.SetPointWidth(hoverPoint, width);
                    drawWidth = width;
                }
                else
                {
                    drawWidth = Mathf.Clamp(drawWidth + step, MinWidth, MaxWidth);
                }

                activeRoad.RebuildPreview();
                MarkDirty();
                current.Use();
                sceneView.Repaint();
                window?.Repaint();
                return;
            }

            if (current.type == EventType.KeyDown)
            {
                switch (current.keyCode)
                {
                    case KeyCode.Return:
                    case KeyCode.KeypadEnter:
                        FinishDrawing();
                        current.Use();
                        return;

                    case KeyCode.Escape:
                        CancelDrawing();
                        current.Use();
                        return;

                    case KeyCode.Delete:
                    case KeyCode.Backspace:
                        RemoveSelectedPoint();
                        current.Use();
                        return;
                }
            }
        }

        private static void DrawPathGizmos(bool hasCursor, Vector3 cursor)
        {
            int count = activeRoad.PointCount;
            var world = new Vector3[count];
            for (int i = 0; i < count; i++) world[i] = WorldOfPoint(i);

            var compare = UnityEngine.Rendering.CompareFunction.Always;
            Handles.zTest = compare;

            if (count >= 2)
            {
                Handles.color = new Color(0.25f, 0.85f, 1f, 0.9f);
                Handles.DrawAAPolyLine(4f, world);
            }

            if (hasCursor && count > 0 && !draggingPoint)
            {
                Handles.color = new Color(0.25f, 0.85f, 1f, 0.35f);
                Handles.DrawAAPolyLine(2f, world[count - 1], cursor);
            }

            for (int i = 0; i < count; i++)
            {
                RoadSplinePoint point = activeRoad.GetPoint(i);
                float size = HandleUtility.GetHandleSize(world[i]) * 0.05f;

                Handles.color = i == selectedPoint
                    ? new Color(1f, 0.85f, 0.15f)
                    : i == hoverPoint
                        ? new Color(1f, 0.95f, 0.6f)
                        : new Color(0.25f, 0.85f, 1f);

                Handles.DrawSolidDisc(world[i], Vector3.up, size);

                Vector3 direction;
                if (i == 0 && count > 1) direction = world[1] - world[0];
                else if (i == count - 1 && count > 1) direction = world[i] - world[i - 1];
                else if (count > 2) direction = world[i + 1] - world[i - 1];
                else direction = Vector3.forward;

                direction.y = 0f;
                if (direction.sqrMagnitude < 1e-5f) direction = Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, direction.normalized);

                Handles.color = new Color(1f, 1f, 1f, 0.55f);
                Handles.DrawAAPolyLine(2f,
                    world[i] - right * (point.width * 0.5f),
                    world[i] + right * (point.width * 0.5f));

                if (i == selectedPoint || i == hoverPoint)
                {
                    Handles.Label(world[i] + Vector3.up * 0.6f, $"#{i}  {point.width:F1}m");
                }
            }
        }

        private static bool TryGetGroundPoint(Vector2 mousePosition, out Vector3 worldPoint)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            var plane = new Plane(Vector3.up, activeRoad.transform.position);

            if (plane.Raycast(ray, out float distance) && distance > 0f)
            {
                worldPoint = ray.GetPoint(distance);
                return true;
            }

            worldPoint = Vector3.zero;
            return false;
        }

        private static Vector3 ApplySnap(Vector3 worldPoint, Event current)
        {
            bool snap = snapToGrid != current.control;
            if (!snap) return worldPoint;

            Vector3 local = activeRoad.transform.InverseTransformPoint(worldPoint);
            local.x = Mathf.Round(local.x / gridSize) * gridSize;
            local.z = Mathf.Round(local.z / gridSize) * gridSize;
            local.y = 0f;
            return activeRoad.transform.TransformPoint(local);
        }

        private static int FindPointUnderMouse(Vector2 mousePosition)
        {
            int best = -1;
            float bestDistance = PointPickPixels;

            for (int i = 0; i < activeRoad.PointCount; i++)
            {
                Vector2 gui = HandleUtility.WorldToGUIPoint(WorldOfPoint(i));
                float distance = Vector2.Distance(gui, mousePosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        private static int FindSegmentUnderMouse(Vector2 mousePosition)
        {
            int count = activeRoad.PointCount;
            int best = -1;
            float bestDistance = SegmentPickPixels;

            for (int i = 0; i < count - 1; i++)
            {
                Vector2 a = HandleUtility.WorldToGUIPoint(WorldOfPoint(i));
                Vector2 b = HandleUtility.WorldToGUIPoint(WorldOfPoint(i + 1));
                float distance = DistanceToSegment(mousePosition, a, b);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared < 1e-5f) return Vector2.Distance(point, a);

            float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSquared);
            return Vector2.Distance(point, a + ab * t);
        }

        private static Vector3 WorldOfPoint(int index)
        {
            RoadSplinePoint point = activeRoad.GetPoint(index);
            return point == null ? Vector3.zero : activeRoad.transform.TransformPoint(point.position);
        }

        private static Vector3 ToLocal(Vector3 worldPoint) => activeRoad.transform.InverseTransformPoint(worldPoint);

        private static void MarkDirty()
        {
            if (activeRoad == null) return;
            EditorUtility.SetDirty(activeRoad);
            if (activeRoad.gameObject.scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeRoad.gameObject.scene);
            }
        }

        private static void OnUndoRedo()
        {
            if (activeRoad == null) return;
            if (!drawing && Selection.activeGameObject != activeRoad.gameObject) return;

            activeRoad.Rebuild();
            SceneView.RepaintAll();
        }

        #endregion
    }
}
