using System.IO;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把 M2_50cal 从「可携带武器」改成「固定重机枪」预制体。
    /// 模型自带的三脚架留在原地，枪身通过一根枢轴立柱抬到腰/胸高（原模型的枪只有 0.41m 高，
    /// 站姿够不到握把），玩家站在两条后腿之间上枪。
    /// 菜单：TopDown/武器/生成固定机枪预制体（M2_50cal）
    /// </summary>
    public static class MountedGunPrefabBuilder
    {
        public const string ModelPath = "Assets/Low Poly Weapons VOL.1/Models/M2_50cal.fbx";
        public const string DefinitionPath = "Assets/Data/Weapons/M2_50cal.asset";
        public const string PrefabFolder = "Assets/Prefabs/Weapons";
        public const string PrefabPath = PrefabFolder + "/M2_50cal_Mounted.prefab";
        public const string MountMaterialPath = "Assets/Materials/MountedGunMount.mat";
        public const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";

        /// <summary>枪身相对三脚架抬起的高度（米）。</summary>
        private const float GunLift = 0.62f;

        /// <summary>玩家站位：挂在枢轴下，跟着枪身一起绕枢轴转（真实射手会跟着枪走），离枢轴的距离。</summary>
        private const float MountDistance = 0.92f;

        /// <summary>双手在枪身尾部的左右偏移。</summary>
        private const float HandSpread = 0.135f;

        [MenuItem("TopDown/武器/生成固定机枪预制体（M2_50cal）")]
        private static void BuildFromMenu()
        {
            string path = Build();
            Debug.Log($"[{nameof(MountedGunPrefabBuilder)}] 已生成 {path}，并把交互提示 HUD 挂到 Player.prefab。");
        }

        public static string Build()
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var definition = AssetDatabase.LoadAssetAtPath<TopDown.Weapon.WeaponDefinition>(DefinitionPath);
            if (modelAsset == null || definition == null)
            {
                Debug.LogError($"[{nameof(MountedGunPrefabBuilder)}] 缺少模型 {ModelPath} 或数据 {DefinitionPath}");
                return null;
            }

            EnsureFolder(PrefabFolder);
            EnsureFolder("Assets/Materials");

            Material mountMaterial = LoadOrCreateMountMaterial();

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            try
            {
                PrefabUtility.UnpackPrefabInstance(
                    instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                instance.name = "M2_50cal_Mounted";
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;

                // 资源包里的标注对象，没用
                Transform editorHelper = instance.transform.Find("CINEMA_4D_Editor");
                if (editorHelper != null) Object.DestroyImmediate(editorHelper.gameObject);

                Transform tripod = instance.transform.Find("M2");
                Transform pivot = tripod != null ? tripod.Find("1") : null;
                Transform gunTransform = pivot != null ? pivot.Find("Gun") : null;
                Transform trigger = gunTransform != null ? gunTransform.Find("Trigger") : null;

                if (pivot == null || gunTransform == null)
                {
                    Debug.LogError($"[{nameof(MountedGunPrefabBuilder)}] 模型层级不符合预期（缺少 M2/1/Gun）。");
                    return null;
                }

                // 抬升前先量好几何，抬升后这些相对枢轴的偏移依然成立
                Renderer gunRenderer = gunTransform.GetComponent<Renderer>();
                Bounds gunBounds = gunRenderer != null ? gunRenderer.bounds : new Bounds(Vector3.zero, Vector3.one);
                Vector3 pivotWorld = pivot.position;
                float pivotHeight = pivot.localPosition.y;
                Vector3 triggerWorld = trigger != null ? trigger.position : gunBounds.center;

                Vector3 muzzleLocal = new Vector3(
                    gunBounds.center.x - pivotWorld.x,
                    gunBounds.center.y - pivotWorld.y,
                    gunBounds.min.z - pivotWorld.z);

                Vector3 handLocal = new Vector3(
                    0f,
                    gunBounds.max.y - pivotWorld.y - 0.02f,
                    gunBounds.max.z - pivotWorld.z - 0.06f);

                // 枪身抬高：三脚架不动，只移动枢轴
                Vector3 pivotLocal = pivot.localPosition;
                pivot.localPosition = new Vector3(pivotLocal.x, pivotLocal.y + GunLift, pivotLocal.z);

                BuildMountPost(instance.transform, pivotHeight, pivotHeight + GunLift, mountMaterial);

                Transform muzzle = CreateMarker(pivot, "Muzzle", muzzleLocal);
                Transform handRight = CreateMarker(pivot, "HandRight", handLocal + Vector3.right * HandSpread);
                Transform handLeft = CreateMarker(pivot, "HandLeft", handLocal + Vector3.left * HandSpread);

                // 站位挂在枢轴下：枪转多少，人跟着绕多少，双手才够得到握把
                Vector3 mountLocal = new Vector3(0f, -(pivotHeight + GunLift), MountDistance);
                Transform mountPoint = CreateMarker(pivot, "MountPoint", mountLocal);

                var mountedGun = instance.GetComponent<TopDown.Weapon.MountedGun>();
                if (mountedGun == null) mountedGun = instance.AddComponent<TopDown.Weapon.MountedGun>();

                var serialized = new SerializedObject(mountedGun);
                serialized.FindProperty("definition").objectReferenceValue = definition;
                serialized.FindProperty("yawPivot").objectReferenceValue = pivot;
                serialized.FindProperty("muzzle").objectReferenceValue = muzzle;
                serialized.FindProperty("handRight").objectReferenceValue = handRight;
                serialized.FindProperty("handLeft").objectReferenceValue = handLeft;
                serialized.FindProperty("mountPoint").objectReferenceValue = mountPoint;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool saved);
                if (!saved)
                {
                    Debug.LogError($"[{nameof(MountedGunPrefabBuilder)}] 保存失败：{PrefabPath}");
                    return null;
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }

            AssetDatabase.SaveAssets();
            EnsureHudOnPlayer();
            return PrefabPath;
        }

        /// <summary>
        /// 枢轴立柱：把枪身托到腰高。圆柱从三脚架顶面（抬升前的枢轴高度）伸到抬升后的枢轴位置。
        /// </summary>
        private static void BuildMountPost(Transform parent, float bottomY, float topY, Material material)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "MountPost";
            post.transform.SetParent(parent, false);

            float height = Mathf.Max(0.05f, topY - bottomY);
            post.transform.localPosition = new Vector3(0f, (bottomY + topY) * 0.5f, 0f);
            post.transform.localRotation = Quaternion.identity;
            post.transform.localScale = new Vector3(0.16f, height * 0.5f, 0.16f);

            Renderer renderer = post.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;

            Collider collider = post.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
        }

        private static Transform CreateMarker(Transform parent, string name, Vector3 localPosition)
        {
            var marker = new GameObject(name);
            marker.transform.SetParent(parent, false);
            marker.transform.localPosition = localPosition;
            marker.transform.localRotation = Quaternion.identity;
            marker.transform.localScale = Vector3.one;
            return marker.transform;
        }

        private static Material LoadOrCreateMountMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MountMaterialPath);
            if (material != null) return material;

            Shader shader = Shader.Find("Standard");
            if (shader == null) return null;

            material = new Material(shader) { name = "MountedGunMount" };
            material.color = new Color(0.21f, 0.22f, 0.23f, 1f);
            material.SetFloat("_Glossiness", 0.25f);
            material.SetFloat("_Metallic", 0.55f);

            AssetDatabase.CreateAsset(material, MountMaterialPath);
            return material;
        }

        /// <summary>确保 Player.prefab 上有局内 HUD 组合根（幂等）；它会在 Awake 里自己解析玩家组件。</summary>
        private static void EnsureHudOnPlayer()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath) == null) return;

            GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (player.GetComponent<TopDown.UI.Hud.HudRoot>() == null)
                {
                    player.AddComponent<TopDown.UI.Hud.HudRoot>();
                    PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath, out _);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(player);
            }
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
    }
}
