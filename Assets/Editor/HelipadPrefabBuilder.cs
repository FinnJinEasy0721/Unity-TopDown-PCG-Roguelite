using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把 IndustrialHelipad（工业直升机停机坪）封装成预制体。
    /// 这个模型不是普通摆件——玩家要靠楼梯走到 5m 高的平台上，所以不能像 <see cref="ObjectPrefabBuilder"/>
    /// 那样只套一个包围盒：平台、楼梯、护栏、支撑腿都要用 MeshCollider 贴合真实几何，
    /// 薄装饰件（灯柱、地面标线、网格护栏）除外。
    /// 菜单：TopDown/物件/生成停机坪预制体（IndustrialHelipad）
    /// </summary>
    public static class HelipadPrefabBuilder
    {
        public const string ModelPath = "Assets/FBX/Object/IndustrialHelipad/IndustrialHelipad.fbx";
        public const string PrefabPath = "Assets/Prefabs/Objects/IndustrialHelipad.prefab";

        /// <summary>隐形楼梯斜面碰撞体的名字。</summary>
        public const string RampName = "StairRamp";

        /// <summary>需要碰撞的部件；其余薄装饰件跳过，避免多余接触面。</summary>
        private static readonly string[] CollisionParts =
        {
            "HP_Deck",            // 起降平台（玩家站的面）
            "HP_Rim",             // 平台外沿
            "HP_Stair",           // 楼梯（含扶手）
            "HP_Stair_Landing",   // 楼梯上口平台
            "HP_Support",         // 支撑结构/支腿
            "HP_Railing_Frame",   // 护栏框架
        };

        [MenuItem("TopDown/物件/生成停机坪预制体（IndustrialHelipad）")]
        private static void BuildFromMenu()
        {
            if (Build()) Debug.Log($"[{nameof(HelipadPrefabBuilder)}] 已生成 {PrefabPath}");
        }

        /// <summary>重新生成停机坪预制体，返回是否成功。</summary>
        public static bool Build()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[{nameof(HelipadPrefabBuilder)}] 找不到模型：{ModelPath}");
                return false;
            }

            EnsureFolder(Path.GetDirectoryName(PrefabPath)?.Replace('\\', '/'));

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                // 展开成普通对象：预制体不再依赖 FBX 的嵌套实例，才能保存 m_Mesh/网格碰撞体覆盖
                PrefabUtility.UnpackPrefabInstance(
                    instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                instance.name = "IndustrialHelipad";
                instance.transform.position = Vector3.zero;

                foreach (Collider existing in instance.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(existing);
                }

                foreach (string partName in CollisionParts)
                {
                    Transform part = FindDeep(instance.transform, partName);
                    var filter = part != null ? part.GetComponent<MeshFilter>() : null;
                    if (filter == null || filter.sharedMesh == null)
                    {
                        Debug.LogWarning($"[{nameof(HelipadPrefabBuilder)}] 部件无网格，已跳过：{partName}");
                        continue;
                    }

                    var collider = part.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh;
                    collider.convex = false;
                }

                BuildStairRamp(instance,
                    FindDeep(instance.transform, "HP_Stair"),
                    FindDeep(instance.transform, "HP_Stair_Landing"));

                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool saved);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        /// <summary>
        /// 楼梯是 0.30m 踏面 + 0.39m 踢面的陡梯，胶囊半径只有 0.32m，直接踩网格会卡在踢面上。
        /// 这里按「踏步前缘连线」（楼梯坡面）加一块隐形斜面：斜面永远不低于可见踏面，
        /// 玩家因此能匀速走上平台，而楼梯网格本身仍保留碰撞体供子弹命中。
        /// </summary>
        private static void BuildStairRamp(GameObject root, Transform stair, Transform landing)
        {
            if (stair == null || landing == null)
            {
                Debug.LogWarning($"[{nameof(HelipadPrefabBuilder)}] 找不到楼梯或上口平台，未生成斜面碰撞。");
                return;
            }

            Bounds stairBounds = RendererBounds(stair);
            Bounds landingBounds = RendererBounds(landing);
            Bounds modelBounds = RendererBounds(root.transform);

            float centerX = stairBounds.center.x;
            float bottomZ = stairBounds.max.z + 0.05f;
            float bottomY = modelBounds.min.y;
            float topZ = landingBounds.max.z - 0.01f;
            float topY = landingBounds.max.y + 0.005f;

            Vector3 bottom = new Vector3(centerX, bottomY, bottomZ);
            Vector3 top = new Vector3(centerX, topY, topZ);
            Vector3 forward = (top - bottom).normalized;

            // 斜面法线（在 YZ 平面内垂直于坡向、朝上）
            Vector3 normal = Vector3.Cross(Vector3.right, forward).normalized;
            if (normal.y < 0f) normal = -normal;

            const float thickness = 0.3f;
            const float lengthMargin = 0.15f;
            float width = Mathf.Max(0.5f, stairBounds.size.x - 0.12f);
            float length = Vector3.Distance(bottom, top) + lengthMargin * 2f;
            Vector3 center = (bottom + top) * 0.5f - normal * (thickness * 0.5f);

            Transform ramp = FindDeep(root.transform, RampName);
            if (ramp == null)
            {
                var rampObject = new GameObject(RampName);
                ramp = rampObject.transform;
                ramp.SetParent(root.transform, true);
            }

            ramp.position = center;
            ramp.rotation = Quaternion.LookRotation(forward, normal);
            ramp.localScale = Vector3.one;

            // 隐形面不能被射击射线打到：放在「Ignore Raycast」层，PlayerWeaponFire 的默认遮罩会跳过它，
            // 但物理碰撞照常，玩家仍然踩得上去。
            int ignoreRaycast = LayerMask.NameToLayer("Ignore Raycast");
            ramp.gameObject.layer = ignoreRaycast >= 0 ? ignoreRaycast : 2;

            var box = ramp.GetComponent<BoxCollider>();
            if (box == null) box = ramp.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(width, thickness, length);
            box.isTrigger = false;

            Debug.Log($"[{nameof(HelipadPrefabBuilder)}] 楼梯斜面：底 ({bottomY:F2},{bottomZ:F2}) → 顶 ({topY:F2},{topZ:F2})，" +
                      $"坡角 {Mathf.Atan2(topY - bottomY, bottomZ - topZ) * Mathf.Rad2Deg:F1}°，尺寸 {box.size}");
        }

        /// <summary>物体及其所有子渲染器的世界包围盒。</summary>
        private static Bounds RendererBounds(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(root.position, Vector3.zero);
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
