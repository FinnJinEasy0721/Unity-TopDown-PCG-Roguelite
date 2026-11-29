using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TopDown.UI
{
    /// <summary>
    /// 菜单面板基类：统一处理内容区、行焦点与键鼠导航。
    /// 子类只需要在 <see cref="Build"/> 里排版并用 <see cref="AddRow"/> 注册可导航控件。
    /// </summary>
    public abstract class MenuPanelBase : MonoBehaviour
    {
        private readonly List<IMenuRow> rows = new List<IMenuRow>();
        private int focusIndex = -1;

        private sealed class IntroItem
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector3 BaseScale;
            public float Delay;
        }

        private readonly List<IntroItem> introItems = new List<IntroItem>();
        private readonly List<Coroutine> introRoutines = new List<Coroutine>();
        private bool introBuilt;

        /// <summary>主菜单组合根；暂停菜单的面板没有这个引用，使用时必须判空。</summary>
        public MenuRoot Root { get; private set; }

        /// <summary>导航宿主（主菜单或暂停菜单的组合根）。</summary>
        protected IMenuNavigator Navigator { get; private set; }

        /// <summary>面板内容区（纸张内部的有效区域）。</summary>
        protected RectTransform Area { get; private set; }

        public abstract string PanelTitle { get; }

        /// <summary>是否允许 ESC 返回上一级。</summary>
        public virtual bool CanGoBack => true;

        /// <summary>
        /// 是否由基类处理 ESC。暂停菜单要自己决定「子页返回 / 顶层关闭」，
        /// 所以把 ESC 交给组合根统一处理。
        /// </summary>
        protected virtual bool HandleEscape => true;

        internal void Initialize(MenuRoot root, RectTransform area)
        {
            Root = root;
            Navigator = root;
            InitializeCore(area);
        }

        internal void Initialize(IMenuNavigator host, RectTransform area)
        {
            Root = null;
            Navigator = host;
            InitializeCore(area);
        }

        private void InitializeCore(RectTransform area)
        {
            Area = area;
            Build();
            gameObject.SetActive(false);
        }

        protected abstract void Build();

        public virtual void OnShow()
        {
            SetFocus(0, true);
        }

        public virtual void OnHide()
        {
        }

        /// <summary>
        /// 面板入场：把内容区的顶层元素按兄弟顺序错峰淡入 + 轻微放大。
        /// 只动 CanvasGroup.alpha 与 localScale，不改 anchoredPosition，
        /// 因此不会和各面板自己的位移动画（模式卡悬停等）抢同一个属性。
        /// 由主菜单组合根在 OnShow 之后调用；暂停菜单不走这条路径。
        /// </summary>
        public void PlayEnterAnimation()
        {
            if (Area == null || !isActiveAndEnabled) return;

            EnsureIntroItems();

            StopIntro();

            for (int i = 0; i < introItems.Count; i++)
            {
                Coroutine routine = StartCoroutine(PlayIntroItem(introItems[i]));
                introRoutines.Add(routine);
            }
        }

        private void EnsureIntroItems()
        {            if (introBuilt) return;
            introBuilt = true;

            int index = 0;
            for (int i = 0; i < Area.childCount; i++)
            {
                var child = Area.GetChild(i) as RectTransform;
                if (child == null || !child.gameObject.activeSelf) continue;

                CanvasGroup group = child.GetComponent<CanvasGroup>();
                if (group == null) group = child.gameObject.AddComponent<CanvasGroup>();

                introItems.Add(new IntroItem
                {
                    Rect = child,
                    Group = group,
                    BaseScale = child.localScale,
                    // 前面留 0.05s：转场黑板还没扫干净时元素就开始淡入，不会出现"空面板"
                    Delay = 0.05f + index * 0.05f,
                });

                index++;
            }
        }

        private IEnumerator PlayIntroItem(IntroItem item)
        {
            if (item == null || item.Rect == null) yield break;

            const float duration = 0.40f;

            if (item.Group != null) item.Group.alpha = 0f;
            item.Rect.localScale = item.BaseScale * 0.965f;

            float elapsed = 0f;
            while (elapsed < item.Delay)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                if (item.Group != null) item.Group.alpha = eased;
                if (item.Rect != null) item.Rect.localScale = item.BaseScale * Mathf.Lerp(0.965f, 1f, eased);
                yield return null;
            }

            if (item.Group != null) item.Group.alpha = 1f;
            if (item.Rect != null) item.Rect.localScale = item.BaseScale;
        }

        private void StopIntro()
        {
            for (int i = 0; i < introRoutines.Count; i++)
            {
                if (introRoutines[i] != null) StopCoroutine(introRoutines[i]);
            }
            introRoutines.Clear();

            // 上一次没播完就被隐藏的元素会停在半透明状态，先归位
            for (int i = 0; i < introItems.Count; i++)
            {
                IntroItem item = introItems[i];
                if (item.Group != null) item.Group.alpha = 1f;
                if (item.Rect != null) item.Rect.localScale = item.BaseScale;
            }
        }

        /// <summary>
        /// 场景切换会直接销毁整棵菜单，入场协程必须在这里停掉，
        /// 否则会持续访问已销毁的 CanvasGroup/Image，刷满 MissingReferenceException。
        /// </summary>
        protected virtual void OnDestroy()
        {
            StopAllCoroutines();
            introRoutines.Clear();
            introItems.Clear();
        }

        public void AddRow(IMenuRow row)
        {
            if (row != null) rows.Add(row);
        }

        public void ClearRows()
        {
            rows.Clear();
            focusIndex = -1;
        }

        /// <summary>
        /// 把焦点列表裁剪到指定长度。用于重建动态列表（例如按槽位类别过滤武器清单）：
        /// 先裁掉尾部旧行，再创建新行。
        /// </summary>
        protected void TrimRows(int count)
        {
            if (count < 0) count = 0;
            if (count >= rows.Count) return;

            for (int i = count; i < rows.Count; i++) rows[i].SetFocused(false);
            rows.RemoveRange(count, rows.Count - count);

            if (focusIndex >= rows.Count)
            {
                focusIndex = rows.Count - 1;
                if (focusIndex >= 0) rows[focusIndex].SetFocused(true);
            }
        }

        public int FocusIndex => focusIndex;

        /// <summary>当前已注册的可导航控件数量。</summary>
        public int RowCount => rows.Count;

        public void SetFocus(int index, bool force = false)
        {
            if (rows.Count == 0) return;
            index = ((index % rows.Count) + rows.Count) % rows.Count;
            if (!force && index == focusIndex) return;

            if (focusIndex >= 0 && focusIndex < rows.Count) rows[focusIndex].SetFocused(false);
            focusIndex = index;
            rows[focusIndex].SetFocused(true);
        }

        public void FocusRow(IMenuRow row)
        {
            int index = rows.IndexOf(row);
            if (index >= 0) SetFocus(index);
        }

        protected virtual void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (HandleEscape && keyboard.escapeKey.wasPressedThisFrame)
            {
                Back();
                return;
            }

            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) MoveFocus(-1);
            else if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) MoveFocus(1);
            else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) AdjustFocus(-1);
            else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) AdjustFocus(1);
            else if (keyboard.enterKey.wasPressedThisFrame
                     || keyboard.numpadEnterKey.wasPressedThisFrame
                     || keyboard.spaceKey.wasPressedThisFrame) SubmitFocused();
        }

        protected virtual void MoveFocus(int delta)
        {
            SetFocus(focusIndex < 0 ? 0 : focusIndex + delta);
        }

        protected virtual void AdjustFocus(int direction)
        {
            if (focusIndex >= 0 && focusIndex < rows.Count) rows[focusIndex].Adjust(direction);
        }

        protected virtual void SubmitFocused()
        {
            if (focusIndex >= 0 && focusIndex < rows.Count) rows[focusIndex].Submit();
        }

        protected void Back()
        {
            if (CanGoBack) Navigator?.Back(this);
        }
    }
}
