using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TopDown.Weapon.EditorTools
{
    /// <summary>武器类型，决定共用哪一套持枪姿势。</summary>
    public enum WeaponKind
    {
        /// <summary>长枪：左手扶护木（WeaponGripPoint）。</summary>
        LongGun = 0,

        /// <summary>短枪：双手聚拢在握把（FollowRightHand）。</summary>
        ShortGun = 1,
    }

    /// <summary>
    /// 把 Assets/Low Poly Weapons VOL.1 下的武器预制体变成 <see cref="WeaponDefinition"/> 资产。
    /// 该资源包的模型统一是「长度沿 Z、枪口朝 -Z、上为 +Y」，与系统的「长度沿 Y、枪口 -Y、高度 +Z」不同，
    /// 生成时把朝向修正写进定义，运行时由 <see cref="PlayerWeaponView"/> 套用。
    /// </summary>
    public static class WeaponDefinitionBuilder
    {
        public const string ModelRoot = "Assets/Low Poly Weapons VOL.1/Prefabs";
        public const string DefinitionFolder = "Assets/Data/Weapons";
        public const float DefaultModelScale = 1.5f;

        /// <summary>
        /// 宽度/高度再加粗的比例（长度不变）。资源包模型原始轴是 X 宽、Y 高、Z 长，
        /// 非等比缩放只放大 X/Y，因此可以把扁平的低模枪身加粗而不会拉长枪管。
        /// </summary>
        public const float DefaultModelGirth = 1.4f;

        /// <summary>
        /// 资源包的模型原始朝向修正（欧拉角）。资源包模型是「长度沿 Z、枪口 -Z、上为 +Y」，
        /// 而系统沿用旧模型的原始空间约定「X 宽、Y 长（枪口 -Y）、Z 高」再绕 X 轴立起来，
        /// 因此这里只需绕 Y 轴转 180°，把枪口 -Z 转到 +Z、保持 +Y 朝上即可。
        /// </summary>
        public static readonly Vector3 ModelOrientationEuler = new Vector3(0f, 180f, 0f);

        /// <summary>
        /// 不按枪械生成的预制体：瞄具/指示器与投掷物。
        /// </summary>
        private static readonly HashSet<string> NonGunPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ELCAN", "SR_Scope_00", "TAN_LR_Scope_01", "ANPEQ15", "RGD-5", "Smoke", "Flash",
        };

        /// <summary>
        /// 逐枪标定（模型原始空间：X 宽、Y 高、Z 长，枪口朝 -Z，单位米）。
        /// 第一个点右手握把取扳机位置，手掌再往枪托方向退 3~5cm（见姿势里的武器偏移），正好落在握把中段；
        /// 第二个点左手扶握的护木位置，按截面几何量出（沿枪身方向取护木中段、竖直居中）。
        /// 资源包各枪支点位置差异很大，必须逐把标定。
        /// </summary>
        private static readonly Dictionary<string, GunPreset> Presets =
            new Dictionary<string, GunPreset>(StringComparer.OrdinalIgnoreCase)
            {
                { "AK74", new GunPreset(WeaponKind.LongGun, WeaponCategory.LongGun, 1.5f, new Vector3(0f, -0.04f, 0.05f), new Vector3(0f, -0.005f, -0.18f)) },
                { "M4_8", new GunPreset(WeaponKind.LongGun, WeaponCategory.LongGun, 1.5f, new Vector3(0f, 0.00f, 0.10f), new Vector3(0f, 0.04f, -0.09f)) },
                { "Bennelli_M4", new GunPreset(WeaponKind.LongGun, WeaponCategory.LongGun, 1.5f, new Vector3(0f, -0.05f, 0.14f), new Vector3(0f, -0.03f, -0.10f)) },
                { "Uzi", new GunPreset(WeaponKind.LongGun, WeaponCategory.LongGun, 1.5f, new Vector3(0f, 0.00f, -0.02f), new Vector3(0f, 0.02f, -0.13f)) },
                { "M1911", new GunPreset(WeaponKind.ShortGun, WeaponCategory.Pistol, 1.5f, new Vector3(0f, -0.02f, -0.01f), Vector3.zero) },
                { "M249", new GunPreset(WeaponKind.LongGun, WeaponCategory.Heavy, 1.5f, new Vector3(0f, -0.01f, 0.11f), new Vector3(0f, 0.03f, -0.17f)) },
                { "M107", new GunPreset(WeaponKind.LongGun, WeaponCategory.Heavy, 1.5f, new Vector3(0f, -0.04f, 0.13f), new Vector3(0f, 0.02f, -0.24f)) },
                // M2_50cal 已改为固定重机枪（Assets/Prefabs/Weapons/M2_50cal_Mounted.prefab），
                // 不再按手持武器生成；它的战斗数据仍由 M2_50cal.asset 提供给炮台使用。
                { "RPG7", new GunPreset(WeaponKind.LongGun, WeaponCategory.Heavy, 1f, new Vector3(0f, -0.04f, -0.15f), new Vector3(0f, -0.02f, -0.22f)) },
            };

        private const string LongGunHoldPoseName = "AK47Hold";
        private const string LongGunAimPoseName = "AK47Aim";
        private const string ShortGunHoldPoseName = "PistolGrip";
        private const string ShortGunAimPoseName = "PistolAim";

        private static readonly string[] ShortGunKeywords =
        {
            "pistol", "revolver", "deserteagle", "usp", "glock", "m1911", "1911", "magnum", "colt",
        };

        public static string KindName(WeaponKind kind)
        {
            return kind == WeaponKind.LongGun ? "长枪" : "短枪";
        }

        /// <summary>按模型文件名猜类型，只作为生成时的默认值，生成前可以在窗口里改。</summary>
        public static WeaponKind DetectKind(string modelName)
        {
            if (Presets.TryGetValue(modelName, out GunPreset preset)) return preset.Kind;

            string lower = modelName.ToLowerInvariant();
            foreach (string keyword in ShortGunKeywords)
            {
                if (lower.Contains(keyword)) return WeaponKind.ShortGun;
            }

            return WeaponKind.LongGun;
        }

        /// <summary>按姿势资产反推武器类型，用于在窗口里标注已有武器。</summary>
        public static WeaponKind GetKind(WeaponDefinition definition)
        {
            WeaponGripPose pose = definition != null ? definition.HoldPose : null;
            return pose != null && pose.LeftHandMode == LeftHandTargetMode.WeaponGripPoint
                ? WeaponKind.LongGun
                : WeaponKind.ShortGun;
        }

        public static List<WeaponDefinition> GetDefinitions()
        {
            var definitions = new List<WeaponDefinition>();
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponDefinition"))
            {
                var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (definition != null) definitions.Add(definition);
            }

            definitions.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
            return definitions;
        }

        /// <summary>扫描武器目录，并标出每个预制体是否已经有对应的定义资产。</summary>
        public static List<WeaponModelInfo> ScanModels()
        {
            List<WeaponDefinition> definitions = GetDefinitions();
            var models = new List<WeaponModelInfo>();

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ModelRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;

                string modelName = Path.GetFileNameWithoutExtension(path);
                if (NonGunPrefabs.Contains(modelName)) continue;

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) continue;

                models.Add(new WeaponModelInfo(
                    path,
                    modelName,
                    model,
                    FindDefinition(definitions, path, modelName),
                    DetectKind(modelName)));
            }

            models.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return models;
        }

        /// <summary>
        /// 为预制体创建定义资产：模型直接用资源包预制体本身，
        /// 姿势按类型取长枪/短枪那一套，朝向与握把点来自标定表。
        /// </summary>
        public static WeaponDefinition CreateDefinition(string modelPath, WeaponKind kind, float modelScale)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                Debug.LogWarning($"[{nameof(WeaponDefinitionBuilder)}] 模型不存在：{modelPath}");
                return null;
            }

            GripPoseSet poses = ResolvePoses(kind);
            bool calibrated = Presets.TryGetValue(model.name, out GunPreset preset);
            float scale = calibrated ? preset.ModelScale : Mathf.Max(0.1f, modelScale);

            var definition = ScriptableObject.CreateInstance<WeaponDefinition>();
            var serialized = new SerializedObject(definition);
            serialized.FindProperty("displayName").stringValue = model.name;
            serialized.FindProperty("category").enumValueIndex =
                (int)(calibrated ? preset.Category : WeaponCategory.LongGun);
            serialized.FindProperty("prefab").objectReferenceValue = model;
            serialized.FindProperty("holdPose").objectReferenceValue = poses.Hold;
            serialized.FindProperty("aimPose").objectReferenceValue = poses.Aim;
            serialized.FindProperty("aimSpeedMultiplier").floatValue = 0.7f;
            serialized.FindProperty("modelScale").floatValue = scale;
            serialized.FindProperty("modelGirthScale").floatValue = DefaultModelGirth;
            serialized.FindProperty("gripPointInModelSpace").vector3Value =
                calibrated ? preset.GripPoint : Vector3.zero;
            serialized.FindProperty("leftHandGripInModelSpace").vector3Value =
                calibrated ? preset.LeftHandGrip : Vector3.zero;
            serialized.FindProperty("modelOrientationEuler").vector3Value = ModelOrientationEuler;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EnsureFolder(DefinitionFolder);
            string path = AssetDatabase.GenerateUniqueAssetPath(
                $"{DefinitionFolder}/{SanitizeFileName(model.name)}.asset");
            AssetDatabase.CreateAsset(definition, path);

            return definition;
        }

        private static WeaponDefinition FindDefinition(List<WeaponDefinition> definitions, string modelPath, string modelName)
        {
            foreach (WeaponDefinition definition in definitions)
            {
                if (definition.Prefab != null && AssetDatabase.GetAssetPath(definition.Prefab) == modelPath)
                {
                    return definition;
                }

                // 早期定义可能指向已删除的预制体，用名字兜底，避免重复生成
                if (string.Equals(definition.name, modelName, StringComparison.OrdinalIgnoreCase) ||
                    modelName.IndexOf(definition.name, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return definition;
                }
            }

            return null;
        }

        private static GripPoseSet ResolvePoses(WeaponKind kind)
        {
            bool longGun = kind == WeaponKind.LongGun;

            WeaponGripPose hold = FindPose(longGun ? LongGunHoldPoseName : ShortGunHoldPoseName);
            if (hold == null)
            {
                hold = longGun
                    ? CreatePose("LongGunHold", new Vector3(-0.20f, -0.20f, 0.28f), LeftHandTargetMode.WeaponGripPoint,
                        new Vector3(0f, 0f, 0.15f), new Vector3(0f, 0.045f, 0f))
                    : CreatePose("ShortGunHold", new Vector3(-0.20f, -0.18f, 0.34f), LeftHandTargetMode.FollowRightHand,
                        Vector3.zero, new Vector3(0f, 0.045f, 0f));
            }

            WeaponGripPose aim = FindPose(longGun ? LongGunAimPoseName : ShortGunAimPoseName);
            if (aim == null)
            {
                aim = longGun
                    ? CreatePose("LongGunAim", new Vector3(-0.20f, -0.12f, 0.30f), LeftHandTargetMode.WeaponGripPoint,
                        new Vector3(0f, 0f, 0.2f), new Vector3(0f, 0.045f, 0f))
                    : CreatePose("ShortGunAim", new Vector3(-0.24f, -0.10f, 0.40f), LeftHandTargetMode.FollowRightHand,
                        Vector3.zero, new Vector3(0f, 0.045f, 0f));
            }

            return new GripPoseSet(hold, aim);
        }

        private static WeaponGripPose FindPose(string assetName)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponGripPose"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.Equals(Path.GetFileNameWithoutExtension(path), assetName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var pose = AssetDatabase.LoadAssetAtPath<WeaponGripPose>(path);
                if (pose != null) return pose;
            }

            return null;
        }

        private static WeaponGripPose CreatePose(
            string assetName,
            Vector3 rightHandTarget,
            LeftHandTargetMode leftHandMode,
            Vector3 leftHandGrip,
            Vector3 weaponLocalPosition)
        {
            var pose = ScriptableObject.CreateInstance<WeaponGripPose>();
            var serialized = new SerializedObject(pose);
            serialized.FindProperty("rightHandTargetInBodySpace").vector3Value = rightHandTarget;
            serialized.FindProperty("leftHandMode").enumValueIndex = (int)leftHandMode;
            serialized.FindProperty("leftHandGripInWeaponSpace").vector3Value = leftHandGrip;
            serialized.FindProperty("leftHandTargetOffset").vector3Value = Vector3.zero;
            serialized.FindProperty("weaponLocalPosition").vector3Value = weaponLocalPosition;
            serialized.FindProperty("weaponYawOffsetDegrees").floatValue = 0f;
            serialized.FindProperty("weaponExtraEuler").vector3Value = Vector3.zero;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EnsureFolder("Assets/Data");
            string path = AssetDatabase.GenerateUniqueAssetPath($"Assets/Data/{assetName}.asset");
            AssetDatabase.CreateAsset(pose, path);

            Debug.Log($"[{nameof(WeaponDefinitionBuilder)}] 缺少类型姿势，已新建 {path}。");
            return pose;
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

        private static string SanitizeFileName(string fileName)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(invalid, '_');
            }

            return fileName;
        }

        /// <summary>单把枪的标定：类型、装备槽归类、整体缩放、右手握把点与左手扶握点（模型原始空间）。</summary>
        private readonly struct GunPreset
        {
            public GunPreset(
                WeaponKind kind,
                WeaponCategory category,
                float modelScale,
                Vector3 gripPoint,
                Vector3 leftHandGrip)
            {
                Kind = kind;
                Category = category;
                ModelScale = modelScale;
                GripPoint = gripPoint;
                LeftHandGrip = leftHandGrip;
            }

            public WeaponKind Kind { get; }
            public WeaponCategory Category { get; }
            public float ModelScale { get; }
            public Vector3 GripPoint { get; }
            public Vector3 LeftHandGrip { get; }
        }

        private readonly struct GripPoseSet
        {
            public GripPoseSet(WeaponGripPose hold, WeaponGripPose aim)
            {
                Hold = hold;
                Aim = aim;
            }

            public WeaponGripPose Hold { get; }
            public WeaponGripPose Aim { get; }
        }
    }

    /// <summary>扫描结果：一个模型 + 它已有的定义（没有则为 null）。</summary>
    public sealed class WeaponModelInfo
    {
        public WeaponModelInfo(string path, string name, GameObject model, WeaponDefinition definition, WeaponKind kind)
        {
            Path = path;
            Name = name;
            Model = model;
            Definition = definition;
            Kind = kind;
        }

        public string Path { get; }
        public string Name { get; }
        public GameObject Model { get; }
        public WeaponDefinition Definition { get; set; }
        public WeaponKind Kind { get; set; }
        public bool Exists => Definition != null;
    }
}
