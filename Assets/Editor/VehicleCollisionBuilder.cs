using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 用模型几何生成贴合的多盒碰撞体：每个网格部件先按自身三角形出一个盒，
    /// 再把最长边最大的盒沿最长轴从中间裁剪成两半，直到用完盒数预算。
    /// 裁剪的是三角形本身（不是按三角形分组），所以低模的大三角形也能继续细分。
    /// 碰撞盒挂在部件下面，因此部件旋转/缩放（旋翼、车轮等）时自动跟随。
    /// 生成前会清掉载具下所有已有 Collider。
    /// </summary>
    public static class VehicleCollisionBuilder
    {
        public const float DefaultMinBoxSide = 0.15f;

        /// <summary>盒子的最小厚度，避免平面部件（车窗、贴片）生成退化碰撞体。</summary>
        public const float MinBoxThickness = 0.02f;

        /// <summary>预算自适应用：平均每个碰撞盒分摊的三角形数。</summary>
        public const int TrianglesPerCollider = 8;

        /// <summary>预算自适应用：平均每个碰撞盒分摊的表面积（平方米），大模型靠它撑开预算。</summary>
        public const float SquareMetersPerCollider = 8f;

        public const int MinAutoColliders = 24;
        public const int MaxAutoColliders = 480;

        private const string ColliderObjectPrefix = "Col_";
        private const string CarPrefabFolder = "Assets/Prefabs/Cars";
        private const float PlaneEpsilon = 1e-5f;

        [MenuItem("TopDown/载具/生成多盒碰撞体（全部载具预制体）")]
        private static void BuildAllFromMenu()
        {
            int prefabs = 0;
            int boxes = 0;

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { CarPrefabFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                int count = BuildPrefab(path);
                if (count < 0) continue;

                prefabs++;
                boxes += count;
                Debug.Log($"[{nameof(VehicleCollisionBuilder)}] {System.IO.Path.GetFileName(path)} → {count} 个碰撞盒");
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[{nameof(VehicleCollisionBuilder)}] 共处理 {prefabs} 个预制体、{boxes} 个碰撞盒。");
        }

        [MenuItem("TopDown/载具/为选中对象生成多盒碰撞体")]
        private static void BuildSelectedFromMenu()
        {
            int built = 0;

            foreach (GameObject target in Selection.gameObjects)
            {
                if (target == null) continue;

                if (PrefabUtility.IsPartOfPrefabInstance(target))
                {
                    Debug.LogWarning(
                        $"[{nameof(VehicleCollisionBuilder)}] {target.name} 是预制体实例，请在预制体资源上生成碰撞体，否则会产生实例覆盖。");
                    continue;
                }

                int count = BuildColliders(target, 0, recordUndo: true);
                built++;
                Debug.Log($"[{nameof(VehicleCollisionBuilder)}] {target.name} → {count} 个碰撞盒");
            }

            if (built > 0)
            {
                EditorSceneManager.MarkAllScenesDirty();
            }
        }

        /// <summary>重新生成指定载具预制体的碰撞体，返回盒子数量（-1 表示保存失败）。</summary>
        public static int BuildPrefab(string prefabPath, int maxColliders = 0)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                int count = BuildColliders(root, maxColliders);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
                return saved ? count : -1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// 清掉 root 下所有 Collider，再按模型几何重建多盒碰撞体。
        /// </summary>
        /// <param name="maxColliders">碰撞盒上限，0 表示按三角形数量与表面积自动决定。</param>
        public static int BuildColliders(
            GameObject root,
            int maxColliders = 0,
            float minBoxSide = DefaultMinBoxSide,
            bool recordUndo = false)
        {
            if (root == null) return 0;

            RemoveExistingColliders(root, recordUndo);

            var parts = new List<Part>();
            CollectParts(root, parts);

            if (maxColliders <= 0) maxColliders = ResolveBudget(parts);

            var cells = new List<Cell>(parts.Count);
            foreach (Part part in parts)
            {
                cells.Add(new Cell
                {
                    Part = part,
                    Triangles = part.Triangles,
                    Bounds = ComputeBounds(part, part.Triangles),
                });
            }

            SplitToBudget(cells, maxColliders, minBoxSide);
            cells.Sort(CompareCells);

            CreateColliders(cells, recordUndo);
            return cells.Count;
        }

        /// <summary>
        /// 盒数随模型规模增长：三角形数决定细节密度，表面积决定大模型（如 76m 的客机）
        /// 也能拿到足够多的盒子，避免大块「空气盒」。
        /// </summary>
        private static int ResolveBudget(List<Part> parts)
        {
            int triangles = 0;
            float area = 0f;

            foreach (Part part in parts)
            {
                triangles += part.Triangles.Count;
                area += part.Area;
            }

            int byTriangles = triangles / TrianglesPerCollider;
            int byArea = Mathf.RoundToInt(area / SquareMetersPerCollider);

            return Mathf.Clamp(Mathf.Max(byTriangles, byArea), MinAutoColliders, MaxAutoColliders);
        }

        #region 采集与分解

        private struct Triangle
        {
            public Vector3 A;
            public Vector3 B;
            public Vector3 C;
        }

        private sealed class Part
        {
            public Transform Transform;
            public Mesh Mesh;
            public bool Readable;
            public float Area;
            public List<Triangle> Triangles = new List<Triangle>();
        }

        private sealed class Cell
        {
            public Part Part;
            public List<Triangle> Triangles;
            public Bounds Bounds;

            /// <summary>最长边。射线误差主要由它决定，所以优先切最长边最大的盒子。</summary>
            public float MaxSide
            {
                get
                {
                    Vector3 size = Bounds.size;
                    return Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                }
            }
        }

        private static void RemoveExistingColliders(GameObject root, bool recordUndo)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null) continue;

                if (recordUndo) Undo.DestroyObjectImmediate(collider);
                else Object.DestroyImmediate(collider);
            }

            var leftovers = new List<GameObject>();
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child == root.transform) continue;
                if (!child.name.StartsWith(ColliderObjectPrefix)) continue;

                leftovers.Add(child.gameObject);
            }

            foreach (GameObject leftover in leftovers)
            {
                if (recordUndo) Undo.DestroyObjectImmediate(leftover);
                else Object.DestroyImmediate(leftover);
            }
        }

        private static void CollectParts(GameObject root, List<Part> parts)
        {
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;

                var part = new Part
                {
                    Transform = filter.transform,
                    Mesh = mesh,
                    // 未开启 Read/Write 的模型读不到顶点，只能退回网格自带包围盒
                    Readable = mesh.isReadable && mesh.triangles.Length >= 3,
                };

                if (part.Readable)
                {
                    Vector3[] vertices = mesh.vertices;
                    int[] indices = mesh.triangles;
                    float scale = Mathf.Abs(filter.transform.lossyScale.x * filter.transform.lossyScale.y);

                    for (int i = 0; i + 2 < indices.Length; i += 3)
                    {
                        var triangle = new Triangle
                        {
                            A = vertices[indices[i]],
                            B = vertices[indices[i + 1]],
                            C = vertices[indices[i + 2]],
                        };

                        part.Triangles.Add(triangle);
                        part.Area += Vector3.Cross(triangle.B - triangle.A, triangle.C - triangle.A).magnitude * 0.5f * scale;
                    }
                }

                parts.Add(part);
            }
        }

        private static Bounds ComputeBounds(Part part, List<Triangle> triangles)
        {
            if (!part.Readable || triangles.Count == 0) return part.Mesh.bounds;

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            foreach (Triangle triangle in triangles)
            {
                min = Vector3.Min(min, Vector3.Min(triangle.A, Vector3.Min(triangle.B, triangle.C)));
                max = Vector3.Max(max, Vector3.Max(triangle.A, Vector3.Max(triangle.B, triangle.C)));
            }

            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            return bounds;
        }

        private static void SplitToBudget(List<Cell> cells, int maxColliders, float minBoxSide)
        {
            float minSide = Mathf.Max(minBoxSide, MinBoxThickness) * 2f;
            int guard = Mathf.Max(8, maxColliders * 4);

            while (cells.Count < maxColliders && guard-- > 0)
            {
                Cell largest = null;
                foreach (Cell cell in cells)
                {
                    if (!CanSplit(cell, minSide)) continue;
                    if (largest == null || cell.MaxSide > largest.MaxSide) largest = cell;
                }

                if (largest == null) return;
                if (!TrySplit(largest, out Cell first, out Cell second)) return;

                cells.Remove(largest);
                cells.Add(first);
                cells.Add(second);
            }
        }

        private static bool CanSplit(Cell cell, float minSide)
        {
            if (!cell.Part.Readable) return false;
            if (cell.Triangles == null || cell.Triangles.Count == 0) return false;

            return cell.MaxSide > minSide;
        }

        /// <summary>
        /// 沿包围盒最长轴取中位平面，把每个三角形裁剪到两侧（而不是按三角形分组），
        /// 这样单个跨越整个车长的大三角形也会被切成贴合的小块。
        /// </summary>
        private static bool TrySplit(Cell cell, out Cell first, out Cell second)
        {
            first = null;
            second = null;

            Vector3 size = cell.Bounds.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
            float plane = axis == 0 ? cell.Bounds.center.x : axis == 1 ? cell.Bounds.center.y : cell.Bounds.center.z;

            var left = new List<Triangle>(cell.Triangles.Count);
            var right = new List<Triangle>(cell.Triangles.Count);

            foreach (Triangle triangle in cell.Triangles)
            {
                ClipTriangle(triangle, axis, plane, left, right);
            }

            if (left.Count == 0 || right.Count == 0) return false;

            first = new Cell { Part = cell.Part, Triangles = left, Bounds = ComputeBounds(cell.Part, left) };
            second = new Cell { Part = cell.Part, Triangles = right, Bounds = ComputeBounds(cell.Part, right) };

            // 落在切面上的三角形会被两侧同时保留；若两侧都没在切分轴上缩短，
            // 说明这次切分没有产生新信息，停止细分避免浪费预算。
            float extent = AxisValue(size, axis);
            if (AxisValue(first.Bounds.size, axis) >= extent - 1e-4f ||
                AxisValue(second.Bounds.size, axis) >= extent - 1e-4f)
            {
                first = null;
                second = null;
                return false;
            }

            return true;
        }

        private static void ClipTriangle(Triangle triangle, int axis, float plane, List<Triangle> below, List<Triangle> above)
        {
            ClipPolygon(triangle, axis, plane, false, below);
            ClipPolygon(triangle, axis, plane, true, above);
        }

        /// <summary>
        /// 用平面切三角形，保留一侧并扇形三角化。keepAbove=false 保留小于平面的一侧。
        /// </summary>
        private static void ClipPolygon(Triangle triangle, int axis, float plane, bool keepAbove, List<Triangle> output)
        {
            TriangleCorners polygon = new TriangleCorners(triangle);
            int count = 3;

            // 先统计顶点在平面两侧的分布，全部在保留侧时直接输出原三角形
            int inside = 0;
            for (int i = 0; i < count; i++)
            {
                if (IsInside(polygon.Get(i), axis, plane, keepAbove)) inside++;
            }

            if (inside == 0) return;
            if (inside == count)
            {
                output.Add(triangle);
                return;
            }

            var clipped = new System.Collections.Generic.List<Vector3>(4);
            for (int i = 0; i < count; i++)
            {
                Vector3 current = polygon.Get(i);
                Vector3 next = polygon.Get((i + 1) % count);

                bool currentInside = IsInside(current, axis, plane, keepAbove);
                bool nextInside = IsInside(next, axis, plane, keepAbove);

                if (currentInside) clipped.Add(current);

                if (currentInside != nextInside)
                {
                    float currentDistance = AxisValue(current, axis) - plane;
                    float nextDistance = AxisValue(next, axis) - plane;
                    float denominator = currentDistance - nextDistance;
                    if (Mathf.Abs(denominator) < 1e-9f) continue;

                    clipped.Add(Vector3.Lerp(current, next, currentDistance / denominator));
                }
            }

            if (clipped.Count < 3) return;

            for (int i = 1; i + 1 < clipped.Count; i++)
            {
                output.Add(new Triangle { A = clipped[0], B = clipped[i], C = clipped[i + 1] });
            }
        }

        private static bool IsInside(Vector3 point, int axis, float plane, bool keepAbove)
        {
            float value = AxisValue(point, axis) - plane;
            if (keepAbove) return value >= -PlaneEpsilon;

            return value <= PlaneEpsilon;
        }

        private static float AxisValue(Vector3 point, int axis)
        {
            return axis == 0 ? point.x : axis == 1 ? point.y : point.z;
        }

        private static int CompareCells(Cell left, Cell right)
        {
            int byPart = string.CompareOrdinal(left.Part.Transform.name, right.Part.Transform.name);
            if (byPart != 0) return byPart;

            Vector3 center = left.Bounds.center;
            if (!Mathf.Approximately(center.y, right.Bounds.center.y)) return center.y.CompareTo(right.Bounds.center.y);

            return center.x.CompareTo(right.Bounds.center.x);
        }

        private static void CreateColliders(List<Cell> cells, bool recordUndo)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                Cell cell = cells[i];

                var go = new GameObject($"{ColliderObjectPrefix}{i:00}");
                if (recordUndo) Undo.RegisterCreatedObjectUndo(go, "生成多盒碰撞体");

                go.transform.SetParent(cell.Part.Transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                Vector3 size = cell.Bounds.size;
                var box = go.AddComponent<BoxCollider>();
                box.center = cell.Bounds.center;
                box.size = new Vector3(
                    Mathf.Max(size.x, MinBoxThickness),
                    Mathf.Max(size.y, MinBoxThickness),
                    Mathf.Max(size.z, MinBoxThickness));
                box.isTrigger = false;
            }
        }

        /// <summary>裁剪时先在栈上收集三个顶点，避免为每个三角形分配 List。</summary>
        private struct TriangleCorners
        {
            private Vector3 a;
            private Vector3 b;
            private Vector3 c;

            public TriangleCorners(Triangle triangle)
            {
                a = triangle.A;
                b = triangle.B;
                c = triangle.C;
            }

            public Vector3 Get(int index) => index == 0 ? a : index == 1 ? b : c;
        }

        #endregion
    }
}
