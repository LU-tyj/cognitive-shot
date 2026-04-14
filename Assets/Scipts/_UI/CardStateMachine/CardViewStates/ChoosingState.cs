using UnityEngine;
using Util.Tools;

namespace UI
{
    /// <summary>
    /// 目标选择状态。
    /// 卡牌已被玩家激活（点选或拖起），等待玩家用箭头指向目标。
    ///
    /// ── 视觉表现 ────────────────────────────────────────────
    ///   • 与 HoverState 相同的放大 + 上移效果（进入时已由 OnEnter 设置）
    ///   • BezierArrows 跟随鼠标实时绘制（由 CardView.EnterChoosing() 启动）
    ///
    /// ── 退出条件（由 CardView.RegisterTransitions() 声明） ──
    ///   • 右键按下  → CardView.IsChoosingCancelled == true
    ///                → OnUpdate() 调用 view.OnChoosingCancelled()
    ///                → _isChoosing = false → Transition → Idle
    ///   • 选中目标  → TargetView 调用 view.OnTargetConfirmed()
    ///                → _isChoosing = false → Transition → Idle（再到 Played）
    /// </summary>
    public class ChoosingState : BaseCardViewState
    {
        public ChoosingState(CardViewFSM fsm) : base(fsm) { }

        // ════════════════════════════════════════════════════
        //  Enter
        // ════════════════════════════════════════════════════

        public override void OnEnter()
        {
            base.OnEnter();

            // ── 视觉：与 HoverState 完全一致的放大 + 上移 ──
            _fsm.Handler.ScaleTo(new Vector3(1.25f, 1.25f, 1f), 0.15f);
            _fsm.Handler.MoveTo(_fsm.View.OriginalPosition + Vector3.up * 0.4f, 0.15f);
            _fsm.View.SetSortingOrder(99);

            // ── 激活箭头，起点绑定到卡牌 Transform ──────────
            // BezierArrows 每帧自行跟随鼠标，不需要在 OnUpdate 里手动驱动
            _fsm.View.EnterChoosing();
        }

        // ════════════════════════════════════════════════════
        //  Update
        // ════════════════════════════════════════════════════

        public override void OnUpdate()
        {
            // CardView.Update() 已在 FSM.Update() 之前检测右键并写入 IsChoosingCancelled，
            // 此处直接消费，不需要再读 InputSystem。
            if (_fsm.View.IsChoosingCancelled)
            {
                // 清理标志位 + 隐藏箭头，_isChoosing 置 false 后 Transition 自动触发
                _fsm.View.OnChoosingCancelled();
            }
        }

        // ════════════════════════════════════════════════════
        //  Exit
        // ════════════════════════════════════════════════════

        public override void OnExit()
        {
            BezierArrows.Instance.Hide();
        }
    }
}