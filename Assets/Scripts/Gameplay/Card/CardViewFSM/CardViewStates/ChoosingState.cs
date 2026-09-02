namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 打出前抬起：点击可打卡进入，视觉微浮+放大。
    /// 提交/取消由 OnUpdate 轮询（Owner.UpdateChoosing）：左键 + 鼠标在 PlayZoneMask 内 → 提交
    /// （→ PlayedState）；右键任意位置 / 再点卡 → 取消（→ Idle）。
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
    }
}
