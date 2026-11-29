using System.Collections.Generic;
using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 在 Scene 视图里用鼠标画铁丝网：
    /// 左键点击/拖动添加折线点，拖动已有圆点调整走向，滚轮改高度，
    /// 窗口里调段长/破损程度/警灯占比，回车或右键完成，Esc 撤销本次绘制。
    /// 菜单：TopDown/铁丝网/鼠标绘制铁丝网
    /// </summary>
    public sealed class FenceDrawTool : EditorWindow
    {
        private const float PointPickPixels = 16f;

        private static FenceDrawTool window;
        private static ProceduralFence activeFence;
        private static bool drawing;
        private static bool draggingPoint;
        private static bool createdByTool;
        private static int selectedPoint = -1;
        private static int hoverPoint = -1;

        private static float drawHeight = 2.4f;
        private static float drawSegmentLength = 2.5f;
        private static float drawDamage = 0.2f;
        private static float drawLightRatio = 0.35f;
        private static float drawLitRatio = 0.7f;
        private static float pointSpacing = 3f;
        private static bool snapToGrid = true;
        private static float gridSize = 0.5f;

        private static List<Vector3> cancelSnapshot;

        [MenuItem("TopDown/铁丝网/鼠标绘制铁丝网")]
        private static void Open()
        {
            window = GetWindow<FenceDrawTool>("铁丝网绘制");
            window.minSize = new Vector2(340f, 420f);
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
                "在 Scene 视图里画铁丝网：\n" +
                "· 左键点击 = 加折线点；按住左键拖动 = 连续画\n" +
                "· 拖动已有圆点 = 改走向\n" +
                "· 滚轮 = 改高度\n" +
                "· Delete = 删除选中点；回车/右键 = 完成；Esc = 取消本次绘制\n" +
                "· 按住 Ctrl 临时反转网格吸附",
                MessageType.Info);

            drawHeight = EditorGUILayout.Slider("高度（米）", drawHeight, 0.8f, 6f);
            drawSegmentLength = EditorGUILayout.Slider("每段长度（米）", drawSegmentLength, 0.5f, 10f);
            drawDamage = EditorGUILayout.Slider("破损程度", drawDamage, 0f, 1f);
            drawLightRatio = EditorGUILayout.Slider("装灯段占比", drawLightRatio, 0f, 1f);
            using (new EditorGUI.DisabledScope(drawLightRatio <= 0f))
            {
                drawLitRatio = EditorGUILayout.Slider("其中点亮占比", drawLitRatio, 0f, 1f);
            }

            EditorGUILayout.Space();
            pointSpacing = EditorGUILayout.Slider("拖动加点间距（米）", pointSpacing, 0.5f, 8f);
            snapToGrid = EditorGUILayout.Toggle("吸附网格", snapToGrid);
            using (new EditorGUI.DisabledScope(!snapToGrid))
            {
                gridSize = EditorGUILayout.Slider("网格大小（米）", gridSize, 0.1f, 2f);
            }

            EditorGUILayout.Space();

            if (!drawing)
            {
                if (GUILayout.Button("新建铁丝网并开始绘制", GUILayout.Height(28f))) CreateNewFence();

                ProceduralFence selectedFence = Selection.activeGameObject != null
                    ? Selection.activeGameObject.GetComponent<ProceduralFence>()
                    : null;

                using (new EditorGUI.DisabledScope(selectedFence == null))
                {
                    string label = selectedFence != null
                        ? $"编辑「{selectedFence.name}」（{selectedFence.PointCount} 点 / {selectedFence.SegmentCount} 段）"
                        : "编辑选中的铁丝网（先在场景里选中它）";
                    if (GUILayout.Button(label, GUILayout.Height(28f))) BeginDrawing(selectedFence, false);
                }

                return;
            }

            if (activeFence == null)
            {
                EditorGUILayout.HelpBox("铁丝网对象已丢失，绘制已结束。", MessageType.Warning);
                if (GUILayout.Button("结束")) StopDrawing();
                return;
            }

            EditorGUILayout.LabelField("正在绘制", activeFence.name);
            EditorGUILayout.LabelField("长度 / 控制点 / 段数",
                $"{activeFence.Length:F1} m / {activeFence.PointCount} / {activeFence.SegmentCount}");

            if (GUILayout.Button("重新随机破损")) ApplyFenceSettings(activeFence, true);

            EditorGUILayout.Space();
            if (GUILayout.Button("完成绘制（回车）", GUILayout.Height(28f))) FinishDrawing();
            if (GUILayout.Button("取消本次绘制（Esc）")) CancelDrawing();

            Repaint();
        }

        #endregion

        #region 开始 / 结束

        private void CreateNewFence()
        {
            Vector3 spawn = SceneView.lastActiveSceneView != null
                ? SceneView.lastActiveSceneView.pivot
                : Vector3.zero;
            spawn.y = 0f;

            var fenceObject = new GameObject("Fence");
            fenceObject.transform.position = spawn;
            Undo.RegisterCreatedObjectUndo(fenceObject, "新建铁丝网");

            var fence = fenceObject.AddComponent<ProceduralFence>();
            fence.RestorePoints(null); // 清掉 Reset 的默认点，等鼠标画
            ApplyFenceSettings(fence, false);
            fence.Rebuild();

            Selection.activeGameObject = fenceObject;
            BeginDrawing(fence, true);
            EditorSceneManager.MarkSceneDirty(fenceObject.scene);
        }

        private static void ApplyFenceSettings(ProceduralFence fence, bool reseedDamage)
        {
            if (fence == null) return;

            fence.SetHeight(drawHeight);
            fence.SetSegmentLength(drawSegmentLength);
            fence.SetDamage(drawDamage);
            fence.SetLightRatios(drawLightRatio, drawLitRatio);

            if (reseedDamage) fence.RandomizeDamage();
        }

        private static void BeginDrawing(ProceduralFence fence, bool created)
        {
            if (fence == null) return;

            activeFence = fence;
            drawing = true;
            draggingPoint = false;
            createdByTool = created;
            selectedPoint = -1;
            hoverPoint = -1;
            cancelSnapshot = fence.CapturePoints();

            drawHeight = fence.Height;
            drawSegmentLength = fence.SegmentSize;
            drawDamage = fence.Damage;
            drawLightRatio = fence.LightSegmentRatio;
            drawLitRatio = fence.LitRatio;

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
            if (activeFence != null)
            {
                ApplyFenceSettings(activeFence, false);
                activeFence.Rebuild();
                MarkDirty();
            }

            StopDrawing();
        }

        private static void CancelDrawing()
        {
            if (activeFence != null)
            {
                activeFence.RestorePoints(cancelSnapshot);
                activeFence.Rebuild();
                MarkDirty();

                if (createdByTool && activeFence.PointCount == 0)
                {
                    GameObject fenceObject = activeFence.gameObject;
                    activeFence = null;
                    Undo.DestroyObjectImmediate(fenceObject);
                }
            }

            StopDrawing();
        }

        private static void RemoveSelectedPoint()
        {
            if (activeFence == null || selectedPoint < 0) return;
            if (!activeFence.RemovePoint(selectedPoint)) return;

            selectedPoint = Mathf.Clamp(selectedPoint, -1, activeFence.PointCount - 1);
            activeFence.Rebuild();
            MarkDirty();
            SceneView.RepaintAll();
        }

        #endregion

        #region Scene 视图交互

        private static void OnSceneGui(SceneView sceneView)
        {
            if (!drawing) return;

            if (activeFence == null)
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
                Undo.RegisterCompleteObjectUndo(activeFence, "绘制铁丝网");

                if (hoverPoint >= 0)
                {
                    selectedPoint = hoverPoint;
                    draggingPoint = true;
                }
                else if (hasCursor)
                {
                    activeFence.AddPoint(ToLocal(cursor));
                    selectedPoint = activeFence.PointCount - 1;
                    activeFence.RebuildPreview();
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
                    activeFence.MovePoint(selectedPoint, ToLocal(cursor));
                    activeFence.RebuildPreview();
                    MarkDirty();
                    current.Use();
                }
                else if (hasCursor && !draggingPoint)
                {
                    Vector3 last = WorldOfPoint(activeFence.PointCount - 1);
                    bool farEnough = activeFence.PointCount == 0 ||
                                     Vector3.Distance(last, cursor) >= pointSpacing;

                    if (farEnough)
                    {
                        activeFence.AddPoint(ToLocal(cursor));
                        selectedPoint = activeFence.PointCount - 1;
                        activeFence.RebuildPreview();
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
                activeFence.Rebuild();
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
                float step = Mathf.Sign(-current.delta.y) * 0.1f;
                drawHeight = Mathf.Clamp(drawHeight + step, 0.8f, 6f);
                activeFence.SetHeight(drawHeight);
                activeFence.RebuildPreview();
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
            int count = activeFence.PointCount;
            var world = new Vector3[count];
            for (int i = 0; i < count; i++) world[i] = WorldOfPoint(i);

            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;

            if (count >= 2)
            {
                Handles.color = new Color(0.75f, 0.85f, 0.3f, 0.9f);
                Handles.DrawAAPolyLine(4f, world);
            }

            if (hasCursor && count > 0 && !draggingPoint)
            {
                Handles.color = new Color(0.75f, 0.85f, 0.3f, 0.35f);
                Handles.DrawAAPolyLine(2f, world[count - 1], cursor);
            }

            for (int i = 0; i < count; i++)
            {
                float size = HandleUtility.GetHandleSize(world[i]) * 0.05f;

                Handles.color = i == selectedPoint
                    ? new Color(1f, 0.85f, 0.15f)
                    : i == hoverPoint
                        ? new Color(1f, 0.95f, 0.6f)
                        : new Color(0.75f, 0.85f, 0.3f);

                Handles.DrawSolidDisc(world[i], Vector3.up, size);

                // 用一段竖直短线提示当前高度
                Handles.color = new Color(1f, 1f, 1f, 0.5f);
                Handles.DrawAAPolyLine(2f, world[i], world[i] + Vector3.up * activeFence.Height);

                if (i == selectedPoint || i == hoverPoint)
                {
                    Handles.Label(world[i] + Vector3.up * (activeFence.Height + 0.4f), $"#{i}");
                }
            }
        }

        private static bool TryGetGroundPoint(Vector2 mousePosition, out Vector3 worldPoint)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            var plane = new Plane(Vector3.up, activeFence.transform.position);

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

            Vector3 local = activeFence.transform.InverseTransformPoint(worldPoint);
            local.x = Mathf.Round(local.x / gridSize) * gridSize;
            local.z = Mathf.Round(local.z / gridSize) * gridSize;
            local.y = 0f;
            return activeFence.transform.TransformPoint(local);
        }

        private static int FindPointUnderMouse(Vector2 mousePosition)
        {
            int best = -1;
            float bestDistance = PointPickPixels;

            for (int i = 0; i < activeFence.PointCount; i++)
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

        private static Vector3 WorldOfPoint(int index)
        {
            return index < 0 ? Vector3.zero : activeFence.transform.TransformPoint(activeFence.GetPoint(index));
        }

        private static Vector3 ToLocal(Vector3 worldPoint) => activeFence.transform.InverseTransformPoint(worldPoint);

        private static void MarkDirty()
        {
            if (activeFence == null) return;
            EditorUtility.SetDirty(activeFence);
            if (activeFence.gameObject.scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeFence.gameObject.scene);
            }
        }

        private static void OnUndoRedo()
        {
            if (activeFence == null) return;
            if (!drawing && Selection.activeGameObject != activeFence.gameObject) return;

            activeFence.Rebuild();
            SceneView.RepaintAll();
        }

        #endregion
    }
}
