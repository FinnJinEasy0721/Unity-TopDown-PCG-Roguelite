#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.Environment
{
    /// <summary>
    /// 把场景里的一栋 <see cref="ProceduralBuilding"/> 烘成独立预制体：
    /// 主体/LOD1/招牌的网格存成 Mesh 资产，预制体存到 Assets/Prefabs/Buildings，
    /// 然后用预制体实例替换原对象（避免网格内嵌进场景导致场景文件膨胀）。
    /// </summary>
    public static class BuildingPrefabBaker
    {
        /// <summary>烘焙并替换，返回新建的预制体实例；失败返回 null。</summary>
        public static GameObject BakeAndReplace(ProceduralBuilding building, string name)
        {
            if (building == null) return null;
            if (string.IsNullOrWhiteSpace(name)) name = building.name;

            EnsureFolder(BuildingAssetPaths.PrefabFolder);
            EnsureFolder(BuildingAssetPaths.MeshFolder);

            PersistMeshes(building, name);
            // CreateAsset 之后必须落盘，否则 SaveAsPrefabAsset 仍会把网格当内嵌数据写进预制体
            AssetDatabase.SaveAssets();

            string prefabPath = $"{BuildingAssetPaths.PrefabFolder}/{name}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            {
                AssetDatabase.DeleteAsset(prefabPath);
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(building.gameObject, prefabPath, out bool saved);
            if (!saved || prefab == null)
            {
                Debug.LogError($"[{nameof(BuildingPrefabBaker)}] 预制体保存失败：{prefabPath}");
                return null;
            }

            Transform parent = building.transform.parent;
            Vector3 position = building.transform.position;
            Quaternion rotation = building.transform.rotation;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            if (instance == null) return null;

            instance.transform.SetPositionAndRotation(position, rotation);
            instance.name = name;

            Object.DestroyImmediate(building.gameObject);
            AssetDatabase.SaveAssets();
            return instance;
        }

        private static void PersistMeshes(ProceduralBuilding building, string name)
        {
            PersistMesh(building.transform.Find(ProceduralBuilding.BodyLod0Name), $"{name}_LOD0");
            PersistMesh(building.transform.Find(ProceduralBuilding.BodyLod1Name), $"{name}_LOD1");

            for (int i = 0; i < building.transform.childCount; i++)
            {
                Transform child = building.transform.GetChild(i);
                if (!child.name.StartsWith(ProceduralBuilding.SignPrefix, System.StringComparison.Ordinal)) continue;
                PersistMesh(child, $"{name}_{child.name}");
            }
        }

        private static void PersistMesh(Transform child, string assetName)
        {
            if (child == null) return;

            var filter = child.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;

            Mesh mesh = filter.sharedMesh;
            if (AssetDatabase.Contains(mesh)) return;

            string path = $"{BuildingAssetPaths.MeshFolder}/{assetName}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);

            AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            // CreateAsset 之后原引用可能失效（重新烘焙同名预制体时尤其明显），
            // 必须重新加载资产并显式赋回，否则预制体会保存成 m_Mesh: {fileID: 0}。
            Mesh persisted = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (persisted != null) filter.sharedMesh = persisted;
            else Debug.LogError($"[{nameof(BuildingPrefabBaker)}] 网格资产创建失败：{path}");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
