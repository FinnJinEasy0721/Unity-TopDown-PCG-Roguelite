using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 把物理射线在简化碰撞体（Box/Capsule）上的命中结果，修正到渲染网格的真实三角面。
    /// 载具只有一个包住整车的 BoxCollider、角色只有一个细胶囊，直接用 hit.point 放弹孔/溅血
    /// 会浮在包围体表面而不是模型上，所以命中后需要再对网格做一次精确求交。
    /// 静态网格的顶点只在首次命中时读取；蒙皮网格每帧最多烘焙一次。
    /// </summary>
    public static class SurfaceHitResolver
    {
        private const float MinDistance = 1e-4f;
        private const int PruneThreshold = 64;

        private sealed class MeshData
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public int[] Triangles;
        }

        private sealed class SkinnedData
        {
            public Mesh Baked;
            public int Frame = -1;
            public bool Failed;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public int[] Triangles;
        }

        private static readonly Dictionary<Mesh, MeshData> MeshCache = new Dictionary<Mesh, MeshData>();
        private static readonly Dictionary<SkinnedMeshRenderer, SkinnedData> SkinnedCache =
            new Dictionary<SkinnedMeshRenderer, SkinnedData>();
        private static readonly Dictionary<Transform, Renderer[]> RendererCache =
            new Dictionary<Transform, Renderer[]>();

        /// <summary>
        /// 尝试把 <paramref name="hit"/> 的命中点修正到该碰撞体所属渲染网格的表面。
        /// 返回 false 表示没有更精确的结果（网格缺失/不可读/射线从缝隙穿过），调用方应继续用原命中。
        /// 输出点与法线均为世界空间，法线朝向射线来向。
        /// </summary>
        public static bool TryResolve(
            in RaycastHit hit,
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            out Vector3 point,
            out Vector3 normal)
        {
            point = hit.point;
            normal = hit.normal;

            Collider collider = hit.collider;
            if (collider == null) return false;

            // 已经贴着真实网格/地形，无需修正
            if (collider is MeshCollider || collider is TerrainCollider) return false;

            Vector3 rayDirection = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.forward;

            float best = Mathf.Max(maxDistance, MinDistance);
            Vector3 bestPoint = default;
            Vector3 bestNormal = default;
            bool found = false;

            foreach (Renderer renderer in CollectRenderers(collider.transform))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

                if (renderer is SkinnedMeshRenderer skinned)
                {
                    SkinnedData data = GetSkinnedData(skinned);
                    if (data == null) continue;

                    if (Intersect(data.Vertices, data.Normals, data.Triangles,
                            skinned.transform.localToWorldMatrix, origin, rayDirection,
                            ref best, ref bestPoint, ref bestNormal))
                    {
                        found = true;
                    }

                    continue;
                }

                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                if (!TryGetMeshData(filter.sharedMesh, out MeshData meshData)) continue;

                if (Intersect(meshData.Vertices, meshData.Normals, meshData.Triangles,
                        renderer.transform.localToWorldMatrix, origin, rayDirection,
                        ref best, ref bestPoint, ref bestNormal))
                {
                    found = true;
                }
            }

            if (!found) return false;

            point = bestPoint;
            normal = bestNormal;
            return true;
        }

        private static bool Intersect(
            Vector3[] vertices,
            Vector3[] normals,
            int[] triangles,
            Matrix4x4 localToWorld,
            Vector3 origin,
            Vector3 rayDirection,
            ref float bestDistance,
            ref Vector3 bestPoint,
            ref Vector3 bestNormal)
        {
            if (vertices == null || triangles == null || triangles.Length < 3) return false;

            Matrix4x4 worldToLocal = localToWorld.inverse;
            Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(origin);
            Vector3 localDirection = worldToLocal.MultiplyVector(rayDirection);

            if (localDirection.sqrMagnitude < 1e-10f) return false;

            // 局部法线转世界：localToWorld 的逆转置
            Matrix4x4 normalMatrix = worldToLocal.transpose;
            bool smoothNormals = normals != null && normals.Length == vertices.Length;

            bool improved = false;

            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];

                if (a >= vertices.Length || b >= vertices.Length || c >= vertices.Length) continue;

                if (!RayTriangle(localOrigin, localDirection,
                        vertices[a], vertices[b], vertices[c], out float t, out float u, out float v))
                {
                    continue;
                }

                Vector3 worldPoint = localToWorld.MultiplyPoint3x4(localOrigin + localDirection * t);
                float distance = Vector3.Dot(worldPoint - origin, rayDirection);
                if (distance <= MinDistance || distance >= bestDistance) continue;

                Vector3 localNormal;
                if (smoothNormals)
                {
                    localNormal = normals[a] * (1f - u - v) + normals[b] * u + normals[c] * v;
                }
                else
                {
                    localNormal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                }

                Vector3 worldNormal = normalMatrix.MultiplyVector(localNormal);
                if (worldNormal.sqrMagnitude < 1e-12f) continue;

                worldNormal.Normalize();
                if (Vector3.Dot(worldNormal, rayDirection) > 0f) worldNormal = -worldNormal;

                bestDistance = distance;
                bestPoint = worldPoint;
                bestNormal = worldNormal;
                improved = true;
            }

            return improved;
        }

        /// <summary>Möller–Trumbore，双面求交，返回命中的射线参数与重心坐标。</summary>
        private static bool RayTriangle(
            Vector3 rayOrigin,
            Vector3 rayDirection,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            out float t,
            out float u,
            out float v)
        {
            t = 0f;
            u = 0f;
            v = 0f;

            Vector3 edge1 = b - a;
            Vector3 edge2 = c - a;
            Vector3 p = Vector3.Cross(rayDirection, edge2);

            float determinant = Vector3.Dot(edge1, p);
            if (Mathf.Abs(determinant) < 1e-9f) return false;

            float inverse = 1f / determinant;
            Vector3 toOrigin = rayOrigin - a;

            u = Vector3.Dot(toOrigin, p) * inverse;
            if (u < 0f || u > 1f) return false;

            Vector3 q = Vector3.Cross(toOrigin, edge1);
            v = Vector3.Dot(rayDirection, q) * inverse;
            if (v < 0f || u + v > 1f) return false;

            t = Vector3.Dot(edge2, q) * inverse;
            return t > 0f;
        }

        private static bool TryGetMeshData(Mesh mesh, out MeshData data)
        {
            if (mesh == null)
            {
                data = null;
                return false;
            }

            if (MeshCache.TryGetValue(mesh, out data) && data.Vertices != null) return true;

            // 未开启 Read/Write 的模型读不到顶点，只能退回碰撞体表面
            if (!mesh.isReadable)
            {
                data = null;
                return false;
            }

            data = new MeshData
            {
                Vertices = mesh.vertices,
                Normals = mesh.normals,
                Triangles = mesh.triangles,
            };

            MeshCache[mesh] = data;
            if (MeshCache.Count > PruneThreshold) PruneMeshCache();
            return true;
        }

        private static SkinnedData GetSkinnedData(SkinnedMeshRenderer skinned)
        {
            if (skinned.sharedMesh == null) return null;

            if (!SkinnedCache.TryGetValue(skinned, out SkinnedData data) || data.Baked == null)
            {
                data = new SkinnedData
                {
                    Baked = new Mesh { name = "SurfaceHitBake", hideFlags = HideFlags.HideAndDontSave },
                };

                SkinnedCache[skinned] = data;
                if (SkinnedCache.Count > PruneThreshold) PruneSkinnedCache();
            }

            if (data.Failed) return null;
            if (data.Frame == Time.frameCount && data.Vertices != null) return data;

            data.Frame = Time.frameCount;

            try
            {
                // 蒙皮网格不是静态几何：每次命中都要按当前骨骼姿态烘焙，
                // 同帧多次命中复用同一份烘焙结果。
                skinned.BakeMesh(data.Baked);
                data.Vertices = data.Baked.vertices;
                data.Normals = data.Baked.normals;
                data.Triangles = data.Baked.triangles;
            }
            catch (Exception)
            {
                data.Failed = true;
                return null;
            }

            if (data.Vertices == null || data.Vertices.Length == 0) return null;
            return data;
        }

        private static Renderer[] CollectRenderers(Transform root)
        {
            if (RendererCache.TryGetValue(root, out Renderer[] cached) && IsUsable(cached)) return cached;

            cached = root.GetComponentsInChildren<Renderer>(true);
            RendererCache[root] = cached;
            if (RendererCache.Count > PruneThreshold) PruneRendererCache();
            return cached;
        }

        private static bool IsUsable(Renderer[] renderers)
        {
            if (renderers == null) return false;

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) return false;
            }

            return true;
        }

        private static void PruneMeshCache()
        {
            var stale = new List<Mesh>();
            foreach (KeyValuePair<Mesh, MeshData> pair in MeshCache)
            {
                if (pair.Key == null) stale.Add(pair.Key);
            }

            foreach (Mesh mesh in stale) MeshCache.Remove(mesh);
        }

        private static void PruneSkinnedCache()
        {
            var stale = new List<SkinnedMeshRenderer>();
            foreach (KeyValuePair<SkinnedMeshRenderer, SkinnedData> pair in SkinnedCache)
            {
                if (pair.Key == null) stale.Add(pair.Key);
            }

            foreach (SkinnedMeshRenderer renderer in stale) SkinnedCache.Remove(renderer);
        }

        private static void PruneRendererCache()
        {
            var stale = new List<Transform>();
            foreach (KeyValuePair<Transform, Renderer[]> pair in RendererCache)
            {
                if (pair.Key == null) stale.Add(pair.Key);
            }

            foreach (Transform transform in stale) RendererCache.Remove(transform);
        }
    }
}
