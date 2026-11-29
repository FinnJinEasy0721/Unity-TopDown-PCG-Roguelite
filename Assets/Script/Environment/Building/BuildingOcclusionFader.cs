using System.Collections.Generic;
using TopDown.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>
    /// 高层挡住玩家视线时整栋淡出：把渲染器的材质整体换成预先生成的 _Fade 版本，
    /// 移开视线再换回来。fade 材质是 ZWrite Off 的，否则玩家会被深度剔除。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildingOcclusionFader : MonoBehaviour
    {
        public struct RendererState
        {
            public MeshRenderer renderer;
            public Material[] opaque;
            public Material[] fade;
        }

        private readonly List<RendererState> states = new List<RendererState>();
        private bool occluded;

        public bool IsOccluded => occluded;

        public void Configure(List<RendererState> newStates)
        {
            states.Clear();
            if (newStates != null) states.AddRange(newStates);

            occluded = false;
            Apply();
        }

        public void SetOccluded(bool value)
        {
            if (occluded == value) return;
            occluded = value;
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < states.Count; i++)
            {
                RendererState state = states[i];
                if (state.renderer == null) continue;

                Material[] materials = occluded ? state.fade : state.opaque;
                if (!IsUsable(materials)) continue;

                state.renderer.sharedMaterials = materials;
                state.renderer.shadowCastingMode = occluded
                    ? ShadowCastingMode.Off
                    : ShadowCastingMode.On;
            }
        }

        private static bool IsUsable(Material[] materials)
        {
            if (materials == null || materials.Length == 0) return false;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) return false;
            }

            return true;
        }

        private void OnEnable()
        {
            if (Application.isPlaying) BuildingOcclusionDirector.Register(this);
        }

        private void OnDisable()
        {
            if (Application.isPlaying) BuildingOcclusionDirector.Unregister(this);
        }
    }

    /// <summary>
    /// 遮挡判定中枢：每 0.1 秒从相机到玩家做一次线段检测，命中的建筑淡出，其余恢复。
    /// 只在运行时存在，编辑期不会在场景里留下对象。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildingOcclusionDirector : MonoBehaviour
    {
        private static BuildingOcclusionDirector instance;

        private readonly List<BuildingOcclusionFader> faders = new List<BuildingOcclusionFader>();
        private readonly HashSet<BuildingOcclusionFader> occludedNow = new HashSet<BuildingOcclusionFader>();
        private readonly RaycastHit[] hits = new RaycastHit[32];

        private float timer;

        public static void Register(BuildingOcclusionFader fader)
        {
            if (fader == null) return;
            EnsureInstance();
            if (instance == null) return;

            if (!instance.faders.Contains(fader)) instance.faders.Add(fader);
        }

        public static void Unregister(BuildingOcclusionFader fader)
        {
            if (instance == null || fader == null) return;
            instance.faders.Remove(fader);
        }

        private static void EnsureInstance()
        {
            if (instance != null) return;

            var existing = FindObjectOfType<BuildingOcclusionDirector>(true);
            if (existing != null)
            {
                instance = existing;
                return;
            }

            var go = new GameObject("BuildingOcclusionDirector");
            instance = go.AddComponent<BuildingOcclusionDirector>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;

            timer = 0.1f;
            Evaluate();
        }

        private void Evaluate()
        {
            occludedNow.Clear();

            Camera camera = Camera.main;
            Transform player = PlayerTarget.Current;

            if (camera != null && player != null)
            {
                // 从玩家向相机发射：相机在玩家后上方，常有半截落在建筑内部，
                // 从相机出发的射线起点可能在盒子里而打不中；从玩家出发一定能命中挡在中间的墙。
                Vector3 from = player.position + Vector3.up * 0.9f;
                Vector3 to = camera.transform.position;
                Vector3 delta = to - from;
                float distance = delta.magnitude;

                if (distance > 0.01f)
                {
                    int count = Physics.RaycastNonAlloc(
                        from, delta / distance, hits, distance, ~0, QueryTriggerInteraction.Ignore);

                    for (int i = 0; i < count; i++)
                    {
                        BuildingOcclusionFader fader = hits[i].collider != null
                            ? hits[i].collider.GetComponentInParent<BuildingOcclusionFader>()
                            : null;

                        if (fader != null) occludedNow.Add(fader);
                    }
                }
            }

            for (int i = faders.Count - 1; i >= 0; i--)
            {
                BuildingOcclusionFader fader = faders[i];
                if (fader == null)
                {
                    faders.RemoveAt(i);
                    continue;
                }

                fader.SetOccluded(occludedNow.Contains(fader));
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
