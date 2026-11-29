using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 道路中心线上的一次采样：位置、水平朝向、横向与半宽。
    /// 路面保持水平，所以所有位置都会被压到 y = 0，高度由生成网格时再加。
    /// </summary>
    public struct RoadSample
    {
        public Vector3 Position;
        public Vector3 Forward;
        public Vector3 Right;
        public float HalfWidth;
        public float Distance;

        /// <summary>该点左侧（-Right 方向）允许的最大偏移距离；受曲率限制，float.MaxValue 表示不受限。</summary>
        public float LeftOffsetLimit;

        /// <summary>该点右侧（+Right 方向）允许的最大偏移距离；受曲率限制，float.MaxValue 表示不受限。</summary>
        public float RightOffsetLimit;

        /// <summary>中心线横向偏移 offset 米的点。</summary>
        public Vector3 PointAt(float offset) => Position + Right * offset;
    }

    /// <summary>
    /// 用 Catmull-Rom 把控制点采样成折线。位置和宽度都按同一条样条插值，
    /// 所以路宽变化与弯曲一样是平滑的（不会在控制点处出现折角）。
    /// </summary>
    public static class RoadSpline
    {
        public static List<RoadSample> Sample(
            IReadOnlyList<Vector3> points,
            IReadOnlyList<float> widths,
            float step)
        {
            var samples = new List<RoadSample>();
            int count = Mathf.Min(points.Count, widths.Count);
            if (count < 2) return samples;

            step = Mathf.Max(0.05f, step);

            // 第一遍只采位置与半宽；法线/朝向/距离等弯道松弛之后再统一算
            for (int i = 0; i < count - 1; i++)
            {
                Vector3 p0 = Flatten(points[Mathf.Max(0, i - 1)]);
                Vector3 p1 = Flatten(points[i]);
                Vector3 p2 = Flatten(points[i + 1]);
                Vector3 p3 = Flatten(points[Mathf.Min(count - 1, i + 2)]);

                float w0 = SafeWidth(widths[Mathf.Max(0, i - 1)]);
                float w1 = SafeWidth(widths[i]);
                float w2 = SafeWidth(widths[i + 1]);
                float w3 = SafeWidth(widths[Mathf.Min(count - 1, i + 2)]);

                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / step));
                bool lastSegment = i == count - 2;
                int sampleCount = lastSegment ? steps + 1 : steps;

                for (int s = 0; s < sampleCount; s++)
                {
                    float t = (float)s / steps;
                    samples.Add(new RoadSample
                    {
                        Position = CatmullRom(p0, p1, p2, p3, t),
                        HalfWidth = Mathf.Max(0.1f, CatmullRom(w0, w1, w2, w3, t)) * 0.5f,
                    });
                }
            }

            BuildFrames(samples);
            return samples;
        }

        /// <summary>内侧偏移相对转弯半径的安全系数：0.9 保证偏移点始终在弯心之外。</summary>
        public const float InnerOffsetMargin = 0.9f;

        /// <summary>三点外接圆半径（共线时返回极大值）。</summary>
        private static float CircleRadius(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a;
            Vector3 bc = c - b;
            Vector3 ac = c - a;

            float doubleArea = Vector3.Cross(ab, ac).magnitude;
            if (doubleArea < 1e-6f) return float.MaxValue;

            return ab.magnitude * bc.magnitude * ac.magnitude / (2f * doubleArea);
        }

        /// <summary>按采样位置统一计算朝向、横向、累计距离与曲率允许的偏移上限。</summary>
        private static void BuildFrames(List<RoadSample> samples)
        {
            int last = samples.Count - 1;
            Vector3 previousForward = Vector3.forward;
            float distance = 0f;

            for (int i = 0; i <= last; i++)
            {
                Vector3 forward;
                if (i == 0) forward = samples[1].Position - samples[0].Position;
                else if (i == last) forward = samples[last].Position - samples[last - 1].Position;
                else forward = samples[i + 1].Position - samples[i - 1].Position;

                forward.y = 0f;
                forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : previousForward;
                previousForward = forward;

                if (i > 0) distance += Vector3.Distance(samples[i - 1].Position, samples[i].Position);

                RoadSample sample = samples[i];
                sample.Forward = forward;
                sample.Right = Vector3.Cross(Vector3.up, forward).normalized;
                sample.Distance = distance;
                sample.LeftOffsetLimit = float.MaxValue;
                sample.RightOffsetLimit = float.MaxValue;
                samples[i] = sample;
            }

            // 曲率限制：内侧偏移一旦超过转弯半径就会越过弯心，条带自交成扇形白块。
            // 半径按邻域取最小，避免离散采样的估噪让个别四边形仍然翻折。
            var radii = new float[samples.Count];
            for (int i = 0; i < samples.Count; i++) radii[i] = float.MaxValue;
            for (int i = 1; i < last; i++)
            {
                radii[i] = CircleRadius(samples[i - 1].Position, samples[i].Position, samples[i + 1].Position);
            }

            // 转弯方向由相邻两段方向的叉积（Y 分量）判断：Y<0 左转（内弯在左侧）。
            for (int i = 1; i < last; i++)
            {
                float radius = radii[i];
                for (int k = Mathf.Max(1, i - 2); k <= Mathf.Min(last - 1, i + 2); k++)
                {
                    radius = Mathf.Min(radius, radii[k]);
                }

                if (radius == float.MaxValue) continue;

                float limit = radius * InnerOffsetMargin;
                Vector3 ab = samples[i].Position - samples[i - 1].Position;
                Vector3 bc = samples[i + 1].Position - samples[i].Position;
                float turn = Vector3.Cross(ab, bc).y;

                RoadSample sample = samples[i];
                if (turn < 0f) sample.LeftOffsetLimit = Mathf.Min(sample.LeftOffsetLimit, limit);
                else if (turn > 0f) sample.RightOffsetLimit = Mathf.Min(sample.RightOffsetLimit, limit);
                samples[i] = sample;
            }

            // 两端沿用邻点的限制，避免首尾一两段仍出现折角
            if (last >= 2)
            {
                RoadSample first = samples[0];
                first.LeftOffsetLimit = samples[1].LeftOffsetLimit;
                first.RightOffsetLimit = samples[1].RightOffsetLimit;
                samples[0] = first;

                RoadSample tail = samples[last];
                tail.LeftOffsetLimit = samples[last - 1].LeftOffsetLimit;
                tail.RightOffsetLimit = samples[last - 1].RightOffsetLimit;
                samples[last] = tail;
            }
        }

        /// <summary>按沿线距离查询采样（用于虚线标线这类按距离布点的场合）。</summary>
        public static RoadSample EvaluateAtDistance(IReadOnlyList<RoadSample> samples, float distance)
        {
            if (samples == null || samples.Count == 0) return default;

            int last = samples.Count - 1;
            if (last <= 0) return samples[0];
            if (distance <= samples[0].Distance) return samples[0];
            if (distance >= samples[last].Distance) return samples[last];

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].Distance <= distance) lo = mid;
                else hi = mid;
            }

            RoadSample a = samples[lo];
            RoadSample b = samples[hi];
            float span = b.Distance - a.Distance;
            float t = span > 1e-4f ? Mathf.Clamp01((distance - a.Distance) / span) : 0f;

            Vector3 forward = Vector3.Lerp(a.Forward, b.Forward, t);
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : a.Forward;

            return new RoadSample
            {
                Position = Vector3.Lerp(a.Position, b.Position, t),
                Forward = forward,
                Right = Vector3.Cross(Vector3.up, forward).normalized,
                HalfWidth = Mathf.Lerp(a.HalfWidth, b.HalfWidth, t),
                Distance = distance,
                LeftOffsetLimit = Mathf.Min(a.LeftOffsetLimit, b.LeftOffsetLimit),
                RightOffsetLimit = Mathf.Min(a.RightOffsetLimit, b.RightOffsetLimit),
            };
        }

        private static Vector3 Flatten(Vector3 point)
        {
            point.y = 0f;
            return point;
        }

        private static float SafeWidth(float width) => Mathf.Max(0.1f, width);

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * p1
                           + (-p0 + p2) * t
                           + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                           + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static float CatmullRom(float v0, float v1, float v2, float v3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * v1
                           + (-v0 + v2) * t
                           + (2f * v0 - 5f * v1 + 4f * v2 - v3) * t2
                           + (-v0 + 3f * v1 - 3f * v2 + v3) * t3);
        }
    }
}
