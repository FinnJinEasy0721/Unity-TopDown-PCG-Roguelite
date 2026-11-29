using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Vehicle
{
    /// <summary>
    /// 螺旋桨/旋翼旋转控制器：按每个桨叶自己的局部轴以角速度旋转，
    /// 油门（0..1）控制目标转速，起动/停机会按 <see cref="spoolSeconds"/> 平滑加/减速。
    /// 支持多组桨叶（直升机的主旋翼 + 尾桨、飞机的多个螺旋桨）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RotorSpinner : MonoBehaviour
    {
        [Serializable]
        public sealed class Rotor
        {
            [Tooltip("要旋转的枢轴节点；桨叶网格作为它的子物体即可")]
            public Transform pivot;

            [Tooltip("自转轴（枢轴本地空间）。主旋翼通常是竖直轴，尾桨是水平轴")]
            public Vector3 localAxis = Vector3.up;

            [Tooltip("满油门时的转速（度/秒）")]
            [Min(0f)] public float maxDegreesPerSecond = 900f;

            [Tooltip("旋转方向，-1 表示反转")]
            public float direction = 1f;
        }

        [Header("桨叶")]
        [Tooltip("留空且开启自动收集时，会按名字里的 rotor / prop / blade / fan 自动查找")]
        [SerializeField] private Rotor[] rotors = Array.Empty<Rotor>();
        [SerializeField] private bool autoCollectRotors = true;

        [Header("运转")]
        [Tooltip("启动时的油门（0 停转，1 全速）")]
        [SerializeField, Range(0f, 1f)] private float startThrottle = 1f;
        [Tooltip("当前油门对应的目标油门")]
        [SerializeField, Range(0f, 1f)] private float targetThrottle = 1f;
        [Tooltip("从 0 加到满油门所需时间（秒），停机也按这个速度回落")]
        [SerializeField, Min(0.01f)] private float spoolSeconds = 1.2f;

        private float currentThrottle;

        /// <summary>目标油门（0..1）。</summary>
        public float TargetThrottle => targetThrottle;

        /// <summary>当前实际油门（0..1），随加速/减速变化。</summary>
        public float CurrentThrottle => currentThrottle;

        /// <summary>是否在转（目标油门大于 0 或还没完全停下）。</summary>
        public bool IsSpinning => targetThrottle > 0.001f || currentThrottle > 0.001f;

        private void Awake()
        {
            CollectRotorsIfNeeded();
            currentThrottle = Mathf.Clamp01(startThrottle);
            targetThrottle = currentThrottle;
        }

        private void Update()
        {
            float rate = 1f / Mathf.Max(0.01f, spoolSeconds);
            currentThrottle = Mathf.MoveTowards(currentThrottle, targetThrottle, rate * Time.deltaTime);

            if (currentThrottle <= 0.0001f || rotors == null) return;

            float deltaTime = Time.deltaTime;
            for (int i = 0; i < rotors.Length; i++)
            {
                Rotor rotor = rotors[i];
                if (rotor == null || rotor.pivot == null) continue;

                Vector3 axis = rotor.localAxis.sqrMagnitude > 1e-6f ? rotor.localAxis.normalized : Vector3.up;
                float degrees = rotor.maxDegreesPerSecond * currentThrottle * rotor.direction * deltaTime;

                rotor.pivot.localRotation *= Quaternion.AngleAxis(degrees, axis);
            }
        }

        #region 对外接口

        /// <summary>设置目标油门（0..1），会按 spoolSeconds 平滑过渡。</summary>
        public void SetThrottle(float value) => targetThrottle = Mathf.Clamp01(value);

        /// <summary>全速启动。</summary>
        public void StartSpin() => SetThrottle(1f);

        /// <summary>停机（平滑减速到 0）。</summary>
        public void StopSpin() => SetThrottle(0f);

        /// <summary>在转/停之间切换。</summary>
        public void ToggleSpin() => SetThrottle(IsSpinning ? 0f : 1f);

        [ContextMenu("旋翼/启动")]
        private void ContextStart() => StartSpin();

        [ContextMenu("旋翼/停止")]
        private void ContextStop() => StopSpin();

        #endregion

        private void OnValidate()
        {
            if (rotors == null) return;

            foreach (Rotor rotor in rotors)
            {
                if (rotor != null) rotor.maxDegreesPerSecond = Mathf.Max(0f, rotor.maxDegreesPerSecond);
            }
        }

        /// <summary>没手动指定桨叶时，按名字自动收集，并根据桨盘厚度推断自转轴。</summary>
        private void CollectRotorsIfNeeded()
        {
            if (!autoCollectRotors || (rotors != null && rotors.Length > 0)) return;

            var candidates = new List<Transform>();
            var pivots = new List<Transform>();

            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child == transform) continue;

                string name = child.name.ToLowerInvariant();
                if (!name.Contains("rotor") && !name.Contains("prop") && !name.Contains("blade") && !name.Contains("fan"))
                {
                    continue;
                }

                candidates.Add(child);
                if (name.Contains("pivot") || name.Contains("hub") || name.Contains("axis")) pivots.Add(child);
            }

            // 有明确的枢轴就只用枢轴，否则退回到所有候选
            List<Transform> chosen = pivots.Count > 0 ? pivots : candidates;
            if (chosen.Count == 0) return;

            var result = new Rotor[chosen.Count];
            for (int i = 0; i < chosen.Count; i++)
            {
                result[i] = new Rotor
                {
                    pivot = chosen[i],
                    localAxis = GuessAxis(chosen[i]),
                    maxDegreesPerSecond = 900f,
                    direction = 1f,
                };
            }

            rotors = result;
        }

        /// <summary>用桨盘最薄的那个方向当作自转轴（桨叶是一个薄盘）。</summary>
        private static Vector3 GuessAxis(Transform pivot)
        {
            var renderer = pivot.GetComponentInChildren<Renderer>(true);
            if (renderer == null) return Vector3.up;

            Vector3 size = renderer.localBounds.size;
            if (size.x <= size.y && size.x <= size.z) return Vector3.right;
            if (size.y <= size.x && size.y <= size.z) return Vector3.up;
            return Vector3.forward;
        }
    }
}
