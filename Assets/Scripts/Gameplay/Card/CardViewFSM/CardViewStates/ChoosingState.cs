using Gameplay.Target;
using UnityEngine;

namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 卡牌进入目标选择模式。仅管理自身视觉（微浮+放大），不做任何目标选择逻辑。
    /// 目标选择委托给 TargetSelector，通过 EventBus 通知 CardPlayer 启动选目标会话。
    /// </summary>
    public class ChoosingState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetChoosing();
            if (TargetSelector.Instance != null)
                TargetSelector.Instance.ShowArrow(Owner.transform);
            // 通知 CardPlayer 启动目标选择会话
            // EventBus.Publish(new EnterTargetMode { CardId = Owner.CardId });
            Debug.Log($"[ChoosingState] Enter: {Owner.CardId}");
        }

        public override void OnExit()
        {
            Owner.ClearChoosing();
            if (TargetSelector.Instance != null)
                TargetSelector.Instance.HideArrow();
            // 通知 CardPlayer 退出目标选择会话
            // EventBus.Publish(new ExitTargetMode());
            Debug.Log($"[ChoosingState] Exit: {Owner.CardId}");
        }
    }
}
