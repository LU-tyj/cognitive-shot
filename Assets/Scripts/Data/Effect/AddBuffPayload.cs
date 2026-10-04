using System;
using System.Collections.Generic;
using Data.Buff;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Managers;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>添加 buff：载体 playerId 来自 TargetSpec 解析（SelfPlayer / OpponentPlayer），
    /// 授予方 = 出牌上下文 LocalPlayerId。授予上下文与 buff 定义分离——同一 BuffDataSo 资产
    /// 可由多张卡引用、各自配置不同 TargetSpec，展示元数据（名称/描述/图标）始终来自资产。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/AddBuff")]
    public sealed class AddBuffPayload : EffectPayload
    {
        [SerializeField] private BuffDataSo _buff;

        public override IGameAction Build(IReadOnlyList<int> selectedIds)
        {
            if (_buff == null || selectedIds == null || selectedIds.Count == 0) return null;
            // 载体恒为 playerId：SelfPlayer → 己方 / OpponentPlayer → 敌方
            return new AddBuffAction(selectedIds[0], BattleManager.Instance.LocalPlayerId, _buff);
        }
    }
}
