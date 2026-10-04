using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Gameplay.Battle.ActionQueue
{
    public struct GAEntry
    {
        public IGameAction Action;
        public int Depth;
    }

    /// <summary>效果执行队列：FIFO + 前端插队（反应型效果），深度批界结算。纯 C#，BattleManager 持有。</summary>
    public class ActionQueue
    {
        public const int MaxReactionDepth = 8;

        private readonly LinkedList<GAEntry> _queue = new();
        private readonly GameContext _context;
        private readonly Func<GameContext, bool> _isBattleOver;
        private bool _isRunning;
        private bool _paused;
        private GAEntry _current;
        private bool _executing;

        public bool IsRunning => _isRunning;

        public ActionQueue(GameContext context, Func<GameContext, bool> isBattleOver)
        {
            _context = context;
            _isBattleOver = isBattleOver;
            context.Queue = this;
        }

        public void Enqueue(IGameAction action)
        {
            if (action == null)
            {
                Debug.LogWarning("[ActionQueue] 忽略 null 行动");
                return;
            }

            _queue.AddLast(new GAEntry { Action = action, Depth = 0 });
            if (!_isRunning)
                DriveQueue().Forget();
        }

        public void InsertFront(IGameAction action)
        {
            if (action == null)
            {
                Debug.LogWarning("[ActionQueue] 忽略 null 行动");
                return;
            }

            int depth = (_isRunning ? _current.Depth : 0) + 1;
            if (depth > MaxReactionDepth)
            {
                Debug.LogWarning($"[ActionQueue] {action.GetType().Name} 反应深度 {depth} 超过上限 {MaxReactionDepth}，拒绝入队");
                return;
            }

            _queue.AddFirst(new GAEntry { Action = action, Depth = depth });
            if (!_isRunning)
                DriveQueue().Forget();
        }

        /// <summary>保序批量前端插入（一个事件的反应 = 一个批次，统一 depth、单点上限检查）。
        /// 队列空闲时 depth 0——与后续顶层效果同批结算；执行中 depth = 当前执行 depth + 1（反应）。</summary>
        public void InsertFrontBatch(IReadOnlyList<IGameAction> actions)
        {
            if (actions == null || actions.Count == 0) return;

            int depth = _isRunning ? _current.Depth + 1 : 0;
            if (depth > MaxReactionDepth)
            {
                Debug.LogWarning($"[ActionQueue] 反应批深度 {depth} 超过上限 {MaxReactionDepth}，拒绝入队");
                return;
            }

            // 逆序 AddFirst：链表前端插入会反转顺序，倒序遍历保持批内原序
            for (int i = actions.Count - 1; i >= 0; i--)
            {
                if (actions[i] == null)
                {
                    Debug.LogWarning("[ActionQueue] 忽略 null 行动");
                    continue;
                }
                _queue.AddFirst(new GAEntry { Action = actions[i], Depth = depth });
            }
            if (!_isRunning)
                DriveQueue().Forget();
        }

        public void Pause() => _paused = true;

        public void Resume() => _paused = false;

        public void Clear()
        {
            if (_executing && _current.Action != null)
                _current.Action.Cancel(_context);
            _queue.Clear();
            _paused = false;
        }

        private async UniTask DriveQueue()
        {
            _isRunning = true;
            while (_queue.Count > 0)
            {
                await UniTask.WaitWhile(() => _paused);
                if (_queue.Count == 0) break;

                _current = _queue.First.Value;
                _queue.RemoveFirst();
                var entry = _current;

                if (!entry.Action.Validate(_context))
                {
                    Debug.LogWarning($"[ActionQueue] {entry.Action.GetType().Name} Validate 失败，已跳过");
                    continue;
                }

                _executing = true;
                GameActionResult result;
                try
                {
                    result = await entry.Action.ExecuteAsync(_context);
                }
                finally
                {
                    _executing = false;
                }

                Debug.Log($"[ActionQueue] {entry.Action.GetType().Name} → {result.ResultKind} | {result.Description}");

                if (ShouldSettle(entry))
                {
                    Debug.Log($"[ActionQueue] 结算点（depth {entry.Depth} 批界完成）");
                    if (_isBattleOver(_context))
                    {
                        Debug.Log("[ActionQueue] 结算：战斗结束，清空剩余队列");
                        Clear();
                        break;
                    }
                }
            }
            _isRunning = false;
        }

        private bool ShouldSettle(GAEntry completed)
        {
            if (_queue.Count == 0) return true;
            return _queue.First.Value.Depth < completed.Depth;
        }
    }
}
