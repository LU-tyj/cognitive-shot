namespace Gameplay.Target
{
    /// <summary>选择会话的交互态桥接。注册表仅用于会话适配定位，适配器不计算合法集。</summary>
    public interface ITargetingViewAdapter
    {
        void OnValidSetChanged(TargetingSessionContext context);
    }
}
