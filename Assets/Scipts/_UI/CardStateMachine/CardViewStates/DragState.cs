using _Gameplay.StateMachine;
using DG.Tweening;
using UnityEngine;

namespace UI
{
    public class DragState : BaseCardViewState
    {
        public DragState(CardViewFSM fsm) : base(fsm)
        {
        }
            
        public override void OnEnter()
        {
            base.OnEnter();
            
            _fsm.Handler.ScaleTo(new Vector3(1.1f, 1.1f, 1f), 0.1f, Ease.OutQuart);
            // 拖拽时拉正旋转，避免手牌扇形旋转影响拖拽视觉
            _fsm.Handler.RotateTo(Vector3.zero, 0.1f, Ease.OutQuart);
            _fsm.View.SetSortingOrder(_fsm.View.BaseSortingOrder + 20);
        }

        public override void OnUpdate()
        {
            // 直接赋值跟随鼠标，不走 Tween（避免跟手延迟感）
            _fsm.View.transform.position = _fsm.Handler.GetMouseWorldPosition();
        }

        public override void OnFixedUpdate() { }

        public override void OnExit()
        {
            _fsm.Handler.KillAll();
        }
    }
}