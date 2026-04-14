using _Gameplay.StateMachine;

namespace UI
{
    public class CardViewFSM : BaseStateMachine
    {
        // ── 上下文 ───────────────────────────────────────────
        public CardHandler Handler { get; }
        public CardView    View    { get; }

        // ── 状态实例（CardView 注册 Transition 时引用） ───────
        public readonly IdleState     Idle;
        public readonly HoverState    Hover;
        public readonly DragState     Drag;
        public readonly DisabledState Disabled;
        public readonly ChoosingState Choosing;

        public CardViewFSM(CardView view, CardHandler handler)
        {
            View    = view;
            Handler = handler;

            Idle     = new IdleState(this);
            Hover    = new HoverState(this);
            Drag     = new DragState(this);
            Disabled = new DisabledState(this);
            Choosing = new ChoosingState(this);
        }
        
    }
}