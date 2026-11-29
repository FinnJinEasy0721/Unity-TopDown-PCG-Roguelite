using System.IO;
using TopDown.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 生成撤离点预制体。预制体本身只是一个挂着 <see cref="EvacuationZone"/> 的空物体，
    /// 圆环/光柱/点光都由组件在运行时（以及编辑期预览时）程序化生成，
    /// 这样美术参数改了不需要重新烘焙网格。
    /// 菜单：TopDown/物件/生成撤离点预制体（EvacuationZone）
    /// </summary>
    public static class EvacuationZonePrefabBuilder
    {
        private const string PrefabFolder = "Assets/Prefabs/Objects";
        private const string PrefabPath = PrefabFolder + "/EvacuationZone.prefab";

        [MenuItem("TopDown/物件/生成撤离点预制体（EvacuationZone）")]
        public static void Build()
        {
            if (!Directory.Exists(PrefabFolder)) Directory.CreateDirectory(PrefabFolder);

            var root = new GameObject("EvacuationZone");
            var zone = root.AddComponent<EvacuationZone>();

            // 半径 4m / 驻留 20s 是玩法定稿值；其余表现参数用组件默认值
            var so = new SerializedObject(zone);
            so.FindProperty("radius").floatValue = 4f;
            so.FindProperty("holdSeconds").floatValue = 20f;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (prefab != null)
            {
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
            }

            Debug.Log($"[EvacuationZonePrefabBuilder] 已生成撤离点预制体：{PrefabPath}");
        }
    }
}
