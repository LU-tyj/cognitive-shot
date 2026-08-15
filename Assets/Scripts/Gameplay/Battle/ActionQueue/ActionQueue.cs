using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Battle.ActionQueue
{
    public class ActionQueue
    {
        private readonly Queue<GameAction> _queue = new();
        private bool _isExecuting;

        public bool IsExecuting => _isExecuting;

        public void Enqueue(GameAction action)
        {
            _queue.Enqueue(action);
            if (_isExecuting) return;

            _isExecuting = true;
            try
            {
                while (_queue.Count > 0)
                {
                    var next = _queue.Dequeue();
                    if (next.Validate())
                        next.Execute();
                    else
                        Debug.LogWarning($"[ActionQueue] {next.GetType().Name} Validate 失败，已跳过");
                }
            }
            finally
            {
                _isExecuting = false;
            }
        }

        public void InsertFront(GameAction action)
        {
            // RelicManager 设计完成后实现：反应型效果插队执行
            Debug.LogWarning($"[ActionQueue] InsertFront 未实现，{action.GetType().Name} 被忽略");
        }
    }
}