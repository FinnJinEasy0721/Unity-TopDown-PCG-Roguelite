using System.Collections.Generic;
using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 溅在地上的血迹归属：挂在被打的目标身上，
    /// 目标（尸体）被销毁时把属于它的所有地面血迹一起清掉。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BloodStainOwner : MonoBehaviour
    {
        [Tooltip("同一目标最多保留多少块地面血迹，超出后从最早的一块开始移除")]
        [SerializeField, Min(1)] private int maxStains = 18;

        private readonly List<GameObject> stains = new List<GameObject>();

        /// <summary>登记一块地面血迹，它会随本目标一起销毁。</summary>
        public void Add(GameObject stain)
        {
            if (stain == null) return;

            stains.Add(stain);

            while (stains.Count > maxStains)
            {
                Destroy(stains[0]);
                stains.RemoveAt(0);
            }
        }

        private void OnDestroy()
        {
            Clear();
        }

        /// <summary>
        /// 清掉属于本目标的所有地面血迹。对象池复用丧尸时要显式调用，
        /// 因为池化实例不会走 OnDestroy，上一具尸体留下的血迹会挂在新身体下面。
        /// </summary>
        public void Clear()
        {
            for (int i = 0; i < stains.Count; i++)
            {
                if (stains[i] != null) Destroy(stains[i]);
            }

            stains.Clear();
        }
    }
}
