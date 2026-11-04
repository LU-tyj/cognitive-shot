using Cysharp.Threading.Tasks;
using Gameplay.Target;
using UnityEngine;

namespace Gameplay.Card.ActionSteps
{
    /// <summary>效果目标选择步骤：携带箭头原点与 HasCost 发起会话并等待确认。</summary>
    public sealed class SelectTargetStep : IActionStep<TargetResult>
    {
        private readonly ITargetSource _source;
        private readonly Transform _arrowOrigin;
        private readonly bool _hasCost;
        private TargetingSessionRequest _request;

        public SelectTargetStep(ITargetSource source, Transform arrowOrigin, bool hasCost)
        {
            _source = source;
            _arrowOrigin = arrowOrigin;
            _hasCost = hasCost;
        }

        public void OnEnter(ActionContext ctx)
        {
            _request = new TargetingSessionRequest
            {
                Source = _source,
                Reason = TargetingReason.Effect,
                HasCost = _hasCost,
                ArrowOrigin = _arrowOrigin,
            };
        }

        public async UniTask<TargetResult> ExecuteAsync()
        {
            return await TargetSelector.Instance.BeginTargetingAsync(_request);
        }

        public void OnExit() { }
    }
}
