using System.Collections.Generic;
using TopDown.Audio;
using TopDown.Interaction;
using TopDown.Player;
using TopDown.UI;
using TopDown.Weapon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 补给箱相关的一次性生成工具：材质、方块预制体、Player 预制体接线、
    /// 武器备弹数值，以及在 SampleScene 里摆几个示例箱子。
    /// 生成后预制体就是普通资产，可以自由复制到场景里逐个改权重。
    /// </summary>
    public static class SupplyCrateSetup
    {
        private const string ArtDir = "Assets/Art/Supplies";
        private const string PrefabDir = "Assets/Prefabs/Objects";
        private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        private const string WeaponCratePath = PrefabDir + "/WeaponSupplyCrate.prefab";
        private const string MedicalCratePath = PrefabDir + "/MedicalSupplyCrate.prefab";
        private const string WeaponDataDir = "Assets/Data/Weapons";
        private const string FontPath = "Assets/Data/UI/HudTech SDF.asset";
        private const string AudioDir = "Assets/AudioLib/25b3889dc0a7ac88/5f684f9feae76b0e";

        private static readonly (string name, int reserve)[] ReserveTable =
        {
            ("AK74", 120),
            ("M4_8", 120),
            ("Bennelli_M4", 32),
            ("Uzi", 100),
            ("M1911", 35),
            ("M249", 200),
            ("M107", 30),
            ("M2_50cal", 300),
            ("RPG7", 3),
        };

        [MenuItem("TopDown/补给/生成补给箱预制体与材质")]
        public static void BuildAll()
        {
            EnsureFolder(ArtDir);
            EnsureFolder(PrefabDir);

            Material weaponMaterial = CreateStandardMaterial(
                ArtDir + "/Crate_Weapon.mat",
                new Color(0.46f, 0.14f, 0.07f),
                new Color(0.62f, 0.10f, 0.03f),
                0.25f,
                0.15f);

            Material medicalMaterial = CreateStandardMaterial(
                ArtDir + "/Crate_Medical.mat",
                new Color(0.82f, 0.84f, 0.80f),
                new Color(0.14f, 0.30f, 0.18f),
                0.15f,
                0.05f);

            Material markMaterial = CreateStandardMaterial(
                ArtDir + "/Crate_Mark.mat",
                new Color(0.055f, 0.06f, 0.055f),
                new Color(0.02f, 0.02f, 0.02f),
                0.2f,
                0.1f);

            Material crossMaterial = CreateStandardMaterial(
                ArtDir + "/Crate_Cross.mat",
                new Color(0.13f, 0.52f, 0.27f),
                new Color(0.16f, 0.72f, 0.34f),
                0.1f,
                0.05f);

            BuildWeaponCrate(weaponMaterial, markMaterial);
            BuildMedicalCrate(medicalMaterial, crossMaterial);
            WirePlayerPrefab();
            WriteReserveAmmo();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SupplyCrateSetup] 补给箱材质、预制体与 Player 接线已完成。");
        }

        [MenuItem("TopDown/补给/在 SampleScene 摆放示例")]
        public static void PlaceSampleCrates()
        {
            GameObject weaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponCratePath);
            GameObject medicalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MedicalCratePath);
            if (weaponPrefab == null || medicalPrefab == null)
            {
                Debug.LogError("[SupplyCrateSetup] 找不到补给箱预制体，先执行「生成补给箱预制体与材质」。");
                return;
            }

            // 用叠加方式打开，避免保存/改动用户当前正在编辑的场景
            const string samplePath = "Assets/Scenes/SampleScene.scene";
            Scene active = SceneManager.GetActiveScene();
            bool alreadyLoaded = active.path == samplePath;
            Scene scene = active;

            if (!alreadyLoaded)
            {
                scene = EditorSceneManager.OpenScene(samplePath, OpenSceneMode.Additive);
                if (!scene.isLoaded)
                {
                    Debug.LogError($"[SupplyCrateSetup] 打不开 {samplePath}。");
                    return;
                }
            }

            PlayerHealth player = FindInScene<PlayerHealth>(scene);
            if (player == null)
            {
                Debug.LogError("[SupplyCrateSetup] SampleScene 里找不到 PlayerHealth，无法定位摆放点。");
                if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
                return;
            }

            GameObject container = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "SupplyCrates") continue;
                container = root;
                break;
            }

            if (container == null)
            {
                container = new GameObject("SupplyCrates");
                SceneManager.MoveGameObjectToScene(container, scene);
            }
            else
            {
                // 重复执行时清掉上一次摆的示例，保持可重复
                for (int i = container.transform.childCount - 1; i >= 0; i--)
                {
                    Object.DestroyImmediate(container.transform.GetChild(i).gameObject);
                }
            }

            Vector3 origin = player.transform.position;
            Vector3 a = FindFreeGround(scene, origin, new Vector3(3.2f, 0f, 2.4f)) ?? origin + new Vector3(3.2f, 0f, 2.4f);
            Vector3 b = FindFreeGround(scene, origin, new Vector3(-3.2f, 0f, 2.4f)) ?? origin + new Vector3(-3.2f, 0f, 2.4f);
            Vector3 c = FindFreeGround(scene, origin, new Vector3(0f, 0f, 4.2f)) ?? origin + new Vector3(0f, 0f, 4.2f);

            GameObject crateA = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefab, container.transform);
            crateA.transform.position = a;
            crateA.transform.rotation = Quaternion.Euler(0f, 18f, 0f);

            GameObject crateB = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefab, container.transform);
            crateB.transform.position = b;
            crateB.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

            GameObject medical = (GameObject)PrefabUtility.InstantiatePrefab(medicalPrefab, container.transform);
            medical.transform.position = c;

            // 同一个预制体，两个实例的权重各不相同（这就是需求里的「场景内概率差异化」）
            ApplyWeights(crateA.GetComponent<WeaponSupplyCrate>(), new[]
            {
                ("AK74", 50f), ("M4_8", 30f), ("Uzi", 20f),
            });

            ApplyWeights(crateB.GetComponent<WeaponSupplyCrate>(), new[]
            {
                ("M1911", 35f), ("Bennelli_M4", 40f), ("M249", 25f),
            });

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log($"[SupplyCrateSetup] 已摆放示例：武器箱 A={a}、武器箱 B={b}、医疗箱={c}。");

            if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }

            return null;
        }

        // ───────────────────────── 预制体 ─────────────────────────

        private static void BuildWeaponCrate(Material bodyMaterial, Material markMaterial)
        {
            var root = new GameObject("WeaponSupplyCrate");
            AddCrateCollider(root);

            Transform body = AddBody(root, bodyMaterial);
            AddChildCube(body, "Band", new Vector3(0f, 0.28f, 0f), new Vector3(1.03f, 0.12f, 1.03f), markMaterial);

            var component = root.AddComponent<WeaponSupplyCrate>();
            var so = new SerializedObject(component);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("glowRenderer").objectReferenceValue = body.GetComponent<MeshRenderer>();
            so.FindProperty("labelFont").objectReferenceValue = LoadFont();
            so.FindProperty("interactRadius").floatValue = 2f;
            so.FindProperty("holdDuration").floatValue = 1.5f;
            so.FindProperty("spinSpeed").floatValue = 12f;
            so.FindProperty("ringColor").colorValue = new Color(0.90f, 0.34f, 0.10f, 1f);

            SerializedProperty drops = so.FindProperty("drops");
            string[][] defaults =
            {
                new[] { "AK74", "30" },
                new[] { "M4_8", "25" },
                new[] { "Uzi", "15" },
                new[] { "Bennelli_M4", "10" },
                new[] { "M249", "8" },
                new[] { "M107", "7" },
                new[] { "RPG7", "5" },
            };

            drops.arraySize = defaults.Length;
            for (int i = 0; i < defaults.Length; i++)
            {
                SerializedProperty entry = drops.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("weapon").objectReferenceValue = LoadWeapon(defaults[i][0]);
                entry.FindPropertyRelative("weight").floatValue = float.Parse(defaults[i][1]);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            SavePrefab(root, WeaponCratePath);
        }

        private static void BuildMedicalCrate(Material bodyMaterial, Material crossMaterial)
        {
            var root = new GameObject("MedicalSupplyCrate");
            AddCrateCollider(root);

            Transform body = AddBody(root, bodyMaterial);
            AddChildCube(body, "CrossA", new Vector3(0f, 0.5f, 0f), new Vector3(0.58f, 0.05f, 0.17f), crossMaterial);
            AddChildCube(body, "CrossB", new Vector3(0f, 0.5f, 0f), new Vector3(0.17f, 0.05f, 0.58f), crossMaterial);

            var component = root.AddComponent<MedicalSupplyCrate>();
            var so = new SerializedObject(component);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("glowRenderer").objectReferenceValue = body.GetComponent<MeshRenderer>();
            so.FindProperty("labelFont").objectReferenceValue = LoadFont();
            so.FindProperty("interactRadius").floatValue = 2f;
            so.FindProperty("holdDuration").floatValue = 1.5f;
            so.FindProperty("ringColor").colorValue = new Color(0.36f, 0.86f, 0.48f, 1f);
            so.FindProperty("charges").intValue = 2;
            so.FindProperty("healPercentOfMax").floatValue = 0.35f;
            so.FindProperty("healSeconds").floatValue = 1.5f;
            so.ApplyModifiedPropertiesWithoutUndo();

            SavePrefab(root, MedicalCratePath);
        }

        private static void AddCrateCollider(GameObject root)
        {
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.4f, 0f);
            collider.size = new Vector3(0.8f, 0.8f, 0.8f);
        }

        private static Transform AddBody(GameObject root, Material material)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            body.transform.localScale = Vector3.one * 0.8f;
            body.GetComponent<MeshRenderer>().sharedMaterial = material;
            return body.transform;
        }

        private static void AddChildCube(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPosition;
            cube.transform.localScale = localScale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static void SavePrefab(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        // ───────────────────────── Player 预制体 ─────────────────────────

        private static void WirePlayerPrefab()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (contents == null)
            {
                Debug.LogError($"[SupplyCrateSetup] 打不开 {PlayerPrefabPath}。");
                return;
            }

            // 开局只有一把手枪：清空其它槽位，3 号槽放 M1911
            var loadout = contents.GetComponent<PlayerWeaponLoadout>();
            if (loadout != null)
            {
                var loadoutSo = new SerializedObject(loadout);
                SerializedProperty slots = loadoutSo.FindProperty("slots");
                WeaponDefinition pistol = LoadWeapon("M1911");

                for (int i = 0; i < slots.arraySize; i++)
                {
                    slots.GetArrayElementAtIndex(i).objectReferenceValue = i == 2 ? pistol : null;
                }

                loadoutSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 旧的装备存档读取：主菜单装备面板已下线，这里直接移除，避免旧存档把武器槽覆盖回 5 把枪
            foreach (PlayerLoadoutBootstrap bootstrap in contents.GetComponents<PlayerLoadoutBootstrap>())
            {
                Object.DestroyImmediate(bootstrap, true);
            }

            var inputReader = contents.GetComponent<TopDown.Controls.PlayerInputReader>();
            var health = contents.GetComponent<PlayerHealth>();
            var controller = contents.GetComponent<PlayerController>();
            var fire = contents.GetComponent<PlayerWeaponFire>();

            var interactor = contents.GetComponent<PlayerInteractor>();
            if (interactor == null) interactor = contents.AddComponent<PlayerInteractor>();

            var pickup = contents.GetComponent<PlayerWeaponPickup>();
            if (pickup == null) pickup = contents.AddComponent<PlayerWeaponPickup>();

            var interactionAudio = contents.GetComponent<PlayerInteractionAudio>();
            if (interactionAudio == null) interactionAudio = contents.AddComponent<PlayerInteractionAudio>();

            WeaponSwapModal modal = contents.GetComponentInChildren<WeaponSwapModal>(true);
            if (modal == null)
            {
                var modalObject = new GameObject("WeaponSwapModal");
                modalObject.transform.SetParent(contents.transform, false);
                modal = modalObject.AddComponent<WeaponSwapModal>();
            }

            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("inputReader").objectReferenceValue = inputReader;
            interactorSo.FindProperty("health").objectReferenceValue = health;
            interactorSo.FindProperty("controller").objectReferenceValue = controller;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            if (controller != null)
            {
                var controllerSo = new SerializedObject(controller);
                SerializedProperty reference = controllerSo.FindProperty("interactor");
                if (reference != null)
                {
                    reference.objectReferenceValue = interactor;
                    controllerSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var pickupSo = new SerializedObject(pickup);
            pickupSo.FindProperty("loadout").objectReferenceValue = loadout;
            pickupSo.FindProperty("fire").objectReferenceValue = fire;
            pickupSo.FindProperty("modal").objectReferenceValue = modal;
            pickupSo.FindProperty("interactionAudio").objectReferenceValue = interactionAudio;
            pickupSo.ApplyModifiedPropertiesWithoutUndo();

            var audioSo = new SerializedObject(interactionAudio);
            audioSo.FindProperty("pickupClip").objectReferenceValue = LoadClip("ui_menu_button_confirm_02");
            audioSo.FindProperty("healClip").objectReferenceValue = LoadClip("ui_menu_button_confirm_05");
            audioSo.FindProperty("modalOpenClip").objectReferenceValue = LoadClip("ui_menu_button_confirm_12");
            audioSo.FindProperty("selectClip").objectReferenceValue = LoadClip("ui_menu_button_confirm_09");
            audioSo.ApplyModifiedPropertiesWithoutUndo();

            var modalSo = new SerializedObject(modal);
            modalSo.FindProperty("font").objectReferenceValue = LoadFont();
            modalSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            AssetDatabase.ImportAsset(PlayerPrefabPath, ImportAssetOptions.ForceUpdate);
        }

        // ───────────────────────── 数据 ─────────────────────────

        private static void WriteReserveAmmo()
        {
            foreach ((string name, int reserve) in ReserveTable)
            {
                WeaponDefinition definition = LoadWeapon(name);
                if (definition == null) continue;

                var so = new SerializedObject(definition);
                SerializedProperty property = so.FindProperty("combat.reserveAmmo");
                if (property == null)
                {
                    Debug.LogWarning($"[SupplyCrateSetup] {name} 找不到 combat.reserveAmmo 字段，跳过。");
                    continue;
                }

                property.intValue = reserve;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(definition);
            }
        }

        // ───────────────────────── 场景示例 ─────────────────────────

        private static void ApplyWeights(WeaponSupplyCrate crate, (string weapon, float weight)[] entries)
        {
            if (crate == null) return;

            var so = new SerializedObject(crate);
            SerializedProperty drops = so.FindProperty("drops");
            drops.arraySize = entries.Length;

            for (int i = 0; i < entries.Length; i++)
            {
                SerializedProperty entry = drops.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("weapon").objectReferenceValue = LoadWeapon(entries[i].weapon);
                entry.FindPropertyRelative("weight").floatValue = entries[i].weight;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Vector3? FindFreeGround(Scene scene, Vector3 origin, Vector3 offset)
        {
            Vector3 target = origin + offset;
            RaycastHit[] hits = Physics.RaycastAll(target + Vector3.up * 6f, Vector3.down, 12f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            RaycastHit best = default;
            float bestDistance = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.gameObject.scene != scene) continue;
                if (hit.distance >= bestDistance) continue;

                bestDistance = hit.distance;
                best = hit;
                found = true;
            }

            if (!found || best.normal.y < 0.75f) return null;

            Vector3 ground = best.point;
            Collider[] overlaps = Physics.OverlapCapsule(
                ground + Vector3.up * 0.4f,
                ground + Vector3.up * 1.1f,
                0.42f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider overlap = overlaps[i];
                if (overlap == null || overlap.gameObject.scene != scene) continue;
                if (overlap.bounds.max.y <= ground.y + 0.08f) continue; // 地面本身
                return null;
            }

            return ground;
        }

        // ───────────────────────── 资产工具 ─────────────────────────

        private static Material CreateStandardMaterial(
            string path, Color albedo, Color emission, float metallic, float smoothness)
        {
            Shader shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.SetColor("_Color", albedo);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Glossiness", smoothness);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = material.shader;
                existing.CopyPropertiesFromMaterial(material);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(material);
                return existing;
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static WeaponDefinition LoadWeapon(string name)
        {
            return AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{WeaponDataDir}/{name}.asset");
        }

        private static TMPro.TMP_FontAsset LoadFont()
        {
            return AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(FontPath);
        }

        private static AudioClip LoadClip(string name)
        {
            return AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/{name}.wav");
        }
    }
}
