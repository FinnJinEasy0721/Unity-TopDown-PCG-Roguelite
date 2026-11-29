using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把 Assets/FBX/Car 下的载具模型封装成独立预制体，并按模型几何生成贴合的多盒碰撞体
    /// （由 <see cref="VehicleCollisionBuilder"/> 完成）。
    /// 菜单：TopDown/载具/生成载具预制体
    /// </summary>
    public static class CarPrefabBuilder
    {
        public const string ModelRoot = "Assets/FBX/Car";
        public const string PrefabFolder = "Assets/Prefabs/Cars";

        [MenuItem("TopDown/载具/生成载具预制体（重建全部）")]
        private static void BuildFromMenu()
        {
            int count = BuildAll(true);
            Debug.Log($"[{nameof(CarPrefabBuilder)}] 已重建 {count} 个载具预制体到 {PrefabFolder}。");
        }

        [MenuItem("TopDown/载具/生成缺失的载具预制体")]
        private static void BuildMissingFromMenu()
        {
            int count = BuildAll(false);
            Debug.Log($"[{nameof(CarPrefabBuilder)}] 已补生成 {count} 个载具预制体到 {PrefabFolder}。");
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
                string targetPath = $"{PrefabFolder}/{SanitizeFileName(assetName)}.prefab";

                if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(targetPath) != null) continue;

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                try
                {
                    // 展开成普通对象，预制体不再依赖 FBX 的嵌套实例
                    PrefabUtility.UnpackPrefabInstance(
                        instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    instance.name = assetName;
                    instance.transform.position = Vector3.zero;

                    int boxes = VehicleCollisionBuilder.BuildColliders(instance);

                    PrefabUtility.SaveAsPrefabAsset(instance, targetPath, out bool saved);
                    if (saved)
                    {
                        built++;
                        Debug.Log($"[{nameof(CarPrefabBuilder)}] {assetName} → {targetPath} 碰撞盒 {boxes} 个");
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
