using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Data.Enemy;
using Gameplay.Battle.ActionQueue;
using Gameplay.Data;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>装填结果（运行时可变状态）：Intent 阶段锁定目标，EnemyTurn 阶段执行。Done = 已执行或已放弃（Skip 也算 Done，不卡死）。</summary>
    public sealed class EquippedIntent
    {
        public IIntentStep Step;
        public int[] LockedTargets;
        public bool Done;
    }

    /// <summary>
    /// 敌方 AI 运行时（纯 C#，EnemyController 持有）：行为链游标 / 返回栈 / pending / 意图装填。
    /// 诚实原则：触发器事件只记录 pending，下一次 GetNextIntent 才应用；同回合组目标在揭示时全部锁定，执行期不改。
    /// </summary>
    public sealed class EnemyAIRuntime
    {
        private readonly EnemyAIDataSo _data;
        private readonly ActionQueue _actionQueue;
        private readonly BattleFieldModel _battlefield;
        private readonly ProbabilityManager _probability;
        private readonly int _observerPlayerId;

        private IntentChain _currentChain;
        private int _turnIndex = -1;
        private readonly Stack<(IntentChain chain, int turnIndex)> _returnStack = new();
        private (TriggerBranch branch, bool isGlobal)? _pending;
        private IntentPatternNode _boundNode;

        /// <summary>敌方玩家 ID（= 观察方视角，用于己方核心判断与事件标识）。</summary>
        public int EnemyId { get; }

        public IReadOnlyList<EquippedIntent> CurrentIntents { get; private set; } = Array.Empty<EquippedIntent>();

        internal BattleFieldModel Battlefield => _battlefield;

        public EnemyAIRuntime(
            EnemyAIDataSo data, int enemyId, ActionQueue actionQueue,
            BattleFieldModel battlefield, ProbabilityManager probability)
        {
            _data = data;
            EnemyId = enemyId;
            _observerPlayerId = enemyId;
            _actionQueue = actionQueue;
            _battlefield = battlefield;
            _probability = probability;
            _currentChain = data.MainChain;
            BindGlobalBranches();
        }

        public void Dispose()
        {
            UnbindNodeBranches();
            foreach (var branch in _data.GlobalBranches)
                branch?.Trigger?.Unbind();
        }

        #region Intent 阶段

        public void GetNextIntent()
        {
            if (_currentChain == null || _currentChain.Turns.Count == 0)
            {
                Debug.LogWarning("[EnemyAI] Behavior chain is empty, skipping this turn's intent");
                CurrentIntents = Array.Empty<EquippedIntent>();
                PublishIntentShow();
                return;
            }

            if (_pending == null || !ApplyPending())
                AdvanceChain();

            var node = _currentChain.Turns[_turnIndex];
            BindNodeBranches(node);
            EquipIntents(node);
            PublishIntentShow();
        }

        /// <summary>应用 pending：切换响应链；临时响应压入返回点（主链打断处的下一回合，链尾回绕）。</summary>
        private bool ApplyPending()
        {
            var (branch, isGlobal) = _pending.Value;
            _pending = null;
            if (branch.Response == null || branch.Response.Turns == null || branch.Response.Turns.Count == 0)
            {
                Debug.LogWarning($"[EnemyAI] Trigger {branch.Trigger?.GetType().Name} has invalid response chain, ignoring this trigger");
                return false;
            }

            if (!branch.IsPermanent)
            {
                int nextTurn = _turnIndex + 1;
                if (nextTurn >= _currentChain.Turns.Count) nextTurn = 0;
                _returnStack.Push((_currentChain, nextTurn));
            }

            _currentChain = branch.Response;
            _turnIndex = 0;
            return true;
        }

        /// <summary>沿链前进：链尾时弹栈返回（临时响应结束）/ 主链回 0（永久循环）。</summary>
        private void AdvanceChain()
        {
            _turnIndex++;
            if (_turnIndex < _currentChain.Turns.Count) return;
            if (_returnStack.Count > 0)
                (_currentChain, _turnIndex) = _returnStack.Pop();
            else
                _turnIndex = 0;
        }

        /// <summary>逐条装填：Steps 每条目 = 一次意图执行，计算 K 并调 Resolve 锁定目标；空结果 = 放弃该意图（Skip 政策）。</summary>
        private void EquipIntents(IntentPatternNode node)
        {
            var equipped = new List<EquippedIntent>();
            var matrix = _probability.GetMatrix(_observerPlayerId);
            int k = Math.Max(1, matrix.RemainingCores + 2 + _data.TopKOffset);

            foreach (var entry in node.Steps)
            {
                if (entry?.Step == null) continue;
                int[] targets = null;
                if (entry.Step.Resolver != null)
                {
                    var resolved = entry.Step.Resolver.Resolve(matrix, _battlefield, k);
                    if (resolved == null || resolved.Count == 0) continue;
                    targets = resolved as int[] ?? Enumerable.ToArray(resolved);
                }

                equipped.Add(new EquippedIntent
                {
                    Step = entry.Step,
                    LockedTargets = targets ?? Array.Empty<int>(),
                });
            }

            CurrentIntents = equipped;
        }

        private void PublishIntentShow()
        {
            var display = new IntentDisplayData[CurrentIntents.Count];
            for (int i = 0; i < CurrentIntents.Count; i++)
            {
                display[i] = new IntentDisplayData
                {
                    Type = CurrentIntents[i].Step.Type,
                    NodeIds = CurrentIntents[i].LockedTargets,
                };
            }

            EventBus<EnemyIntentShowEvent>.Publish(new EnemyIntentShowEvent
            {
                EnemyId = EnemyId,
                Intents = display,
            });
        }

        #endregion

        #region EnemyTurn 阶段

        /// <summary>
        /// 组内按配置顺序 Build GA 入队，随后等待队列排空。
        /// 入队循环无 await——EnemyController 事件处理器同步完成入队，BattleManager 以 ActionQueue.IsRunning 等待即可。
        /// 队列内 Validate 失败被跳过（如目标已被玩家摧毁）即视为 Skip 放弃，Done 照常置位。
        /// </summary>
        public async UniTask ExecuteIntent()
        {
            foreach (var intent in CurrentIntents)
            {
                if (intent.Done) continue;
                var action = intent.Step.Build(intent.LockedTargets);
                if (action == null)
                {
                    Debug.LogWarning($"[EnemyAI] {intent.Step.GetType().Name} could not build an action, dropped");
                    intent.Done = true;
                    continue;
                }

                _actionQueue.Enqueue(action);
                intent.Done = true;
            }

            await UniTask.WaitWhile(() => _actionQueue.IsRunning);
        }

        #endregion

        #region 触发器

        /// <summary>触发器命中记录：pending 单槽，全局 > 节点级 > 先触发者优先，已 pending 期间后来的触发忽略。</summary>
        public void NotifyTriggerHit(TriggerBranch branch, bool isGlobal)
        {
            if (_pending == null || (isGlobal && !_pending.Value.isGlobal))
                _pending = (branch, isGlobal);
        }

        private void BindGlobalBranches()
        {
            foreach (var branch in _data.GlobalBranches)
                branch?.Trigger?.Bind(this, branch, true);
        }

        private void BindNodeBranches(IntentPatternNode node)
        {
            if (_boundNode == node) return;
            UnbindNodeBranches();
            _boundNode = node;
            if (node?.Branches == null) return;
            foreach (var branch in node.Branches)
                branch?.Trigger?.Bind(this, branch, false);
        }

        private void UnbindNodeBranches()
        {
            if (_boundNode?.Branches == null) return;
            foreach (var branch in _boundNode.Branches)
                branch?.Trigger?.Unbind();
            _boundNode = null;
        }

        #endregion
    }
}
