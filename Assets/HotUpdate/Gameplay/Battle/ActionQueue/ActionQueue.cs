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

    /// <summary>效果执行队列：普通动作 FIFO；所有已产生反应 FIFO，先于待执行普通动作结算。纯 C#，BattleManager 持有。</summary>
    public class ActionQueue
    {
        public const int MaxReactionDepth = 8;

        private readonly LinkedList<GAEntry> _queue = new();
        // A single queue: reactions occupy its prefix, in production order.
        // Keep a node marker rather than infer ordering from identity or chain depth.
        private LinkedListNode<GAEntry> _reactionTail;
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
            foreach (var entry in _submissionReactions) AppendReaction(entry);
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
                Debug.LogWarning("[ActionQueue] Ignoring null action");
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
                Debug.LogWarning("[ActionQueue] Ignoring null action");
                return;
            }

            int depth = (_isRunning ? _current.Depth : 0) + 1;
            if (depth > MaxReactionDepth)
            {
                Debug.LogWarning($"[ActionQueue] {action.GetType().Name} reaction depth {depth} exceeds limit {MaxReactionDepth}, enqueue rejected");
                return;
            }

            var entry = new GAEntry { Action = action, Depth = depth };
            if (IsCollectingSubmission) { _submissionReactions.Add(entry); return; }
            AppendReaction(entry);
            if (!_isRunning)
                DriveQueue().Forget();
        }

        /// <summary>在待执行普通动作之前追加反应（跨批 FIFO，统一 depth、单点上限检查）。
        /// 队列空闲时 depth 0——与后续顶层效果同批结算；执行中 depth = 当前执行 depth + 1（反应）。</summary>
        public void InsertFrontBatch(IReadOnlyList<IGameAction> actions)
        {
            if (actions == null || actions.Count == 0) return;

            int depth = _isRunning ? _current.Depth + 1 : 0;
            if (depth > MaxReactionDepth)
            {
                Debug.LogWarning($"[ActionQueue] Reaction batch depth {depth} exceeds limit {MaxReactionDepth}, enqueue rejected");
                return;
            }

            if (IsCollectingSubmission)
            {
                foreach (var action in actions) if (action != null)
                    _submissionReactions.Add(new GAEntry { Action = action, Depth = depth });
                return;
            }
            foreach (var action in actions)
            {
                if (action == null) continue;
                AppendReaction(new GAEntry { Action = action, Depth = depth });
            }
            if (!_isRunning)
                DriveQueue().Forget();
        }

        private void AppendReaction(GAEntry entry)
        {
            _reactionTail = _reactionTail == null
                ? _queue.AddFirst(entry)
                : _queue.AddAfter(_reactionTail, entry);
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
                _reactionTail = null;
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

                    var first = _queue.First;
                    _current = first.Value;
                    if (first == _reactionTail) _reactionTail = null;
                    _queue.RemoveFirst();
                    var entry = _current;

                    if (!entry.Action.Validate(_context))
                    {
                        Debug.LogWarning($"[ActionQueue] {entry.Action.GetType().Name} failed Validate, skipped");
                        if (SettleIfReady(entry)) break;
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

                    if (SettleIfReady(entry)) break;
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

        private bool SettleIfReady(GAEntry completed)
        {
            if (!ShouldSettle(completed)) return false;
            Debug.Log($"[ActionQueue] Resolution point (depth {completed.Depth}, generated reactions resolved)");
            if (!_isBattleOver(_context)) return false;
            Debug.Log("[ActionQueue] Resolution: battle over, clearing remaining queue");
            Clear();
            return true;
        }

        private bool ShouldSettle(GAEntry completed)
        {
            if (_queue.Count == 0) return true;
            // FIFO children can be shallower than the last completed reaction.
            // Depth limits chain growth only; it must never choose settlement order.
            return _reactionTail == null && completed.Depth > 0;
        }
    }
}
