using System.IO;
using TMPro;
using TopDown.Controls;
using TopDown.Gameplay;
using TopDown.Interaction;
using TopDown.Player;
using TopDown.UI.Airdrop;
using TopDown.UI.Radial;
using TopDown.Weapon;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 空投系统的资产与预制体安装入口：
    /// · 从 Assets/FBX/Object/Airdrop/MedBox_Low.fbx 生成 AirdropSupplyCrate 预制体；
    /// · 把轮盘、空投选点器、奖励面板装到 Player.prefab 并接好引用。
    ///
    /// 所有资产都通过 AssetDatabase 生成，不手写 .meta / .prefab。
    /// </summary>
    public static class AirdropSystemSetup
    {
        private const string AirdropModelPath = "Assets/FBX/Object/Airdrop/MedBox_Low.fbx";
        private const string AirdropAtlasPath = "Assets/FBX/Object/Airdrop/MedBox_Low_Atlas.png";
        private const string AirdropMaterialPath = "Assets/Art/Supplies/Crate_AirdropModel.mat";
        private const string AirdropPrefabPath = "Assets/Prefabs/Objects/AirdropSupplyCrate.prefab";
        private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        private const string NotoFontPath = "Assets/Data/UI/NotoSansSC UI SDF.asset";
        private const string CatalogPath = "Assets/Data/Weapons/WeaponCatalog.asset";
        private const float ModelScale = 2.2f;

        [MenuItem("TopDown/空投/重建空投箱预制体")]
        public static void RebuildAirdropPrefab()
        {
            GameObject prefab = BuildAirdropPrefab();
            if (prefab == null) return;

            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
        }

        [MenuItem("TopDown/空投/安装到玩家预制体")]
        public static void InstallOnPlayer()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AirdropPrefabPath);
            if (prefab == null)
            {
                prefab = BuildAirdropPrefab();
                if (prefab == null) return;
            }

            Install(prefab);
        }

        [MenuItem("TopDown/空投/重建空投箱并安装到玩家")]
        public static void RebuildAndInstall()
        {
            GameObject prefab = BuildAirdropPrefab();
            if (prefab == null) return;

            Install(prefab);
        }

        // ───────────────────────── 空投箱预制体 ─────────────────────────

        private static GameObject BuildAirdropPrefab()
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(AirdropModelPath);
            if (source == null)
            {
                Debug.LogError($"[{nameof(AirdropSystemSetup)}] 找不到空投模型：{AirdropModelPath}");
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(AirdropMaterialPath) ?? "Assets/Art/Supplies");
            Directory.CreateDirectory(Path.GetDirectoryName(AirdropPrefabPath) ?? "Assets/Prefabs/Objects");

            var root = new GameObject("AirdropSupplyCrate");

            GameObject model = PrefabUtility.InstantiatePrefab(source) as GameObject;
            if (model == null) model = Object.Instantiate(source);
            model.name = "Body";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            // 保留 FBX 根节点的 Z-up→Y-up 旋转，只放大尺寸
            model.transform.localScale = Vector3.Scale(model.transform.localScale, Vector3.one * ModelScale);

            if (PrefabUtility.IsPartOfPrefabInstance(model))
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            Collider[] oldColliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldColliders.Length; i++)
            {
                if (oldColliders[i] != null) Object.DestroyImmediate(oldColliders[i]);
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError($"[{nameof(AirdropSystemSetup)}] 空投模型没有渲染器。");
                Object.DestroyImmediate(root);
                return null;
            }

            // 用模型自带的贴图复制一份可发光的材质，呼吸光才能在运行时点亮
            Texture atlas = AssetDatabase.LoadAssetAtPath<Texture>(AirdropAtlasPath);
            Material template = renderers[0].sharedMaterial;
            Material material = template != null ? new Material(template) : new Material(Shader.Find("Standard"));

            if (atlas != null) material.mainTexture = atlas;
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            material.SetColor("_EmissionColor", Color.black);

            if (AssetDatabase.LoadAssetAtPath<Material>(AirdropMaterialPath) != null)
            {
                AssetDatabase.DeleteAsset(AirdropMaterialPath);
            }

            AssetDatabase.CreateAsset(material, AirdropMaterialPath);

            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sharedMaterial = material;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            Bounds localBounds = ComputeLocalBounds(root.transform);

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = localBounds.center;
            box.size = localBounds.size;

            AirdropCrate crate = root.AddComponent<AirdropCrate>();

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NotoFontPath);

            var serialized = new SerializedObject(crate);
            Transform bodyTransform = renderers[0].transform;

            SetObject(serialized, "body", bodyTransform);
            SetObject(serialized, "glowRenderer", renderers[0]);
            SetFloat(serialized, "spinSpeed", 0f);
            SetFloat(serialized, "glowMin", 0.06f);
            SetFloat(serialized, "glowMax", 0.18f);
            SetObject(serialized, "labelFont", font);
            SetFloat(serialized, "interactRadius", 2.2f);
            SetFloat(serialized, "holdDuration", 1.5f);
            SetColor(serialized, "ringColor", new Color(0.84f, 0.19f, 0.09f, 1f));
            SetFloat(serialized, "ringHeight", localBounds.max.y + 0.42f);
            SetFloat(serialized, "ringRadius", Mathf.Max(localBounds.size.x, localBounds.size.z) * 0.62f);
            SetFloat(serialized, "landingShake", 0.24f);
            SetFloat(serialized, "shakeMaxDistance", 45f);
            SetFloat(serialized, "dustScale", 1f);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Vector3 boxSize = box.size;
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, AirdropPrefabPath);
            Object.DestroyImmediate(root);

            Debug.Log($"[{nameof(AirdropSystemSetup)}] 已生成空投箱预制体：{AirdropPrefabPath}（碰撞盒 {boxSize.x:0.00}×{boxSize.y:0.00}×{boxSize.z:0.00}m）");
            return saved;
        }

        // ───────────────────────── 安装到 Player.prefab ─────────────────────────

        private static void Install(GameObject airdropPrefab)
        {
            if (!File.Exists(PlayerPrefabPath))
            {
                Debug.LogError($"[{nameof(AirdropSystemSetup)}] 找不到玩家预制体：{PlayerPrefabPath}");
                return;
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NotoFontPath);
            WeaponCatalog catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);

            PlayerInputReader input = contents.GetComponent<PlayerInputReader>();
            PlayerWeaponLoadout loadout = contents.GetComponent<PlayerWeaponLoadout>();
            PlayerWeaponFire fire = contents.GetComponent<PlayerWeaponFire>();
            PlayerHealth health = contents.GetComponent<PlayerHealth>();
            PlayerWeaponView weaponView = contents.GetComponent<PlayerWeaponView>();
            TopDown.Audio.PlayerInteractionAudio interactionAudio = contents.GetComponent<TopDown.Audio.PlayerInteractionAudio>();

            AirstrikeController strike = contents.GetComponent<AirstrikeController>();
            if (strike == null) strike = contents.AddComponent<AirstrikeController>();

            var strikeSerialized = new SerializedObject(strike);
            SetObject(strikeSerialized, "airdropPrefab", airdropPrefab);
            SetObject(strikeSerialized, "font", font);
            SetObject(strikeSerialized, "loadout", loadout);
            SetObject(strikeSerialized, "weaponView", weaponView);
            SetObject(strikeSerialized, "health", health);
            SetFloat(strikeSerialized, "cooldownSeconds", 180f);
            SetFloat(strikeSerialized, "minRange", 3f);
            SetFloat(strikeSerialized, "maxRange", 35f);
            SetFloat(strikeSerialized, "maxGroundHeight", 0.45f);
            SetFloat(strikeSerialized, "minGroundNormal", 0.55f);
            SetFloat(strikeSerialized, "skyHeight", 30f);
            SetFloat(strikeSerialized, "fallMinSeconds", 5f);
            SetFloat(strikeSerialized, "fallMaxSeconds", 9f);
            SetFloat(strikeSerialized, "smokeSeconds", 20f);
            SetFloat(strikeSerialized, "crateOffsetMin", 1.2f);
            SetFloat(strikeSerialized, "crateOffsetMax", 2.4f);

            SerializedProperty mask = strikeSerialized.FindProperty("groundMask");
            if (mask != null) mask.intValue = Physics.DefaultRaycastLayers;
            strikeSerialized.ApplyModifiedPropertiesWithoutUndo();

            AirdropRewardModal modal = contents.GetComponent<AirdropRewardModal>();
            if (modal == null) modal = contents.AddComponent<AirdropRewardModal>();

            var modalSerialized = new SerializedObject(modal);
            SetObject(modalSerialized, "font", font);
            SetObject(modalSerialized, "catalog", catalog);
            SetObject(modalSerialized, "loadout", loadout);
            SetObject(modalSerialized, "fire", fire);
            SetObject(modalSerialized, "health", health);
            SetObject(modalSerialized, "interactionAudio", interactionAudio);
            modalSerialized.ApplyModifiedPropertiesWithoutUndo();

            RadialMenuRoot radial = contents.GetComponent<RadialMenuRoot>();
            if (radial == null) radial = contents.AddComponent<RadialMenuRoot>();

            var radialSerialized = new SerializedObject(radial);
            SetObject(radialSerialized, "font", font);
            SetObject(radialSerialized, "inputReader", input);
            SetObject(radialSerialized, "loadout", loadout);
            SetObject(radialSerialized, "airstrike", strike);
            SetObject(radialSerialized, "health", health);

            SerializedProperty actions = radialSerialized.FindProperty("actions");
            if (actions != null)
            {
                actions.arraySize = 8;
                for (int i = 0; i < 8; i++)
                {
                    SerializedProperty element = actions.GetArrayElementAtIndex(i);
                    element.enumValueIndex = i == 0 ? (int)RadialAction.Airstrike : (int)RadialAction.None;
                }
            }
            radialSerialized.ApplyModifiedPropertiesWithoutUndo();

            PlayerController controller = contents.GetComponent<PlayerController>();
            if (controller != null)
            {
                var controllerSerialized = new SerializedObject(controller);
                SetObject(controllerSerialized, "airstrike", strike);
                controllerSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);

            Debug.Log($"[{nameof(AirdropSystemSetup)}] 已把轮盘、空投选点与奖励面板装到 {PlayerPrefabPath}");
        }

        // ───────────────────────── 工具 ─────────────────────────

        private static Bounds ComputeLocalBounds(Transform root)
        {
            Vector3 min = Vector3.positiveInfinity;
            Vector3 max = Vector3.negativeInfinity;
            bool any = false;

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            Matrix4x4 worldToLocal = root.worldToLocalMatrix;

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter == null || filter.sharedMesh == null) continue;

                Matrix4x4 matrix = worldToLocal * filter.transform.localToWorldMatrix;
                Bounds meshBounds = filter.sharedMesh.bounds;
                Vector3 center = meshBounds.center;
                Vector3 extents = meshBounds.extents;

                for (int x = -1; x <= 1; x += 2)
                {
                    for (int y = -1; y <= 1; y += 2)
                    {
                        for (int z = -1; z <= 1; z += 2)
                        {
                            Vector3 local = matrix.MultiplyPoint3x4(center + Vector3.Scale(extents, new Vector3(x, y, z)));
                            min = Vector3.Min(min, local);
                            max = Vector3.Max(max, local);
                            any = true;
                        }
                    }
                }
            }

            if (!any) return new Bounds(Vector3.zero, Vector3.one);

            return new Bounds((min + max) * 0.5f, max - min);
        }

        private static void SetObject(SerializedObject serialized, string name, Object value)
        {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null) property.objectReferenceValue = value;
        }

        private static void SetFloat(SerializedObject serialized, string name, float value)
        {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null) property.floatValue = value;
        }

        private static void SetColor(SerializedObject serialized, string name, Color value)
        {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null) property.colorValue = value;
        }
    }
}
