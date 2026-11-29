namespace TopDown.UI
{
    /// <summary>
    /// 面板导航宿主的最小契约。主菜单与暂停菜单各自持有自己的面板集合，
    /// <see cref="MenuPanelBase"/> 只通过这个接口请求「返回上一级」，
    /// 因此同一套键鼠导航逻辑可以被两个组合根复用。
    /// </summary>
    public interface IMenuNavigator
    {
        void Back(MenuPanelBase from);
    }
}
