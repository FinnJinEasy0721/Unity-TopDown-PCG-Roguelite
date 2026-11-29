using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using TopDown.Zombie;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 生成丧尸预制体、统一的属性资产与场景预置。
    /// <c>Assets/FBX/People/Zombie</c> 下的五个丧尸模型与玩家共用同一套 19 根骨骼
    /// （同名、同肢体长度），所以每个模型只需要一个预制体，骨骼引用按名字自动绑定；
    /// 五个预制体共用一份 <c>ZombieStandard</c>，属性、体型完全一致，区别只有外观。
    /// 菜单：TopDown/丧尸/重建预制体与变体；TopDown/丧尸/在场景重建丧尸（替换已有）
    /// </summary>
    public static class ZombiePrefabBuilder
    {
        public const string ModelFolder = "Assets/FBX/People/Zombie";
        public const string PrefabFolder = "Assets/Prefabs/Zombies";
        public const string DefinitionFolder = "Assets/Data/Zombies";
        /// <summary>所有丧尸共用这一份属性资产，变体之间只有模型不同。</summary>
        public const string DefinitionName = "ZombieStandard";
        public const string NoFrictionMaterial = "Assets/Data/PlayerNoFriction.physicMaterial";
        public const string SceneRootName = "Zombies";

        /// <summary>视觉高度归一化的缩放上下限，避免配件特别夸张的模型被压得太小。</summary>
        public const float MinVisualScale = 0.9f;
        public const float MaxVisualScale = 1.1f;

        /// <summary>场景预置表：模型 + 出生点。属性全部取 <see cref="DefinitionName"/>。</summary>
        private static readonly SceneSpawn[] SceneSpawns =
        {
            new SceneSpawn("Zombie_Civilian_Jacket", new Vector3(-8f, 0f, -4f)),
            new SceneSpawn("Zombie_Civilian_Tee", new Vector3(7f, 0f, -5f)),
            new SceneSpawn("Zombie_Nurse", new Vector3(0.5f, 0f, -8f)),
            new SceneSpawn("Zombie_Police", new Vector3(-11f, 0f, 4f)),
            new SceneSpawn("Zombie_Civilian_Tee", new Vector3(12f, 0f, -3f)),
            new SceneSpawn("Zombie_Soldier", new Vector3(-8f, 0f, 9f)),
        };

        private readonly struct SceneSpawn
        {
            public readonly string Model;
            public readonly Vector3 Position;

            public SceneSpawn(string model, Vector3 position)
            {
                Model = model;
                Position = position;
            }
        }

        private static string DefinitionPath => $"{DefinitionFolder}/{DefinitionName}.asset";

        [MenuItem("TopDown/丧尸/重建预制体与变体")]
        public static void BuildAllMenu()
        {
            BuildDefinitions();
            int prefabs = BuildPrefabs();
            AssetDatabase.SaveAssets();
            Debug.Log($"[ZombiePrefabBuilder] 已生成 {prefabs} 个丧尸预制体、统一属性 {DefinitionName}。");
        }

        [MenuItem("TopDown/丧尸/在场景重建丧尸（替换已有）")]
        public static void PlaceInSceneMenu()
        {
            int count = PlaceInScene();
            Debug.Log($"[ZombiePrefabBuilder] 已在场景中重建 {count} 只丧尸。");
        }

        /// <summary>
        /// 为 <see cref="ModelFolder"/> 下每个丧尸模型生成一个预制体，返回生成数量。
        /// 五个模型的身体骨架完全一致，高度差只来自帽子/头盔等配件，所以先量一遍包围盒，
        /// 取中位数作为统一视觉高度，再给每个模型算一个 visualScale 补偿掉配件带来的高矮差。
        /// </summary>
        public static int BuildPrefabs()
        {
            EnsureFolder(PrefabFolder);

            var models = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;

                models.Add(path);
            }

            float targetHeight = ResolveTargetHeight(models);

            int built = 0;
            foreach (string path in models)
            {
                if (BuildPrefab(path, targetHeight)) built++;
            }

            return built;
        }

        /// <summary>所有模型的渲染高度中位数；没有模型时退回 1.84m。</summary>
        private static float ResolveTargetHeight(List<string> models)
        {
            var heights = new List<float>(models.Count);
            foreach (string path in models)
            {
                float height = MeasureModelHeight(path);
                if (height > 0.01f) heights.Add(height);
            }

            if (heights.Count == 0) return 1.84f;

            heights.Sort();
            return heights[heights.Count / 2];
        }

        /// <summary>模型在缩放 1 时的渲染包围盒高度（米）。</summary>
        private static float MeasureModelHeight(string modelPath)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (fbx == null) return 0f;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) return 0f;

                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                return bounds.size.y;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        /// <summary>从单个模型生成丧尸预制体（骨骼引用按名字自动绑定）。</summary>
        private static bool BuildPrefab(string modelPath, float targetHeight)
        {
            // 断肢烘焙需要读取顶点与骨骼权重，先把模型的 Read/Write 打开
            ZombieDismembermentBuilder.EnsureMeshReadable(modelPath);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (fbx == null)
            {
                Debug.LogError($"[{nameof(ZombiePrefabBuilder)}] 找不到模型：{modelPath}");
                return false;
            }

            string assetName = Path.GetFileNameWithoutExtension(modelPath);
            string prefabPath = $"{PrefabFolder}/{assetName}.prefab";

            var wrapper = new GameObject(assetName);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            visual.name = "Visual";
            visual.transform.SetParent(wrapper.transform, false);
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            // 按包围盒高度做视觉归一化：帽子/头盔更高的模型缩一点，让所有丧尸看起来一样高
            Renderer[] visualRenderers = visual.GetComponentsInChildren<Renderer>(true);
            float modelHeight = 0f;
            if (visualRenderers.Length > 0)
            {
                Bounds visualBounds = visualRenderers[0].bounds;
                for (int i = 1; i < visualRenderers.Length; i++) visualBounds.Encapsulate(visualRenderers[i].bounds);
                modelHeight = visualBounds.size.y;
            }

            float visualScale = modelHeight > 0.01f
                ? Mathf.Clamp(targetHeight / modelHeight, MinVisualScale, MaxVisualScale)
                : 1f;
            visual.transform.localScale = Vector3.one * visualScale;

            var body = wrapper.AddComponent<Rigidbody>();
            body.mass = 60f;
            body.drag = 0f;
            body.angularDrag = 0.05f;
            body.useGravity = true;
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var capsule = wrapper.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.9f, 0f);
            capsule.height = 1.8f;
            capsule.radius = 0.32f;
            capsule.direction = 1;
            var physicMaterial = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(NoFrictionMaterial);
            if (physicMaterial != null) capsule.sharedMaterial = physicMaterial;

            var animator = wrapper.AddComponent<ZombieProceduralAnimator>();
            var healthBar = wrapper.AddComponent<ZombieHealthBar>();
            var actor = wrapper.AddComponent<ZombieActor>();
            var dismemberment = wrapper.AddComponent<ZombieDismemberment>();
            var eyeGlow = wrapper.AddComponent<ZombieEyeGlow>();
            var telegraph = wrapper.AddComponent<ZombieAttackTelegraph>();
            var indicator = wrapper.AddComponent<TopDown.View.OcclusionIndicator>();

            var animatorSerialized = new SerializedObject(animator);
            BindTransform(animatorSerialized, "visualRoot", visual.transform);
            BindTransform(animatorSerialized, "hips", FindDeep(visual.transform, "Hips"));
            BindTransform(animatorSerialized, "spine", FindDeep(visual.transform, "Spine"));
            BindTransform(animatorSerialized, "leftUpperLeg", FindDeep(visual.transform, "LeftUpperLeg"));
            BindTransform(animatorSerialized, "leftLowerLeg", FindDeep(visual.transform, "LeftLowerLeg"));
            BindTransform(animatorSerialized, "leftFoot", FindDeep(visual.transform, "LeftFoot"));
            BindTransform(animatorSerialized, "rightUpperLeg", FindDeep(visual.transform, "RightUpperLeg"));
            BindTransform(animatorSerialized, "rightLowerLeg", FindDeep(visual.transform, "RightLowerLeg"));
            BindTransform(animatorSerialized, "rightFoot", FindDeep(visual.transform, "RightFoot"));
            BindTransform(animatorSerialized, "leftUpperArm", FindDeep(visual.transform, "LeftUpperArm"));
            BindTransform(animatorSerialized, "leftLowerArm", FindDeep(visual.transform, "LeftLowerArm"));
            BindTransform(animatorSerialized, "leftHand", FindDeep(visual.transform, "LeftHand"));
            BindTransform(animatorSerialized, "rightUpperArm", FindDeep(visual.transform, "RightUpperArm"));
            BindTransform(animatorSerialized, "rightLowerArm", FindDeep(visual.transform, "RightLowerArm"));
            BindTransform(animatorSerialized, "rightHand", FindDeep(visual.transform, "RightHand"));
            animatorSerialized.ApplyModifiedPropertiesWithoutUndo();

            var eyeSerialized = new SerializedObject(eyeGlow);
            BindTransform(eyeSerialized, "visualRoot", visual.transform);
            BindTransform(eyeSerialized, "head", FindDeep(visual.transform, "Head"));
            eyeSerialized.ApplyModifiedPropertiesWithoutUndo();

            var telegraphSerialized = new SerializedObject(telegraph);
            BindComponent(telegraphSerialized, "animator", animator);
            BindTransform(telegraphSerialized, "visualRoot", visual.transform);
            BindTransform(telegraphSerialized, "leftHand", FindDeep(visual.transform, "LeftHand"));
            BindTransform(telegraphSerialized, "rightHand", FindDeep(visual.transform, "RightHand"));
            telegraphSerialized.ApplyModifiedPropertiesWithoutUndo();

            var indicatorSerialized = new SerializedObject(indicator);
            indicatorSerialized.FindProperty("arrowShader").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shader/Effects/OcclusionArrow.shader");
            indicatorSerialized.FindProperty("arrowColor").colorValue = new Color(1f, 0.22f, 0.16f, 1f);
            indicatorSerialized.FindProperty("arrowHeight").floatValue = 2.12f;
            indicatorSerialized.FindProperty("arrowSize").floatValue = 0.42f;
            indicatorSerialized.FindProperty("bobAmplitude").floatValue = 0.22f;
            indicatorSerialized.FindProperty("bobSpeed").floatValue = 1.8f;
            indicatorSerialized.FindProperty("sampleHeadHeight").floatValue = 1.62f;
            indicatorSerialized.FindProperty("sampleChestHeight").floatValue = 1.05f;
            indicatorSerialized.FindProperty("sampleFootHeight").floatValue = 0.35f;
            indicatorSerialized.FindProperty("sampleHalfWidth").floatValue = 0.22f;
            indicatorSerialized.FindProperty("checkInterval").floatValue = 0.1f;
            indicatorSerialized.FindProperty("maxCheckDistance").floatValue = 48f;
            indicatorSerialized.FindProperty("hideWhenDead").boolValue = true;
            indicatorSerialized.ApplyModifiedPropertiesWithoutUndo();

            var actorSerialized = new SerializedObject(actor);
            actorSerialized.FindProperty("body").objectReferenceValue = body;
            actorSerialized.FindProperty("bodyCollider").objectReferenceValue = capsule;
            actorSerialized.FindProperty("visualRoot").objectReferenceValue = visual.transform;
            actorSerialized.FindProperty("animator").objectReferenceValue = animator;
            actorSerialized.FindProperty("healthBar").objectReferenceValue = healthBar;
            actorSerialized.FindProperty("dismemberment").objectReferenceValue = dismemberment;
            actorSerialized.FindProperty("visualScale").floatValue = visualScale;
            actorSerialized.FindProperty("definition").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<ZombieDefinition>(DefinitionPath);

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            SerializedProperty rendererArray = actorSerialized.FindProperty("renderers");
            rendererArray.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                rendererArray.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }

            actorSerialized.ApplyModifiedPropertiesWithoutUndo();

            // 按骨骼切出可断部位，并写入 ZombieDismemberment
            ZombieDismembermentBuilder.Build(modelPath, visual.transform, dismemberment);

            PrefabUtility.SaveAsPrefabAsset(wrapper, prefabPath);
            UnityEngine.Object.DestroyImmediate(wrapper);
            return true;
        }

        /// <summary>
        /// 所有丧尸共用的一份属性资产：沿用原「普通丧尸」的数值，体型统一 1.0，
        /// 五个模型因此在游戏里大小一致，区别只有外观。
        /// </summary>
        public static void BuildDefinitions()
        {
            EnsureFolder(DefinitionFolder);

            CreateDefinition(
                DefinitionName, "丧尸", 100f, 0.9f, 1.9f, 12f, 1f,
                new Color(0.62f, 0.68f, 0.58f, 1f));
        }

        /// <summary>
        /// 用 <see cref="SceneSpawns"/> 重建场景里的丧尸：先清掉 Zombies 根节点下已有的丧尸，
        /// 再按表逐个实例化（只有模型不同），属性由预制体上的 <see cref="DefinitionName"/> 提供。
        /// </summary>
        public static int PlaceInScene()
        {
            GameObject root = GameObject.Find(SceneRootName);
            if (root == null) root = new GameObject(SceneRootName);

            int removed = 0;
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                if (child.GetComponentInChildren<ZombieActor>(true) == null) continue;

                UnityEngine.Object.DestroyImmediate(child.gameObject);
                removed++;
            }

            int placed = 0;
            foreach (SceneSpawn spawn in SceneSpawns)
            {
                string prefabPath = $"{PrefabFolder}/{spawn.Model}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    Debug.LogError($"[{nameof(ZombiePrefabBuilder)}] 找不到丧尸预制体：{prefabPath}");
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.name = $"Zombie_{placed}";
                instance.transform.SetParent(root.transform, false);
                instance.transform.position = spawn.Position;
                instance.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

                placed++;
            }

            Scene scene = SceneManager.GetActiveScene();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[{nameof(ZombiePrefabBuilder)}] 移除旧丧尸 {removed} 只，放置新丧尸 {placed} 只。");
            return placed;
        }

        private static ZombieDefinition CreateDefinition(
            string assetName,
            string displayName,
            float maxHealth,
            float walkSpeed,
            float chaseSpeed,
            float attackDamage,
            float bodyScale,
            Color tint)
        {
            string path = $"{DefinitionFolder}/{assetName}.asset";
            var definition = AssetDatabase.LoadAssetAtPath<ZombieDefinition>(path);
            if (definition == null)
            {
                definition = ScriptableObject.CreateInstance<ZombieDefinition>();
                AssetDatabase.CreateAsset(definition, path);
            }

            var serialized = new SerializedObject(definition);
            serialized.FindProperty("displayName").stringValue = displayName;
            serialized.FindProperty("maxHealth").floatValue = maxHealth;
            serialized.FindProperty("attackDamage").floatValue = attackDamage;
            serialized.FindProperty("walkSpeed").floatValue = walkSpeed;
            serialized.FindProperty("chaseSpeed").floatValue = chaseSpeed;
            serialized.FindProperty("bodyScale").floatValue = bodyScale;
            serialized.FindProperty("tint").colorValue = tint;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(definition);
            return definition;
        }

        private static void BindTransform(SerializedObject serialized, string propertyName, Transform value)
        {
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
            {
                Debug.LogWarning($"[{nameof(ZombiePrefabBuilder)}] 属性不存在：{propertyName}");
                return;
            }

            property.objectReferenceValue = value;
            if (value == null)
            {
                Debug.LogWarning($"[{nameof(ZombiePrefabBuilder)}] 骨骼未找到：{propertyName}");
            }
        }

        private static void BindComponent(SerializedObject serialized, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
            {
                Debug.LogWarning($"[{nameof(ZombiePrefabBuilder)}] 属性不存在：{propertyName}");
                return;
            }

            property.objectReferenceValue = value;
            if (value == null)
            {
                Debug.LogWarning($"[{nameof(ZombiePrefabBuilder)}] 组件引用为空：{propertyName}");
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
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
