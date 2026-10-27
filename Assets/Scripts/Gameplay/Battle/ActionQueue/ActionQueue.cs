using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Utils.EventBus;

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
        private int _submissionDepth;
        private readonly List<GAEntry> _submissionReactions = new();
        private readonly List<GAEntry> _submissionActions = new();
        public bool IsCollectingSubmission => _submissionDepth > 0;
        public void BeginSubmission() => _submissionDepth++;
        public void EndSubmission()
        {
            if (_submissionDepth <= 0) throw new InvalidOperationException("Unbalanced submission");
            if (--_submissionDepth > 0) return;
            for (int i = _submissionReactions.Count - 1; i >= 0; i--) _queue.AddFirst(_submissionReactions[i]);
            foreach (var entry in _submissionActions) _queue.AddLast(entry);
            _submissionReactions.Clear();
            _submissionActions.Clear();
            if (!_isRunning && _queue.Count > 0) DriveQueue().Forget();
        }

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

            var entry = new GAEntry { Action = action, Depth = 0 };
            if (IsCollectingSubmission) { _submissionActions.Add(entry); return; }
            _queue.AddLast(entry);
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

            var entry = new GAEntry { Action = action, Depth = depth };
            if (IsCollectingSubmission) { _submissionReactions.Add(entry); return; }
            _queue.AddFirst(entry);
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

            if (IsCollectingSubmission)
            {
                foreach (var action in actions) if (action != null)
                    _submissionReactions.Add(new GAEntry { Action = action, Depth = depth });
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
            try
            {
                if (_executing && _current.Action != null) _current.Action.Cancel(_context);
            }
            finally
            {
                _queue.Clear();
                _submissionActions.Clear();
                _submissionReactions.Clear();
                _paused = false;
            }
        }

        private async UniTask DriveQueue()
        {
            _isRunning = true;
            try
            {
                EventBus<CardPlayStateChangedEvent>.Publish(new CardPlayStateChangedEvent());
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
            }
            catch (Exception exception) { Clear(); Debug.LogException(exception); }
            finally
            {
                _isRunning = false;
                _executing = false;
                EventBus<CardPlayStateChangedEvent>.Publish(new CardPlayStateChangedEvent());
            }
        }

        private bool ShouldSettle(GAEntry completed)
        {
            if (_queue.Count == 0) return true;
            return _queue.First.Value.Depth < completed.Depth;
        }
    }
}
