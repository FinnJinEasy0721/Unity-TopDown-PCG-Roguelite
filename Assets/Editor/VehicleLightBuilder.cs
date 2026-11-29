using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把 <see cref="Vehicle.VehicleLightController"/> 挂到载具预制体上，并按渲染包围盒算好四组车灯的灯位。
    /// 车模只有一整块车身网格、没有独立灯具，所以灯位是数值锚点，运行时再生成灯体。
    /// 菜单：TopDown/载具/生成车灯控制器（全部地面载具）；TopDown/载具/为选中对象生成车灯控制器
    /// </summary>
    public static class VehicleLightBuilder
    {
        public const string PrefabFolder = "Assets/Prefabs/Cars";

        /// <summary>地面载具（飞机与直升机没有车头/刹车灯的语义，不在默认列表里）。</summary>
        private static readonly string[] GroundVehicles =
        {
            "FamilySedan",
            "SUV",
            "Bus",
            "SchoolBus",
            "Ambulance",
            "MusclePoliceCar",
            "BreadVan",
            "Jeep",
            "Truck",
            "Tanker",
        };

        [MenuItem("TopDown/载具/生成车灯控制器（全部地面载具）")]
        private static void BuildAllFromMenu()
        {
            int count = BuildAll();
            Debug.Log($"[{nameof(VehicleLightBuilder)}] 已为 {count} 辆地面载具配置车灯控制器。");
        }

        [MenuItem("TopDown/载具/为选中对象生成车灯控制器", true)]
        private static bool ValidateAddToSelection() => Selection.gameObjects.Length > 0;

        [MenuItem("TopDown/载具/为选中对象生成车灯控制器")]
        private static void AddToSelection()
        {
            foreach (GameObject selected in Selection.gameObjects)
            {
                if (selected == null) continue;

                string path = AssetDatabase.GetAssetPath(selected);
                bool isPrefabAsset = !selected.scene.IsValid() && !string.IsNullOrEmpty(path) &&
                                     path.EndsWith(".prefab");

                if (isPrefabAsset)
                {
                    ConfigurePrefab(path);
                    continue;
                }

                var controller = selected.GetComponent<Vehicle.VehicleLightController>();
                if (controller == null)
                {
                    controller = Undo.AddComponent<Vehicle.VehicleLightController>(selected);
                }
                else
                {
                    Undo.RecordObject(controller, "重算车灯灯位");
                }

                controller.FitAnchorsFromBounds();
                EditorUtility.SetDirty(controller);
                EditorSceneManager.MarkSceneDirty(selected.scene);
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>给全部地面载具预制体配置车灯控制器，返回处理的预制体数量。</summary>
        public static int BuildAll()
        {
            int count = 0;
            foreach (string vehicle in GroundVehicles)
            {
                string path = $"{PrefabFolder}/{vehicle}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    Debug.LogWarning($"[{nameof(VehicleLightBuilder)}] 找不到预制体 {path}，已跳过。");
                    continue;
                }

                if (ConfigurePrefab(path)) count++;
            }

            AssetDatabase.SaveAssets();
            return count;
        }

        private static bool ConfigurePrefab(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var controller = root.GetComponent<Vehicle.VehicleLightController>();
                if (controller == null) controller = root.AddComponent<Vehicle.VehicleLightController>();

                controller.FitAnchorsFromBounds();

                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) return false;

                Debug.Log($"[{nameof(VehicleLightBuilder)}] {root.name} 前灯L {controller.GetAnchor(Vehicle.VehicleLightId.HeadLeft)} " +
                          $"前灯R {controller.GetAnchor(Vehicle.VehicleLightId.HeadRight)} " +
                          $"刹车L {controller.GetAnchor(Vehicle.VehicleLightId.BrakeLeft)} " +
                          $"刹车R {controller.GetAnchor(Vehicle.VehicleLightId.BrakeRight)} " +
                          $"尺寸 {controller.GetLampSize(Vehicle.VehicleLightId.HeadLeft)}");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
