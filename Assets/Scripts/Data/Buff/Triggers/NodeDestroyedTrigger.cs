using System;
using UnityEngine;
using Utils.EventBus;

namespace Data.Buff
{
    /// <summary>节点摧毁触发器：每 Every 个节点命中一次（计数为逐实例累计状态，Clone 复制）。
    /// 事件到达时节点已摧毁（由 BattleFieldModel.DestroyNode 发布），以被摧毁节点为目标的效果会在 Validate 被跳过。</summary>
    [Serializable]
    [AddTypeMenu("Data/Buff/Trigger/NodeDestroyed")]
    public sealed class NodeDestroyedTrigger : BuffTrigger<NodeDestroyedEvent>
    {
        [Tooltip("每 N 个节点被摧毁命中一次")]
        public int Every = 1;

        private int _seen;

        protected override bool Evaluate(NodeDestroyedEvent e)
        {
            _seen++;
            if (_seen < Every) return false;
            _seen = 0;
            return true;
        }
    }
}
