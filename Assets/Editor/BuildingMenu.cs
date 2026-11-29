using System.Collections.Generic;
using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 建筑系统的编辑器入口：生成四类示例、重建街区、生成示例街区、烘焙预制体、开关窗户灯。
    /// 菜单：TopDown/建筑/...
    /// </summary>
    public static class BuildingMenu
    {
        [MenuItem("TopDown/建筑/生成四类示例（各一栋）")]
        private static void CreateFourSamples()
        {
            var root = GameObject.Find("BuildingsPreview");
            if (root == null) root = new GameObject("BuildingsPreview");

            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            BuildingSignTable table = LoadSignTable();
            BuildingKind[] kinds = BuildingPresets.All;

            for (int i = 0; i < kinds.Length; i++)
            {
                var go = new GameObject($"Preview_{kinds[i]}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(i * 22f - 33f, 0f, -85f);

                var building = go.AddComponent<ProceduralBuilding>();
                var so = new SerializedObject(building);
                so.FindProperty("kind").enumValueIndex = (int)kinds[i];
                so.FindProperty("signTable").objectReferenceValue = table;
                so.FindProperty("seed").intValue = 4300 + i * 137;
                so.ApplyModifiedPropertiesWithoutUndo();

                building.Rebuild();
            }

            MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已生成四类示例楼。");
        }

        [MenuItem("TopDown/建筑/重建场景中所有建筑")]
        private static void RebuildAllBuildings()
        {
            ProceduralBuilding[] buildings = Object.FindObjectsOfType<ProceduralBuilding>(true);
            foreach (ProceduralBuilding building in buildings)
            {
                Undo.RegisterFullObjectHierarchyUndo(building.gameObject, "重建建筑");
                building.Rebuild();
                EditorUtility.SetDirty(building);
            }

            if (buildings.Length > 0) MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已重建 {buildings.Length} 栋建筑。");
        }

        [MenuItem("TopDown/建筑/重建街区")]
        private static void RebuildBlocks()
        {
            ProceduralBuildingBlock[] blocks = Object.FindObjectsOfType<ProceduralBuildingBlock>(true);
            foreach (ProceduralBuildingBlock block in blocks) block.Rebuild();

            if (blocks.Length > 0) MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已重建 {blocks.Length} 个街区。");
        }

        [MenuItem("TopDown/建筑/生成示例街区（道路两侧）")]
        private static void CreateExampleBlock()
        {
            ProceduralRoad road = null;
            foreach (ProceduralRoad candidate in Object.FindObjectsOfType<ProceduralRoad>(true))
            {
                if (candidate.gameObject.name == "Road") { road = candidate; break; }
            }

            if (road == null) road = Object.FindObjectOfType<ProceduralRoad>();
            if (road == null)
            {
                Debug.LogError($"[{nameof(BuildingMenu)}] 场景里没有 ProceduralRoad。");
                return;
            }

            ProceduralBuildingBlock[] existing = Object.FindObjectsOfType<ProceduralBuildingBlock>(true);
            ProceduralBuildingBlock block = existing.Length > 0 ? existing[0] : null;

            if (block == null)
            {
                var go = new GameObject("BuildingBlock");
                Undo.RegisterCreatedObjectUndo(go, "创建街区");
                block = go.AddComponent<ProceduralBuildingBlock>();
            }

            var so = new SerializedObject(block);
            so.FindProperty("road").objectReferenceValue = road;
            so.FindProperty("signTable").objectReferenceValue = LoadSignTable();
            so.FindProperty("sides").enumValueIndex = (int)RoadSidewalkSides.Both;
            so.FindProperty("followRoad").boolValue = true;
            so.FindProperty("styleMode").enumValueIndex = (int)BuildingStyleMode.Mixed;
            so.FindProperty("modernRatio").floatValue = 0.7f;
            so.FindProperty("officeWeight").floatValue = 0.1f;
            so.FindProperty("setback").floatValue = 2.5f;
            so.FindProperty("spacing").floatValue = 1.5f;
            so.FindProperty("minWidth").floatValue = 10f;
            so.FindProperty("maxWidth").floatValue = 16f;
            so.FindProperty("minDepth").floatValue = 8f;
            so.FindProperty("maxDepth").floatValue = 13f;
            so.FindProperty("startOffset").floatValue = 2f;
            so.FindProperty("maxCount").intValue = 18;
            so.FindProperty("bakePrefabs").boolValue = true;
            so.FindProperty("seed").intValue = 20261111;
            so.ApplyModifiedPropertiesWithoutUndo();

            block.Rebuild();
            MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 示例街区已生成 {block.BuildingCount} 栋。");
        }

        [MenuItem("TopDown/建筑/生成现代示例（五类现代风）")]
        private static void CreateModernSamples()
        {
            var root = GameObject.Find("ModernPreview");
            if (root == null) root = new GameObject("ModernPreview");

            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            BuildingSignTable table = LoadSignTable();
            BuildingKind[] kinds = BuildingPresets.All;

            for (int i = 0; i < kinds.Length; i++)
            {
                var go = new GameObject($"Modern_{kinds[i]}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(i * 26f - 52f, 0f, -70f);

                var building = go.AddComponent<ProceduralBuilding>();
                var so = new SerializedObject(building);
                so.FindProperty("kind").enumValueIndex = (int)kinds[i];
                so.FindProperty("signTable").objectReferenceValue = table;
                so.FindProperty("seed").intValue = 7000 + i * 211;
                so.FindProperty("usePresetStyle").boolValue = false;
                so.FindProperty("facadeStyle").enumValueIndex = (int)BuildingStyle.Modern;
                so.ApplyModifiedPropertiesWithoutUndo();

                building.Rebuild();
            }

            MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已生成 {kinds.Length} 栋现代示例楼。");
        }

        [MenuItem("TopDown/建筑/烘焙选中建筑为预制体")]
        private static void BakeSelected()
        {
            GameObject selected = Selection.activeGameObject;
            ProceduralBuilding building = selected != null
                ? selected.GetComponentInParent<ProceduralBuilding>()
                : null;

            if (building == null)
            {
                Debug.LogWarning($"[{nameof(BuildingMenu)}] 请先选中一栋 ProceduralBuilding。");
                return;
            }

            building.Rebuild();
            string name = $"{building.Kind}_{building.GetInstanceID():X8}";
            BuildingPrefabBaker.BakeAndReplace(building, name);
            MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已烘焙 {name}.prefab");
        }

        [MenuItem("TopDown/建筑/烘焙场景中所有建筑为预制体")]
        private static void BakeAll()
        {
            ProceduralBuilding[] buildings = Object.FindObjectsOfType<ProceduralBuilding>(true);
            var list = new List<ProceduralBuilding>(buildings);

            int baked = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ProceduralBuilding building = list[i];
                if (building == null) continue;

                building.Rebuild();
                string name = $"{building.Kind}_{building.GetInstanceID():X8}";
                if (BuildingPrefabBaker.BakeAndReplace(building, name) != null) baked++;
            }

            if (baked > 0) MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已烘焙 {baked} 栋建筑预制体。");
        }

        [MenuItem("TopDown/建筑/刷新所有招牌文字")]
        private static void RefreshAllSigns()
        {
            ProceduralBuilding[] buildings = Object.FindObjectsOfType<ProceduralBuilding>(true);
            foreach (ProceduralBuilding building in buildings)
            {
                Undo.RecordObject(building, "刷新招牌文字");
                building.RefreshSignMaterials();
                EditorUtility.SetDirty(building);
            }

            if (buildings.Length > 0) MarkSceneDirty();
            Debug.Log($"[{nameof(BuildingMenu)}] 已刷新 {buildings.Length} 栋建筑的招牌文字（改名字表后用）。");
        }

        [MenuItem("TopDown/建筑/开关所有窗户灯")]
        private static void ToggleAllLights()
        {
            ProceduralBuilding[] buildings = Object.FindObjectsOfType<ProceduralBuilding>(true);
            if (buildings.Length == 0) return;

            bool anyOff = false;
            foreach (ProceduralBuilding building in buildings)
            {
                if (!building.LightsOn) anyOff = true;
            }

            foreach (ProceduralBuilding building in buildings)
            {
                Undo.RecordObject(building, "切换窗户灯");
                building.SetLightsOn(anyOff);
                EditorUtility.SetDirty(building);
            }

            Debug.Log($"[{nameof(BuildingMenu)}] 窗户灯已{(anyOff ? "打开" : "关闭")}（{buildings.Length} 栋）。");
        }

        private static BuildingSignTable LoadSignTable()
        {
            return AssetDatabase.LoadAssetAtPath<BuildingSignTable>(
                $"{BuildingAssetPaths.DataFolder}/BuildingSignTable.asset");
        }

        private static void MarkSceneDirty()
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
    }
}
