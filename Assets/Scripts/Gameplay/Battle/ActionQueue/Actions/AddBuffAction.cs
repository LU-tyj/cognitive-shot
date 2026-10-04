using Cysharp.Threading.Tasks;
using Data.Buff;
using Gameplay.Battle.Buff;
using Managers;

namespace Gameplay.Battle.ActionQueue.Actions
{
    /// <summary>战斗内添加 buff 的队列条目：执行时数据 → 运行时实例（CreateRuntime）并注册进 BuffManager。</summary>
    public class AddBuffAction : GameAction
    {
        private readonly int _playerId;         // 载体（容器键）
        private readonly int _ownerPlayerId;    // 授予方（Build 时解析：出牌上下文 = LocalPlayerId；AI 直调时显式传敌方侧）
        private readonly BuffDataSo _buffData;

        public AddBuffAction(int playerId, int ownerPlayerId, BuffDataSo buffData)
        {
            _playerId = playerId;
            _ownerPlayerId = ownerPlayerId;
            _buffData = buffData;
        }

        public override bool Validate(GameContext ctx)
            => _buffData != null && BattleManager.Instance != null && BattleManager.Instance.BuffManager != null;

        public override UniTask<GameActionResult> ExecuteAsync(GameContext ctx)
        {
            var runtime = _buffData.CreateRuntime(_playerId, _ownerPlayerId);
            BattleManager.Instance.BuffManager.AddBuff(runtime, BuffScope.Battle);
            return UniTask.FromResult(new GameActionResult(
                GameActionResult.Kind.Success, $"Buff[{_buffData.BuffName}] → {_playerId}"));
        }
    }
}
