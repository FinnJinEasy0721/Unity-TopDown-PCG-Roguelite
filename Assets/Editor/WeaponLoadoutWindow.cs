using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TopDown.Weapon.EditorTools
{
    /// <summary>
    /// 武器槽编辑器：手动指定玩家 1..5 号槽位放哪把枪，
    /// 并可把武器资源包里的预制体按长枪/短枪生成 WeaponDefinition。
    /// 修改立即写回目标对象（场景实例或 Player.prefab），支持撤销。
    /// </summary>
    public sealed class WeaponLoadoutWindow : EditorWindow
    {
        private const int SlotCount = 5;

        private static readonly string[] KindLabels = { "长枪", "短枪" };

        private PlayerWeaponLoadout target;
        private SerializedObject serializedTarget;
        private SerializedProperty slotsProperty;

        private Vector2 scrollPosition;
        private List<WeaponModelInfo> models;
        private float modelScale = WeaponDefinitionBuilder.DefaultModelScale;
        private bool showModelPanel = true;

        [MenuItem("TopDown/武器槽编辑器")]
        private static void Open()
        {
            var window = GetWindow<WeaponLoadoutWindow>();
            window.titleContent = new GUIContent("武器槽编辑器");
            window.minSize = new Vector2(480f, 320f);
            window.Show();
        }

        private void OnEnable()
        {
            if (target == null) BindTarget(FindSceneLoadout());
        }

        private void OnSelectionChange()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return;

            PlayerWeaponLoadout loadout = selected.GetComponentInParent<PlayerWeaponLoadout>();
            if (loadout == null) loadout = selected.GetComponentInChildren<PlayerWeaponLoadout>();
            if (loadout == null || loadout == target) return;

            BindTarget(loadout);
            Repaint();
        }

        private void OnGUI()
        {
            serializedTarget?.Update();

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

            DrawTargetField();

            if (target != null)
            {
                EditorGUILayout.Space(6f);
                DrawSlots();
            }

            EditorGUILayout.Space(10f);
            DrawModelPanel();

            EditorGUILayout.EndScrollView();
        }

        private void DrawTargetField()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                var picked = (PlayerWeaponLoadout)EditorGUILayout.ObjectField(
                    new GUIContent("玩家", "带 PlayerWeaponLoadout 的场景对象或 Player.prefab 资产"),
                    target,
                    typeof(PlayerWeaponLoadout),
                    true);
                if (EditorGUI.EndChangeCheck()) BindTarget(picked);

                if (GUILayout.Button("查找场景玩家", GUILayout.Width(96f)))
                {
                    BindTarget(FindSceneLoadout());
                }
            }

            if (target == null)
            {
                EditorGUILayout.HelpBox("把 Player.prefab 或场景里的玩家拖到上面的字段，或点击「查找场景玩家」。", MessageType.Info);
                return;
            }

            string source = target.gameObject.scene.IsValid()
                ? $"场景对象（{target.gameObject.scene.name}）"
                : "预制体资产";
            EditorGUILayout.LabelField("目标来源", source, EditorStyles.miniLabel);
        }

        private void DrawSlots()
        {
            EditorGUILayout.LabelField("槽位（游戏内按数字键 1-5 切换）", EditorStyles.boldLabel);

            if (slotsProperty == null)
            {
                EditorGUILayout.HelpBox("目标对象的 PlayerWeaponLoadout 上找不到 slots 字段。", MessageType.Error);
                return;
            }

            if (slotsProperty.arraySize < SlotCount)
            {
                slotsProperty.arraySize = SlotCount;
                ApplyChanges();
            }

            for (int i = 0; i < slotsProperty.arraySize; i++)
            {
                DrawSlotRow(i);
            }

            DrawSlotWarnings();
        }

        private void DrawSlotRow(int index)
        {
            SerializedProperty element = slotsProperty.GetArrayElementAtIndex(index);
            var weapon = element.objectReferenceValue as WeaponDefinition;

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{index + 1}", EditorStyles.boldLabel, GUILayout.Width(18f));

                EditorGUI.BeginChangeCheck();
                var picked = (WeaponDefinition)EditorGUILayout.ObjectField(
                    weapon, typeof(WeaponDefinition), false);
                if (EditorGUI.EndChangeCheck())
                {
                    element.objectReferenceValue = picked;
                    ApplyChanges();
                    weapon = picked;
                }

                GUILayout.Label(weapon != null ? WeaponDefinitionBuilder.KindName(WeaponDefinitionBuilder.GetKind(weapon)) : "空手",
                    EditorStyles.miniLabel, GUILayout.Width(34f));

                if (GUILayout.Button(new GUIContent("▼", "从工程里所有 WeaponDefinition 中选择"),
                    EditorStyles.miniButtonLeft, GUILayout.Width(22f)))
                {
                    ShowWeaponPicker(element);
                }

                using (new EditorGUI.DisabledScope(weapon == null))
                {
                    if (GUILayout.Button(new GUIContent("×", "清空该槽位"),
                        EditorStyles.miniButtonRight, GUILayout.Width(22f)))
                    {
                        element.objectReferenceValue = null;
                        ApplyChanges();
                    }
                }
            }
        }

        private void DrawSlotWarnings()
        {
            var invalid = new List<string>();
            var seen = new Dictionary<WeaponDefinition, int>();

            for (int i = 0; i < slotsProperty.arraySize; i++)
            {
                var weapon = slotsProperty.GetArrayElementAtIndex(i).objectReferenceValue as WeaponDefinition;
                if (weapon == null) continue;

                if (weapon.Prefab == null || weapon.HoldPose == null || weapon.AimPose == null)
                {
                    invalid.Add($"{i + 1} 号槽（{weapon.DisplayName} 缺少模型或姿势）");
                }

                if (seen.TryGetValue(weapon, out int firstSlot))
                {
                    invalid.Add($"{firstSlot + 1} 与 {i + 1} 号槽是同一把枪");
                }
                else
                {
                    seen.Add(weapon, i);
                }
            }

            if (invalid.Count > 0)
            {
                EditorGUILayout.HelpBox(string.Join("；", invalid) + "。", MessageType.Warning);
            }

            EditorGUILayout.LabelField("修改会立即写入目标，场景或预制体仍需 Ctrl+S 保存。", EditorStyles.miniLabel);
        }

        private void ShowWeaponPicker(SerializedProperty element)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("空手"), false, () => Assign(element, null));
            menu.AddSeparator(string.Empty);

            foreach (WeaponDefinition weapon in WeaponDefinitionBuilder.GetDefinitions())
            {
                WeaponDefinition captured = weapon;
                string label = $"{WeaponDefinitionBuilder.KindName(WeaponDefinitionBuilder.GetKind(weapon))}/{weapon.DisplayName}";
                menu.AddItem(new GUIContent(label), false, () => Assign(element, captured));
            }

            menu.ShowAsContext();
        }

        private void Assign(SerializedProperty element, WeaponDefinition weapon)
        {
            element.objectReferenceValue = weapon;
            ApplyChanges();
        }

        private void DrawModelPanel()
        {
            showModelPanel = EditorGUILayout.BeginFoldoutHeaderGroup(showModelPanel, "新枪定义（扫描 FBX 生成）");
            if (showModelPanel)
            {
                EditorGUILayout.HelpBox(
                    $"扫描 {WeaponDefinitionBuilder.ModelRoot} 下的模型。生成时按类型套用姿势：" +
                    "长枪用 AK47Hold/AK47Aim，短枪用 PistolGrip/PistolAim；" +
                    "模型原始朝向由 PlayerWeaponView 在装备时自动读取。",
                    MessageType.None);

                if (models == null) ScanModels();

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("重新扫描")) ScanModels();

                    using (new EditorGUI.DisabledScope(models == null || models.Count == 0))
                    {
                        if (GUILayout.Button("生成所有未定义的枪")) GenerateMissing();
                    }

                    GUILayout.FlexibleSpace();
                    modelScale = Mathf.Max(0.1f,
                        EditorGUILayout.FloatField("模型缩放", modelScale, GUILayout.Width(170f)));
                }

                if (models == null || models.Count == 0)
                {
                    EditorGUILayout.LabelField("没有扫描到模型。", EditorStyles.miniLabel);
                }
                else
                {
                    foreach (WeaponModelInfo model in models) DrawModelRow(model);
                }
            }

            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawModelRow(WeaponModelInfo model)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(model.Name, EditorStyles.label, GUILayout.Width(150f)))
                {
                    Selection.activeObject = model.Model;
                    EditorGUIUtility.PingObject(model.Model);
                }

                // 类型只在生成时决定用哪套姿势，已有定义请直接改定义资产
                using (new EditorGUI.DisabledScope(model.Exists))
                {
                    model.Kind = (WeaponKind)EditorGUILayout.Popup((int)model.Kind, KindLabels, GUILayout.Width(52f));
                }

                if (model.Exists)
                {
                    GUILayout.Label($"已定义：{model.Definition.DisplayName}", EditorStyles.miniLabel);
                    if (GUILayout.Button("定位", EditorStyles.miniButton, GUILayout.Width(44f)))
                    {
                        Selection.activeObject = model.Definition;
                        EditorGUIUtility.PingObject(model.Definition);
                    }
                }
                else
                {
                    GUILayout.Label("未定义", EditorStyles.miniLabel);
                    if (GUILayout.Button("生成", EditorStyles.miniButton, GUILayout.Width(44f))) Generate(model);
                }
            }
        }

        private void Generate(WeaponModelInfo model)
        {
            WeaponDefinition definition = WeaponDefinitionBuilder.CreateDefinition(
                model.Path, model.Kind, modelScale);

            if (definition == null) return;

            model.Definition = definition;
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private void GenerateMissing()
        {
            bool created = false;
            foreach (WeaponModelInfo model in models)
            {
                if (model.Exists) continue;

                WeaponDefinition definition = WeaponDefinitionBuilder.CreateDefinition(
                    model.Path, model.Kind, modelScale);
                if (definition == null) continue;

                model.Definition = definition;
                created = true;
            }

            if (!created) return;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private void ScanModels()
        {
            models = WeaponDefinitionBuilder.ScanModels();
            Repaint();
        }

        private void BindTarget(PlayerWeaponLoadout value)
        {
            target = value;
            serializedTarget = value != null ? new SerializedObject(value) : null;
            slotsProperty = serializedTarget != null ? serializedTarget.FindProperty("slots") : null;
        }

        private static PlayerWeaponLoadout FindSceneLoadout()
        {
            return FindObjectOfType<PlayerWeaponLoadout>(true);
        }

        private void ApplyChanges()
        {
            if (serializedTarget == null) return;

            serializedTarget.ApplyModifiedProperties();
            if (target == null) return;

            EditorUtility.SetDirty(target);

            if (PrefabUtility.IsPartOfPrefabInstance(target) && !PrefabUtility.IsPartOfPrefabAsset(target))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            }

            if (target.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
        }
    }
}
