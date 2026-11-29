using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 程序化树用到的材质（不依赖美术资源）：树皮与叶片两份材质，
    /// 共用 TopDown/TreeSurface 着色器，真正的颜色由每棵树的顶点色决定。
    /// 菜单：TopDown/植被/生成树木材质（重建全部）
    /// </summary>
    public static class TreeAssetBuilder
    {
        [MenuItem("TopDown/植被/生成树木材质（重建全部）")]
        private static void BuildAllFromMenu()
        {
            BuildAll();
            Debug.Log($"[{nameof(TreeAssetBuilder)}] 树木材质已生成到 {ProceduralTree.MaterialFolder}");
        }

        [MenuItem("TopDown/植被/重建场景中所有树")]
        private static void RebuildAllTreesInScene()
        {
            ProceduralTree[] trees = Object.FindObjectsOfType<ProceduralTree>(true);
            foreach (ProceduralTree tree in trees)
            {
                Undo.RegisterFullObjectHierarchyUndo(tree.gameObject, "重建树木");
                tree.Rebuild();
                EditorUtility.SetDirty(tree);
            }

            if (trees.Length > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(TreeAssetBuilder)}] 已重建 {trees.Length} 棵树。");
        }

        public static void BuildAll()
        {
            EnsureFolder(ProceduralTree.MaterialFolder);

            Shader shader = Shader.Find("TopDown/TreeSurface");
            if (shader == null)
            {
                Debug.LogError($"[{nameof(TreeAssetBuilder)}] 找不到着色器 TopDown/TreeSurface，请确认 " +
                               "Assets/Shader/Environment/TreeSurface.shader 已导入。");
                return;
            }

            SaveMaterial(ProceduralTree.BarkMaterialName, shader, 0f, 0.06f);
            SaveMaterial(ProceduralTree.FoliageMaterialName, shader, 0f, 0.13f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        /// <summary>材质资产是否已经生成（绘制工具用来提示先建材质）。</summary>
        public static bool MaterialsExist()
        {
            return AssetDatabase.LoadAssetAtPath<Material>(
                       $"{ProceduralTree.MaterialFolder}/{ProceduralTree.BarkMaterialName}.mat") != null
                   && AssetDatabase.LoadAssetAtPath<Material>(
                       $"{ProceduralTree.MaterialFolder}/{ProceduralTree.FoliageMaterialName}.mat") != null;
        }

        private static void SaveMaterial(string materialName, Shader shader, float metallic, float smoothness)
        {
            string path = $"{ProceduralTree.MaterialFolder}/{materialName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_VertexTint", 1f);

            EditorUtility.SetDirty(material);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
