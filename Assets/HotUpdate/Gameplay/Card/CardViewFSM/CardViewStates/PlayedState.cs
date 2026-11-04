using UnityEngine;

namespace Gameplay.Card.FSM
{
    /// <summary>
    /// 打出后等待态：放大后移到屏幕右侧四分之一处并回正旋转（SetPlayed），让出目标选择视野。OnEnter 通知 CardPlayer 启动打出流程；
    /// 会话取消回 Idle（IsPlayed=false），成功由 CardViewPool 回收。
    /// </summary>
    public class PlayedState : CardViewState
    {
        public override void OnEnter()
        {
            Debug.Log("Entering PlayState");
            base.OnEnter();
            Owner.SetPlayed();
            Owner.NotifyPlayRequested();
        }
        // 无 OnExit 清理：取消回 Idle 时视觉由 IdleState.OnEnter 归位，成功时由池 Reset 复位

        public override void OnExit()
        {
            Debug.Log("Leaving PlayState");
        }
    }
}
