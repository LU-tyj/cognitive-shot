namespace Gameplay.Target
{
    /// <summary>选择会话的发起原因（D36）。由会话发起方声明，TargetSelector 据此推导显示方案。</summary>
    public enum TargetingReason
    {
        Cost,     // 代价支付选择：高亮手牌合法卡、无箭头、Mask 暗化背景
        Effect,   // 效果目标选择：RequiredCount==1 → 箭头；>1 → 直接点选
        Deploy,   // 核心部署选择：无箭头、无 Mask、点选空节点
    }
}
