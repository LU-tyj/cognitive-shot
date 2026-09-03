using UnityEngine;

namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 打出后等待态：视觉同 Hover（放大上移置顶）。OnEnter 通知 CardPlayer 启动打出流程；
    /// 会话取消回 Idle（IsPlayed=false），成功由 CardViewPool 回收。
    /// </summary>
    public class PlayedState : CardViewState
    {
        public override void OnEnter()
        {
            Debug.Log("进入 PlayState");
            base.OnEnter();
            Owner.SetPlayed();
            Owner.NotifyPlayRequested();
        }
        // 无 OnExit 清理：取消回 Idle 时视觉由 IdleState.OnEnter 归位，成功时由池 Reset 复位

        public override void OnExit()
        {
            Debug.Log("离开 PlayState");
        }
    }
}
