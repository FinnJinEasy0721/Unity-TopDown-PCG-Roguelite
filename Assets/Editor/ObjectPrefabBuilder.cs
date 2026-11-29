using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把 Assets/FBX/Object 下的静态摆件（路障锥、垃圾桶等）封装成独立预制体。
    /// 模型完全解包后不再依赖 FBX 的嵌套实例，并按渲染包围盒生成一个贴合地面的 BoxCollider。
    /// 菜单：TopDown/物件/生成物件预制体（重建全部）；TopDown/物件/生成缺失的物件预制体
    /// </summary>
    public static class ObjectPrefabBuilder
    {
        public const string ModelRoot = "Assets/FBX/Object";
        public const string PrefabFolder = "Assets/Prefabs/Objects";

        /// <summary>
        /// 需要专用碰撞（可走台阶、多层结构等）的模型，由各自的 Builder 生成预制体。
        /// 这里跳过，避免「重建全部」把它们的碰撞体覆盖成一个包围盒。
        /// </summary>
        private static readonly string[] ExcludedModels =
        {
            "IndustrialHelipad", // HelipadPrefabBuilder：平台/楼梯用 MeshCollider + 隐形斜面
        };

        [MenuItem("TopDown/物件/生成物件预制体（重建全部）")]
        private static void BuildFromMenu()
        {
            int count = BuildAll(true);
            Debug.Log($"[{nameof(ObjectPrefabBuilder)}] 已重建 {count} 个物件预制体到 {PrefabFolder}。");
        }

        [MenuItem("TopDown/物件/生成缺失的物件预制体")]
        private static void BuildMissingFromMenu()
        {
            int count = BuildAll(false);
            Debug.Log($"[{nameof(ObjectPrefabBuilder)}] 已补生成 {count} 个物件预制体到 {PrefabFolder}。");
        }

        /// <summary>
        /// 扫描模型目录并逐个生成预制体，返回生成数量。
        /// </summary>
        /// <param name="overwrite">false 时已存在的预制体跳过，只补缺失的。</param>
        public static int BuildAll(bool overwrite = true)
        {
            EnsureFolder(PrefabFolder);

            int built = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) continue;

                string assetName = Path.GetFileNameWithoutExtension(path);
                if (Array.IndexOf(ExcludedModels, assetName) >= 0) continue;

                string targetPath = $"{PrefabFolder}/{SanitizeFileName(assetName)}.prefab";

                if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(targetPath) != null) continue;

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                try
                {
                    PrefabUtility.UnpackPrefabInstance(
                        instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    instance.name = assetName;
                    instance.transform.position = Vector3.zero;

                    BoxCollider collider = FitBoxCollider(instance);

                    PrefabUtility.SaveAsPrefabAsset(instance, targetPath, out bool saved);
                    if (saved)
                    {
                        built++;
                        string size = collider != null
                            ? $"碰撞盒 {collider.size.x:F2}×{collider.size.y:F2}×{collider.size.z:F2}"
                            : "无碰撞盒";
                        Debug.Log($"[{nameof(ObjectPrefabBuilder)}] {assetName} → {targetPath} {size}");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }

            AssetDatabase.SaveAssets();
            return built;
        }

        /// <summary>
        /// 给物件挂一个包住全部渲染网格的 BoxCollider。
        /// 模型根节点通常带 270° 的 Z-up→Y-up 旋转，因此先把世界包围盒的八角点反算回根局部空间再定盒，
        /// 否则盒子的朝向会跟着根节点一起转错。
        /// </summary>
        private static BoxCollider FitBoxCollider(GameObject root)
        {
            foreach (Collider existing in root.GetComponents<Collider>())
            {
                UnityEngine.Object.DestroyImmediate(existing);
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return null;

            Bounds worldBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                worldBounds.Encapsulate(renderers[i].bounds);
            }

            Transform rootTransform = root.transform;
            Vector3 min = Vector3.positiveInfinity;
            Vector3 max = Vector3.negativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 world = worldBounds.center + Vector3.Scale(
                    worldBounds.extents,
                    new Vector3(
                        (corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f));

                Vector3 local = rootTransform.InverseTransformPoint(world);
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }

            var collider = root.AddComponent<BoxCollider>();
            collider.center = (min + max) * 0.5f;
            collider.size = max - min;
            return collider;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static string SanitizeFileName(string fileName)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(invalid, '_');
            }

            return fileName;
        }
    }
}
