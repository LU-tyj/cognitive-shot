using System.Threading;
using Cysharp.Threading.Tasks;
using Managers;
using Utils.StateMachine;

namespace Gameplay.Battle.Turn.States
{
    public abstract class BattleBaseState : IState
    {
        protected readonly BattleManager BM;
        private CancellationTokenSource _cts;

        public bool IsComplete { get; protected set; }

        protected BattleBaseState(BattleManager bm) => BM = bm;

        public virtual void OnEnter()
        {
            IsComplete = false;
            _cts = new CancellationTokenSource();
            ExecuteAsync(_cts.Token).Forget();
        }

        public virtual void OnExit()
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        public virtual void OnUpdate() { }
        public virtual void OnFixedUpdate() { }

        protected abstract UniTask ExecuteAsync(CancellationToken ct);
    }
}
