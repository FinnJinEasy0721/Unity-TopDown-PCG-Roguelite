using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 面板基类：一次构建、订阅模型事件、逐帧推进动画、销毁时退订。
    /// 面板是普通 C# 类而不是 MonoBehaviour，避免在预制体上堆积 HUD 组件。
    /// </summary>
    public abstract class HudWidget
    {
        protected HudContext Ctx { get; private set; }

        public void Initialize(HudContext context)
        {
            Ctx = context;
            Build(context.PanelLayer);
            Bind();
            RefreshAll();
        }

        /// <summary>创建 UI 层级。</summary>
        protected abstract void Build(RectTransform parent);

        /// <summary>订阅 <see cref="HudContext.Model"/> 的事件。</summary>
        protected virtual void Bind()
        {
        }

        /// <summary>把模型的当前值写入所有控件（构建完成与事件触发时调用）。</summary>
        protected virtual void RefreshAll()
        {
        }

        public virtual void Tick(float deltaTime)
        {
        }

        public virtual void Dispose()
        {
        }
    }
}
