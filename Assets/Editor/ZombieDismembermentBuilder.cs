using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using TopDown.Zombie;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把丧尸模型切成「可断开的部位」并烘焙成网格资产。
    /// 五个丧尸模型的骨架与刚性权重完全一致，所以切分规则只写一次：
    /// 顶点只受一根骨骼影响，按「骨骼集合」就能干净地分出头部、上/下臂、上/下腿，
    /// 再把网格烘焙到承担该肢体的骨骼空间里，运行时把残块放到骨骼当前变换上即可。
    /// 同时生成断口截面片（盖住身体上的破口）并写入预制体上的 <see cref="ZombieDismemberment"/>。
    /// </summary>
    public static class ZombieDismembermentBuilder
    {
        public const string PartFolder = "Assets/Art/ZombieDismember";
        public const string SettingsFolder = "Assets/Data/Zombies";
        public const string SettingsPath = SettingsFolder + "/ZombieDismembermentSettings.asset";

        /// <summary>切口附近多宽的顶点参与截面计算（米）。</summary>
        private const float CapBand = 0.10f;

        private readonly struct PartSpec
        {
            public readonly ZombieSeveredPart Kind;
            public readonly string AnchorBone;
            public readonly string CutBone;
            public readonly string[] GeometryBones;
            public readonly float Mass;

            public PartSpec(ZombieSeveredPart kind, string anchorBone, string cutBone, string[] geometryBones, float mass)
            {
                Kind = kind;
                AnchorBone = anchorBone;
                CutBone = cutBone;
                GeometryBones = geometryBones;
                Mass = mass;
            }
        }

        private static readonly PartSpec[] Specs =
        {
            new PartSpec(ZombieSeveredPart.Head, "Head", "Neck", new[] { "Head" }, 4.5f),
            new PartSpec(ZombieSeveredPart.LeftUpperArm, "LeftUpperArm", "LeftUpperArm", new[] { "LeftUpperArm" }, 3.6f),
            new PartSpec(ZombieSeveredPart.LeftLowerArm, "LeftLowerArm", "LeftLowerArm", new[] { "LeftLowerArm", "LeftHand" }, 2.4f),
            new PartSpec(ZombieSeveredPart.RightUpperArm, "RightUpperArm", "RightUpperArm", new[] { "RightUpperArm" }, 3.6f),
            new PartSpec(ZombieSeveredPart.RightLowerArm, "RightLowerArm", "RightLowerArm", new[] { "RightLowerArm", "RightHand" }, 2.4f),
            new PartSpec(ZombieSeveredPart.LeftUpperLeg, "LeftUpperLeg", "LeftUpperLeg", new[] { "LeftUpperLeg" }, 7.5f),
            new PartSpec(ZombieSeveredPart.LeftLowerLeg, "LeftLowerLeg", "LeftLowerLeg", new[] { "LeftLowerLeg", "LeftFoot" }, 4.5f),
            new PartSpec(ZombieSeveredPart.RightUpperLeg, "RightUpperLeg", "RightUpperLeg", new[] { "RightUpperLeg" }, 7.5f),
            new PartSpec(ZombieSeveredPart.RightLowerLeg, "RightLowerLeg", "RightLowerLeg", new[] { "RightLowerLeg", "RightFoot" }, 4.5f),
        };

        /// <summary>读取蒙皮数据要求模型可读；五个丧尸模型只需打开一次。</summary>
        public static void EnsureMeshReadable(string modelPath)
        {
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null || importer.isReadable) return;

            importer.isReadable = true;
            importer.SaveAndReimport();
        }

        /// <summary>所有丧尸共用的肢解参数资产，缺失时按默认值创建。</summary>
        public static ZombieDismembermentSettings EnsureSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<ZombieDismembermentSettings>(SettingsPath);
            if (settings != null) return settings;

            EnsureFolder(SettingsFolder);
            settings = ScriptableObject.CreateInstance<ZombieDismembermentSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        /// <summary>
        /// 为一个丧尸模型烘焙全部可断部位，并写入 <paramref name="component"/>。
        /// 无法读取网格时只记录错误，不影响预制体其余部分。
        /// </summary>
        public static void Build(string modelPath, Transform visualRoot, ZombieDismemberment component)
        {
            if (component == null || visualRoot == null) return;

            EnsureMeshReadable(modelPath);

            var skin = visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin == null || skin.sharedMesh == null)
            {
                Debug.LogError($"[{nameof(ZombieDismembermentBuilder)}] {modelPath} 找不到蒙皮网格。");
                return;
            }

            Mesh mesh = skin.sharedMesh;
            if (!mesh.isReadable)
            {
                Debug.LogError($"[{nameof(ZombieDismembermentBuilder)}] {mesh.name} 不可读，无法烘焙断肢。");
                return;
            }

            string modelName = Path.GetFileNameWithoutExtension(modelPath);
            string assetPath = $"{PartFolder}/{modelName}_Parts.asset";

            EnsureFolder(PartFolder);
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath))) AssetDatabase.DeleteAsset(assetPath);

            var boneIndexes = new Dictionary<string, int>(skin.bones.Length);
            for (int i = 0; i < skin.bones.Length; i++)
            {
                if (skin.bones[i] == null) continue;
                if (!boneIndexes.ContainsKey(skin.bones[i].name)) boneIndexes[skin.bones[i].name] = i;
            }

            var meshData = new MeshBakeData(mesh, skin.bones.Length);
            var limbs = new List<ZombieSeveredLimb>();
            var meshes = new List<Mesh>();

            foreach (PartSpec spec in Specs)
            {
                if (!TryBakePart(spec, modelName, meshData, boneIndexes, out ZombieSeveredLimb limb, out Mesh partMesh, out Mesh capMesh))
                {
                    Debug.LogWarning($"[{nameof(ZombieDismembermentBuilder)}] {modelName} 的 {spec.Kind} 没有可用几何，已跳过。");
                    continue;
                }

                limbs.Add(limb);
                meshes.Add(partMesh);
                if (capMesh != null) meshes.Add(capMesh);
            }

            if (meshes.Count == 0)
            {
                Debug.LogError($"[{nameof(ZombieDismembermentBuilder)}] {modelName} 没有烘焙出任何断肢网格。");
                return;
            }

            AssetDatabase.CreateAsset(meshes[0], assetPath);            for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], assetPath);
            AssetDatabase.SaveAssets();

            var serialized = new SerializedObject(component);
            serialized.FindProperty("visualRoot").objectReferenceValue = visualRoot;
            serialized.FindProperty("settings").objectReferenceValue = EnsureSettings();

            SerializedProperty partsProperty = serialized.FindProperty("parts");
            partsProperty.arraySize = limbs.Count;

            for (int i = 0; i < limbs.Count; i++)
            {
                ZombieSeveredLimb limb = limbs[i];
                SerializedProperty element = partsProperty.GetArrayElementAtIndex(i);

                element.FindPropertyRelative("kind").enumValueIndex = (int)limb.kind;
                element.FindPropertyRelative("anchorBone").stringValue = limb.anchorBone;
                element.FindPropertyRelative("mesh").objectReferenceValue = limb.mesh;
                element.FindPropertyRelative("capMesh").objectReferenceValue = limb.capMesh;
                element.FindPropertyRelative("cutLocalPosition").vector3Value = limb.cutLocalPosition;
                element.FindPropertyRelative("cutLocalNormal").vector3Value = limb.cutLocalNormal;
                element.FindPropertyRelative("mass").floatValue = limb.mass;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        #region 烘焙

        private static bool TryBakePart(
            PartSpec spec,
            string modelName,
            MeshBakeData data,
            Dictionary<string, int> boneIndexes,
            out ZombieSeveredLimb limb,
            out Mesh partMesh,
            out Mesh capMesh)
        {
            limb = default;
            partMesh = null;
            capMesh = null;

            if (!boneIndexes.TryGetValue(spec.AnchorBone, out int anchorIndex)) return false;

            var boneSet = new HashSet<int>();
            foreach (string boneName in spec.GeometryBones)
            {
                if (boneIndexes.TryGetValue(boneName, out int index)) boneSet.Add(index);
            }

            if (boneSet.Count == 0 || anchorIndex >= data.Bindposes.Length) return false;

            Matrix4x4 bake = data.Bindposes[anchorIndex];

            // 三角形只要有顶点属于这些骨骼就整块切给该部位：断口处不会留下半截面片
            var remap = new Dictionary<int, int>();
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();

            int triangleCount = data.Triangles.Length / 3;
            int mixedTriangles = 0;

            for (int t = 0; t < triangleCount; t++)
            {
                int a = data.Triangles[t * 3];
                int b = data.Triangles[t * 3 + 1];
                int c = data.Triangles[t * 3 + 2];

                bool inA = boneSet.Contains(data.DominantBones[a]);
                bool inB = boneSet.Contains(data.DominantBones[b]);
                bool inC = boneSet.Contains(data.DominantBones[c]);
                if (!inA && !inB && !inC) continue;

                if (!(inA && inB && inC)) mixedTriangles++;

                indices.Add(Remap(a));
                indices.Add(Remap(b));
                indices.Add(Remap(c));
            }

            if (positions.Count < 3) return false;

            int Remap(int source)
            {
                if (remap.TryGetValue(source, out int mapped)) return mapped;

                mapped = positions.Count;
                remap[source] = mapped;

                positions.Add(bake.MultiplyPoint3x4(data.Vertices[source]));
                normals.Add(data.Normals.Length > source
                    ? bake.MultiplyVector(data.Normals[source]).normalized
                    : Vector3.up);
                uvs.Add(data.Uvs.Length > source ? data.Uvs[source] : Vector2.zero);

                return mapped;
            }

            Vector3 cutLocal = Vector3.zero;
            if (boneIndexes.TryGetValue(spec.CutBone, out int cutIndex) && cutIndex != anchorIndex)
            {
                Vector3 cutInMesh = data.Bindposes[cutIndex].inverse.MultiplyPoint3x4(Vector3.zero);
                cutLocal = bake.MultiplyPoint3x4(cutInMesh);
            }

            // 这套骨架每根骨骼的局部 +Y 都是肢体长度轴，切口也垂直于它。
            // 用质心方向算出来会带几度倾斜，盖片就会陷进身体里（头部尤其明显）。
            Vector3 cutNormal = Vector3.up;

            // 有些部位（头部）的骨骼原点和几何根部不重合（颈根在胸腔里、头方块从颈上才开始），
            // 把切面推到几何真正开始的位置，断口才不会悬在身体里。
            float minAlong = float.MaxValue;
            for (int i = 0; i < positions.Count; i++)
            {
                minAlong = Mathf.Min(minAlong, Vector3.Dot(positions[i] - cutLocal, cutNormal));
            }

            bool pushedToGeometry = minAlong > 0.005f;
            if (pushedToGeometry) cutLocal += cutNormal * minAlong;

            partMesh = new Mesh { name = $"{modelName}_{spec.Kind}" };
            partMesh.SetVertices(positions);
            partMesh.SetNormals(normals);
            partMesh.SetUVs(0, uvs);
            partMesh.SetTriangles(indices, 0);
            partMesh.RecalculateBounds();

            capMesh = BuildCapMesh(
                $"{modelName}_{spec.Kind}_Cap",
                positions,
                pushedToGeometry ? data : null,
                bake,
                boneSet,
                cutLocal,
                cutNormal);

            limb = new ZombieSeveredLimb
            {
                kind = spec.Kind,
                anchorBone = spec.AnchorBone,
                mesh = partMesh,
                capMesh = capMesh,
                cutLocalPosition = cutLocal,
                cutLocalNormal = cutNormal,
                mass = spec.Mass,
            };

            Debug.Log($"[{nameof(ZombieDismembermentBuilder)}] {modelName} {spec.Kind}：{indices.Count / 3} 面（跨骨骼 {mixedTriangles} 面），截面半径 {CapRadius(positions, cutLocal, cutNormal):F3}m。");
            return true;
        }

        /// <summary>
        /// 用切口附近的顶点围出截面多边形，做成一个扇形盖片。
        /// 切面被推到几何根部时（头部），改用身体那一侧的截面（胸腔顶面），
        /// 否则盖片会比身体宽出一圈；其余部位直接用自己的截面。
        /// 顶点不足时退回一个圆盘，避免断口直接露出身体内部。
        /// </summary>
        private static Mesh BuildCapMesh(
            string meshName,
            List<Vector3> partPositions,
            MeshBakeData bodyData,
            Matrix4x4 bake,
            HashSet<int> partBones,
            Vector3 cutLocal,
            Vector3 cutNormal)
        {
            Vector3 axis = cutNormal.sqrMagnitude > 1e-6f ? cutNormal.normalized : Vector3.up;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(axis, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, axis).normalized;

            var ring = new List<Vector3>();

            if (bodyData != null) CollectBodyRing(bodyData, bake, partBones, cutLocal, axis, ring);
            if (ring.Count < 3)
            {
                ring.Clear();
                CollectPartRing(partPositions, cutLocal, axis, ring);
            }

            if (ring.Count < 3)
            {
                float radius = CapRadius(partPositions, cutLocal, axis);
                ring.Clear();
                for (int i = 0; i < 12; i++)
                {
                    float angle = i / 12f * Mathf.PI * 2f;
                    ring.Add(side * (Mathf.Cos(angle) * radius) + up * (Mathf.Sin(angle) * radius));
                }
            }

            Vector3 center = Vector3.zero;
            for (int i = 0; i < ring.Count; i++) center += ring[i];
            center /= ring.Count;

            ring.Sort((left, right) =>
            {
                Vector2 a = new Vector2(Vector3.Dot(left - center, side), Vector3.Dot(left - center, up));
                Vector2 b = new Vector2(Vector3.Dot(right - center, side), Vector3.Dot(right - center, up));
                return Mathf.Atan2(a.y, a.x).CompareTo(Mathf.Atan2(b.y, b.x));
            });

            var vertices = new List<Vector3>(ring.Count + 1) { cutLocal + center };
            for (int i = 0; i < ring.Count; i++) vertices.Add(cutLocal + ring[i]);

            var triangles = new List<int>(ring.Count * 3);
            for (int i = 0; i < ring.Count; i++)
            {
                int current = 1 + i;
                int next = 1 + (i + 1) % ring.Count;
                triangles.Add(0);
                triangles.Add(current);
                triangles.Add(next);
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>留在身体上的那一侧、切口附近的顶点（头部就是胸腔顶面）。</summary>
        private static void CollectBodyRing(
            MeshBakeData data,
            Matrix4x4 bake,
            HashSet<int> partBones,
            Vector3 cutLocal,
            Vector3 axis,
            List<Vector3> ring)
        {
            const float band = 0.05f;
            const float maxRadius = 0.34f;

            for (int i = 0; i < data.Vertices.Length; i++)
            {
                if (partBones.Contains(data.DominantBones[i])) continue;

                Vector3 position = bake.MultiplyPoint3x4(data.Vertices[i]);
                Vector3 offset = position - cutLocal;
                float along = Vector3.Dot(offset, axis);
                if (Mathf.Abs(along) > band) continue;

                Vector3 projected = offset - axis * along;
                if (projected.magnitude > maxRadius) continue;

                AddUnique(ring, projected);
            }
        }

        /// <summary>断下来的肢体自己、切口附近的顶点。</summary>
        private static void CollectPartRing(List<Vector3> partPositions, Vector3 cutLocal, Vector3 axis, List<Vector3> ring)
        {
            for (int i = 0; i < partPositions.Count; i++)
            {
                Vector3 offset = partPositions[i] - cutLocal;
                float along = Vector3.Dot(offset, axis);
                if (along < -0.01f || along > CapBand) continue;

                AddUnique(ring, offset - axis * along);
            }
        }

        private static void AddUnique(List<Vector3> ring, Vector3 point)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                if ((ring[i] - point).sqrMagnitude < 1e-6f) return;
            }

            ring.Add(point);
        }

        private static float CapRadius(List<Vector3> positions, Vector3 cutLocal, Vector3 axis)
        {
            float radius = 0f;
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 offset = positions[i] - cutLocal;
                float along = Vector3.Dot(offset, axis);
                if (along < -0.01f || along > CapBand) continue;

                float perpendicular = (offset - axis * along).magnitude;
                if (perpendicular > radius) radius = perpendicular;
            }

            return radius > 0.005f ? radius : 0.06f;
        }

        /// <summary>从网格里取一次蒙皮数据，避免每个部位重复分配。</summary>
        private sealed class MeshBakeData
        {
            public readonly Vector3[] Vertices;
            public readonly Vector3[] Normals;
            public readonly Vector2[] Uvs;
            public readonly int[] Triangles;
            public readonly Matrix4x4[] Bindposes;
            public readonly int[] DominantBones;

            public MeshBakeData(Mesh mesh, int boneCount)
            {
                Vertices = mesh.vertices;
                Normals = mesh.normals;
                Uvs = mesh.uv;
                Triangles = mesh.triangles;
                Bindposes = mesh.bindposes;

                BoneWeight[] weights = mesh.boneWeights;
                DominantBones = new int[Vertices.Length];
                for (int i = 0; i < DominantBones.Length; i++)
                {
                    DominantBones[i] = i < weights.Length ? weights[i].boneIndex0 : 0;

                    if (DominantBones[i] < 0 || DominantBones[i] >= boneCount) DominantBones[i] = 0;
                }
            }
        }

        #endregion

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
