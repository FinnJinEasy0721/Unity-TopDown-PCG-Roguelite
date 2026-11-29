using System.Collections;
using TopDown.Audio;
using TopDown.Player;
using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>
    /// 医疗补给箱：长按 1.5 秒消耗一次使用次数，在设定时长内把玩家血量持续补上去。
    /// 满血时不可交互、不消耗次数；次数用完箱子消失。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MedicalSupplyCrate : SupplyCrateBase
    {
        [Header("医疗")]
        [Tooltip("可以使用多少次；用完箱子消失")]
        [SerializeField, Min(1)] private int charges = 2;
        [Tooltip("单次回复最大生命值的百分比")]
        [SerializeField, Range(0.01f, 1f)] private float healPercentOfMax = 0.35f;
        [Tooltip("回血持续时间（秒），这段时间内逐帧补血")]
        [SerializeField, Min(0.1f)] private float healSeconds = 1.5f;

        private PlayerHealth health;
        private bool healing;

        protected override bool CanInteract
        {
            get
            {
                if (charges <= 0 || healing) return false;
                PlayerHealth target = ResolveHealth();
                return target != null && !target.IsDead && !target.IsFullHealth;
            }
        }

        protected override string LabelText
        {
            get
            {
                if (Consumed) return "<size=26>医疗补给</size>\n<size=34>已用完</size>";

                string head = $"<size=26>医疗补给</size>\n<size=46>剩余 ×{charges}</size>";
                return Focused
                    ? head + "\n<size=30><color=#B9BDB2>长按 F 使用</color></size>"
                    : head;
            }
        }

        /// <summary>白箱绿十字：呼吸光只做很淡的冷白偏绿，避免把白箱染成绿箱。</summary>
        protected override Color AccentGlowColor() => new Color(0.62f, 0.82f, 0.68f);

        protected override void HandleComplete(GameObject player)
        {
            if (charges <= 0 || healing) return;

            PlayerHealth target = player != null ? player.GetComponentInParent<PlayerHealth>() : ResolveHealth();
            if (target == null || target.IsDead || target.IsFullHealth) return;

            charges--;
            RefreshLabel();

            PlayerInteractionAudio audio = player != null
                ? player.GetComponentInParent<PlayerInteractionAudio>()
                : null;
            if (audio != null) audio.PlayHeal();

            healing = true;
            StartCoroutine(HealRoutine(target));

            // 最后一次：箱子留在原地变成不可交互的「已用完」，回血协程照常跑完
            if (charges <= 0) Deplete();
        }

        private IEnumerator HealRoutine(PlayerHealth target)
        {
            float total = target.MaxHealth * healPercentOfMax;
            float healed = 0f;

            while (healed < total - 0.001f && target != null && !target.IsDead && !target.IsFullHealth)
            {
                float step = Mathf.Min(total * Time.deltaTime / healSeconds, total - healed);
                target.Heal(step);
                healed += step;
                yield return null;
            }

            healing = false;
        }

        private PlayerHealth ResolveHealth()
        {
            if (health == null) health = FindObjectOfType<PlayerHealth>();
            return health;
        }
    }
}
