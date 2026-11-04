namespace Gameplay.Target
{
    /// <summary>视图在选择会话中的交互态（D38）。由 adapter 于会话开始/结束时设定；
    /// 渲染与输入响应由视图内部实现。</summary>
    public enum InteractState
    {
        Normal,       // 会话外常态（默认）
        Dimmed,       // 会话中非法：暗化 + 吞点击（保持 raycastTarget 拦截但无操作，Q2）
        Highlighted,  // 会话中合法：高亮 + 点击上报（OnTargetClicked）
    }
}
