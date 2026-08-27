namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 打出前抬起：点击可打卡进入，视觉微浮+放大。
    /// 期间激活 PlayZoneMask——点击合法区域提交打出（→ PlayedState），右键/再点卡取消（→ Idle）。
    /// </summary>
    public class ChoosingState : CardViewState
    {
        public override void OnEnter()
        {
            base.OnEnter();
            Owner.SetChoosing();
            PlayZoneMask.Instance?.Activate();
        }

        public override void OnExit()
        {
            Owner.ClearChoosing();
            PlayZoneMask.Instance?.Deactivate();
        }
    }
}
