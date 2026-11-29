using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TopDown.Weapon.EditorTools
{
    /// <summary>
    /// 把推荐的射击参数写进已有武器资产。数值集中在这里，方便一次改全部；
    /// 写入后仍可在每把武器的 Inspector 里单独覆盖。
    /// </summary>
    public static class WeaponCombatDefaults
    {
        private readonly struct CombatPreset
        {
            public CombatPreset(
                WeaponFireMode fireMode,
                WeaponAudioKind audioKind,
                float damage,
                float roundsPerMinute,
                int pellets,
                float range,
                int magazineSize,
                float reloadSeconds,
                float baseSpread,
                float movingSpread,
                float aimingSpread,
                float spreadPerShot,
                float maxSpread,
                float recovery,
                float visualKick,
                float shake,
                float projectileSpeed = 0f,
                float projectileLifetime = 6f,
                float explosionRadius = 0f,
                float explosionEdgeFraction = 0.35f)
            {
                FireMode = fireMode;
                AudioKind = audioKind;
                Damage = damage;
                RoundsPerMinute = roundsPerMinute;
                Pellets = pellets;
                Range = range;
                MagazineSize = magazineSize;
                ReloadSeconds = reloadSeconds;
                BaseSpread = baseSpread;
                MovingSpread = movingSpread;
                AimingSpread = aimingSpread;
                SpreadPerShot = spreadPerShot;
                MaxSpread = maxSpread;
                Recovery = recovery;
                VisualKick = visualKick;
                Shake = shake;
                ProjectileSpeed = projectileSpeed;
                ProjectileLifetime = projectileLifetime;
                ExplosionRadius = explosionRadius;
                ExplosionEdgeFraction = explosionEdgeFraction;
            }

            public WeaponFireMode FireMode { get; }
            public WeaponAudioKind AudioKind { get; }
            public float Damage { get; }
            public float RoundsPerMinute { get; }
            public int Pellets { get; }
            public float Range { get; }
            public int MagazineSize { get; }
            public float ReloadSeconds { get; }
            public float BaseSpread { get; }
            public float MovingSpread { get; }
            public float AimingSpread { get; }
            public float SpreadPerShot { get; }
            public float MaxSpread { get; }
            public float Recovery { get; }
            public float VisualKick { get; }
            public float Shake { get; }
            public float ProjectileSpeed { get; }
            public float ProjectileLifetime { get; }
            public float ExplosionRadius { get; }
            public float ExplosionEdgeFraction { get; }
        }

        private static readonly Dictionary<string, CombatPreset> Presets =
            new Dictionary<string, CombatPreset>
            {
                // 全自动步枪：首枪精准，连射 6 发左右到上限
                { "AK74", new CombatPreset(WeaponFireMode.FullAuto, WeaponAudioKind.Rifle, 30f, 600f, 1, 60f, 30, 2.2f, 0.90f, 2.2f, 0.35f, 0.25f, 6.0f, 6.0f, 2.0f, 0.05f) },
                // 射速更高、单发低一些
                { "M4_8", new CombatPreset(WeaponFireMode.FullAuto, WeaponAudioKind.Rifle, 26f, 750f, 1, 60f, 30, 2.0f, 0.80f, 2.2f, 0.35f, 0.22f, 5.5f, 6.5f, 1.7f, 0.045f) },
                // 霰弹：8 颗弹丸、大散布、近距离
                { "Bennelli_M4", new CombatPreset(WeaponFireMode.SemiAuto, WeaponAudioKind.Shotgun, 12f, 120f, 8, 25f, 8, 2.4f, 4.0f, 1.3f, 0.7f, 0f, 5.0f, 8.0f, 3.2f, 0.10f) },
                // 冲锋枪：射速极快、单发低
                { "Uzi", new CombatPreset(WeaponFireMode.FullAuto, WeaponAudioKind.Pistol, 18f, 900f, 1, 40f, 25, 1.8f, 1.30f, 2.0f, 0.40f, 0.20f, 5.5f, 8.0f, 1.3f, 0.035f) },
                // 手枪：半自动、每发后坐明显
                { "M1911", new CombatPreset(WeaponFireMode.SemiAuto, WeaponAudioKind.Pistol, 34f, 400f, 1, 40f, 7, 1.6f, 0.60f, 2.2f, 0.35f, 0.60f, 3.5f, 10f, 2.4f, 0.05f) },
                // 轻机枪：弹容大、散布上限高
                { "M249", new CombatPreset(WeaponFireMode.FullAuto, WeaponAudioKind.Rifle, 32f, 700f, 1, 70f, 100, 4.5f, 1.10f, 2.4f, 0.35f, 0.18f, 6.5f, 6.0f, 1.6f, 0.05f) },
                // 反器材步枪：单发、极高伤害、射速极慢
                { "M107", new CombatPreset(WeaponFireMode.Single, WeaponAudioKind.Heavy, 85f, 90f, 1, 120f, 10, 3.0f, 0.15f, 2.6f, 0.25f, 1.5f, 4.0f, 5.0f, 5.0f, 0.14f) },
                // 重机枪：高伤害、散布大
                { "M2_50cal", new CombatPreset(WeaponFireMode.FullAuto, WeaponAudioKind.Heavy, 45f, 450f, 1, 90f, 100, 5.0f, 1.40f, 2.6f, 0.30f, 0.25f, 7.0f, 5.5f, 2.6f, 0.09f) },
                // 火箭筒：发射弹头、直击高伤 + 4.5m 范围伤害
                { "RPG7", new CombatPreset(WeaponFireMode.Single, WeaponAudioKind.Heavy, 120f, 60f, 1, 80f, 1, 3.0f, 0.20f, 2.0f, 0.50f, 0f, 2.0f, 5.0f, 6.0f, 0.16f, 35f, 8f, 4.5f, 0.35f) },
            };

        [MenuItem("TopDown/武器战斗参数/写入推荐默认值")]
        private static void ApplyAllFromMenu()
        {
            int count = ApplyAll();
            Debug.Log($"[{nameof(WeaponCombatDefaults)}] 已为 {count} 把武器写入推荐射击参数。");
        }

        /// <summary>按武器资产名写入推荐参数，返回写入数量。未知枪械保持原有数值。</summary>
        public static int ApplyAll()
        {
            int applied = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponDefinition"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
                if (definition == null) continue;

                string key = definition.Prefab != null ? definition.Prefab.name : definition.name;
                if (!Presets.TryGetValue(key, out CombatPreset preset))
                {
                    Debug.LogWarning($"[{nameof(WeaponCombatDefaults)}] {path} 没有推荐参数，已跳过。");
                    continue;
                }

                Apply(definition, preset);
                EditorUtility.SetDirty(definition);
                applied++;
            }

            AssetDatabase.SaveAssets();
            return applied;
        }

        private static void Apply(WeaponDefinition definition, CombatPreset preset)
        {
            var serialized = new SerializedObject(definition);
            SerializedProperty combat = serialized.FindProperty("combat");
            if (combat == null)
            {
                Debug.LogError($"[{nameof(WeaponCombatDefaults)}] {definition.name} 缺少 combat 字段。");
                return;
            }

            combat.FindPropertyRelative("fireMode").enumValueIndex = (int)preset.FireMode;
            combat.FindPropertyRelative("audioKind").enumValueIndex = (int)preset.AudioKind;
            combat.FindPropertyRelative("damage").floatValue = preset.Damage;
            combat.FindPropertyRelative("roundsPerMinute").floatValue = preset.RoundsPerMinute;
            combat.FindPropertyRelative("pellets").intValue = preset.Pellets;
            combat.FindPropertyRelative("range").floatValue = preset.Range;
            combat.FindPropertyRelative("magazineSize").intValue = preset.MagazineSize;
            combat.FindPropertyRelative("reloadSeconds").floatValue = preset.ReloadSeconds;
            combat.FindPropertyRelative("baseSpreadDegrees").floatValue = preset.BaseSpread;
            combat.FindPropertyRelative("movingSpreadMultiplier").floatValue = preset.MovingSpread;
            combat.FindPropertyRelative("aimingSpreadMultiplier").floatValue = preset.AimingSpread;
            combat.FindPropertyRelative("spreadPerShotDegrees").floatValue = preset.SpreadPerShot;
            combat.FindPropertyRelative("maxSpreadDegrees").floatValue = preset.MaxSpread;
            combat.FindPropertyRelative("spreadRecoveryDegreesPerSecond").floatValue = preset.Recovery;
            combat.FindPropertyRelative("autoReloadWhenEmpty").boolValue = true;
            combat.FindPropertyRelative("projectileSpeed").floatValue = preset.ProjectileSpeed;
            combat.FindPropertyRelative("projectileLifetime").floatValue = preset.ProjectileLifetime;
            combat.FindPropertyRelative("explosionRadius").floatValue = preset.ExplosionRadius;
            combat.FindPropertyRelative("explosionEdgeDamageFraction").floatValue = preset.ExplosionEdgeFraction;
            combat.FindPropertyRelative("visualKickDegrees").floatValue = preset.VisualKick;
            combat.FindPropertyRelative("cameraShakeStrength").floatValue = preset.Shake;

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
