using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 树的网格标记为 DontSave（不占场景体积），而编辑器里打开场景不会触发 OnEnable，
    /// 所以这里在场景打开 / 脚本重载后补一次「网格为空的树重建」，
    /// 否则切场景或重新编译后所有树都会变成看不见的空 MeshFilter。
    /// 运行时不用管：Play Mode 下 OnEnable 会自己重建。
    /// </summary>
    [InitializeOnLoad]
    internal static class TreeSceneRebuilder
    {
        static TreeSceneRebuilder()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.delayCall += RebuildMissingMeshes;
        }

        private static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
        {
            // 场景已经完全加载，这里同步补一次最稳（delayCall 在某些脚本执行时机里不一定被跑到）
            RebuildMissingMeshes();

            EditorApplication.delayCall -= RebuildMissingMeshes;
            EditorApplication.delayCall += RebuildMissingMeshes;
        }

        private static void RebuildMissingMeshes()
        {
            if (Application.isPlaying) return;

            int rebuilt = 0;
            ProceduralTree[] trees = Object.FindObjectsOfType<ProceduralTree>(true);

            for (int i = 0; i < trees.Length; i++)
            {
                ProceduralTree tree = trees[i];
                if (tree == null) continue;

                MeshFilter filter = tree.GetComponentInChildren<MeshFilter>(true);
                if (filter != null && filter.sharedMesh != null) continue;

                tree.Rebuild();
                rebuilt++;
            }

            if (rebuilt > 0)
            {
                Debug.Log($"[{nameof(TreeSceneRebuilder)}] 已按参数重建 {rebuilt} 棵树的网格。");
            }
        }
    }
}
