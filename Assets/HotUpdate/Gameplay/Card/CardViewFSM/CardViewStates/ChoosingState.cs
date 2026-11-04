using UnityEngine.EventSystems;

using Gameplay.Card.Runtime;

namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 打出前抬起：点击可打卡进入，视觉微浮+放大。
    /// 左键点击（OnPointerClick）：点在 PlayZoneMask 内 → 提交（→ PlayedState）；
    /// 点在其他处 → 取消（→ Idle）。右键任意位置取消由 OnUpdate 轮询（Owner.UpdateChoosing）。
    /// </summary>
    public class ChoosingState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetChoosing();
        }

        public override void OnExit()
        {
            Owner.ClearChoosing();
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            Owner.UpdateChoosing();
            Owner.FollowMouse();
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (PlayZoneMask.Instance != null && PlayZoneMask.Instance.ContainsScreenPoint(eventData.position))
                Owner.Play();
            else
                Owner.CancelChoosing();
        }
    }
}
