namespace Gameplay.Target
{
    /// <summary>选择会话中的视图契约（D38）：adapter 设定交互态与上下文；
    /// 渲染与输入响应由视图内部实现。context 为 null = 退出会话。</summary>
    public interface ITargetView
    {
        void SetInteractState(InteractState state);
        void SetTargetingContext(TargetingSessionContext context);
    }
}
