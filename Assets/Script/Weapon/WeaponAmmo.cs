using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 弹匣状态：只记「弹匣里还剩几发」，备弹由使用方决定（当前为无限）。
    /// 纯逻辑对象，不依赖场景、时间与 UI，便于单独验证。
    /// </summary>
    public sealed class WeaponAmmo
    {
        public int InMagazine { get; private set; }
        public int MagazineSize { get; private set; } = 1;

        public bool IsEmpty => InMagazine <= 0;
        public bool IsFull => InMagazine >= MagazineSize;
        public float Normalized => MagazineSize <= 0 ? 0f : Mathf.Clamp01((float)InMagazine / MagazineSize);

        /// <summary>绑定弹匣容量并指定当前剩余量（切换武器时用）。</summary>
        public void Configure(int magazineSize, int inMagazine)
        {
            MagazineSize = Mathf.Max(1, magazineSize);
            InMagazine = Mathf.Clamp(inMagazine, 0, MagazineSize);
        }

        /// <summary>尝试消耗一发，弹匣空时返回 false。</summary>
        public bool TryConsume()
        {
            if (InMagazine <= 0) return false;

            InMagazine--;
            return true;
        }

        /// <summary>装满弹匣。</summary>
        public void Fill() => InMagazine = MagazineSize;
    }
}
