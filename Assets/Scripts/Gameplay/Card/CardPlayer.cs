using Gameplay.Target;
using UI;
using UnityEngine;

namespace Gameplay.Card
{
    public class CardPlayer : MonoBehaviour
    {
        [SerializeField] private CardViewPool _pool;
        [SerializeField] private HandView _handView;

        private ITarget[] _allTargets;

        private void Awake()
        {
            // TODO: 1. 收集场景中所有 ITarget 到 _allTargets，通过 TargetSelector.Instance.RegisterTarget 注册
            //       2. 订阅 EventBus：EnterTargetMode、ExitTargetMode、CardPlayRequested、CardUseAnimationFinished
            //       3. 订阅 TargetSelector.Instance.OnConfirmed、OnCancelled
        }

        private void OnDestroy()
        {
            // TODO: 取消所有订阅
        }

        public bool CanPlay(CardModel model)
        {
            // TODO: 检查费用等条件
            return true;
        }

        /// <summary>出牌意图（CardViewController.PlayedState.OnEnter 直调）。</summary>
        public void OnPlayRequested(int cardId)
        {
            // TODO: 1. 查 CardModel → CostSystem.CanPlay 校验
            //       2. None 模式直接执行；否则 BeginTargeting(Cost) 支付会话 → 效果目标会话
            //       3. 会话成功 → ExecuteCard；失败 → 对应 CardViewController.NotifyCancelled()
        }

        private void OnEnterTargetMode(/* EnterTargetMode e */)
        {
            // TODO: 1. 通过 CardId 查 CardModel → model.AsTargetSource()
            //       2. TargetSelector.Instance.BeginTargeting(source)
        }

        private void OnExitTargetMode(/* ExitTargetMode e */)
        {
            // TODO: TargetSelector.Instance.Cancel()
        }

        private void ExecuteCard(TargetResult result)
        {
            // TODO: 1. 发布 CardPlayed 事件
            //       2. 调效果引擎执行效果
            //       3. 等 CardUseAnimationFinished → HandManager.RemoveCard → CardViewPool.Release
        }

        private void OnCardUseAnimationFinished(/* CardUseAnimationFinished e */)
        {
            // TODO: 回收卡牌到对象池
        }
    }
}
