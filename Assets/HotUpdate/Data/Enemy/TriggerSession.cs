using System;
using Gameplay.Enemy.EnemyAI;
using UnityEngine;
using Utils.EventBus;

namespace Data.Enemy
{
    /// <summary>
    /// 触发器多态基类：条件自带参数，命中后经 EnemyAIRuntime.NotifyTriggerHit 记录 pending，
    /// 下一次 GetNextIntent 才应用（诚实原则：已揭示的意图不因玩家回合内事件改变）。
    /// </summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Enemy", "Assembly-CSharp", "TriggerSession")]
    public abstract class TriggerSession
    {
        public abstract void Bind(EnemyAIRuntime runtime, TriggerBranch owner, bool isGlobal);

        public abstract void Unbind();

        /// <summary>Editor 校验：OnValidate 时检查参数范围。</summary>
        public virtual void Validate() { }
    }

    /// <summary>己方血量低于阈值触发。HP 系统尚未落地（MVP 边界），落地后订阅 HpChangedEvent。</summary>
    [Serializable]
    [AddTypeMenu("Data/Enemy/HpThreshold")]
    public sealed class HpThresholdTrigger : TriggerSession
    {
        [Tooltip("己方血量低于该值触发（HP 系统落地后生效）")]
        public int HpBelow;

        [Tooltip("是否需要己方处于眩晕状态才触发（Buff 系统落地后生效）")]
        public bool RequiresStunned;

        public override void Bind(EnemyAIRuntime runtime, TriggerBranch owner, bool isGlobal) { }

        public override void Unbind() { }

        public override void Validate()
        {
            if (HpBelow <= 0)
                Debug.LogWarning("[HpThresholdTrigger] HpBelow must be greater than 0");
        }
    }

    /// <summary>己方核心被摧毁达到指定数量时触发（每次绑定累计，触发一次）。</summary>
    [Serializable]
    [AddTypeMenu("Data/Enemy/CoreDestroyed")]
    public sealed class CoreDestroyedTrigger : TriggerSession
    {
        [Tooltip("己方核心被摧毁达到该数量时触发（每次绑定只触发一次）")]
        public int Count = 1;

        private EventBinding<AttackResolvedEvent> _onAttackResolved;
        private EnemyAIRuntime _runtime;
        private TriggerBranch _owner;
        private bool _isGlobal;
        private int _destroyed;
        private bool _fired;

        public override void Bind(EnemyAIRuntime runtime, TriggerBranch owner, bool isGlobal)
        {
            _runtime = runtime;
            _owner = owner;
            _isGlobal = isGlobal;
            _destroyed = 0;
            _fired = false;
            _onAttackResolved = new EventBinding<AttackResolvedEvent>(OnAttackResolved);
            EventBus<AttackResolvedEvent>.Subscribe(_onAttackResolved);
        }

        public override void Unbind()
        {
            EventBus<AttackResolvedEvent>.Unsubscribe(_onAttackResolved);
            _runtime = null;
        }

        public override void Validate()
        {
            if (Count <= 0)
                Debug.LogWarning("[CoreDestroyedTrigger] Count must be greater than 0");
        }

        private void OnAttackResolved(AttackResolvedEvent e)
        {
            if (_fired || _runtime == null || Count <= 0 || !e.HitCore) return;

            // 只有命中节点上存在己方核心才计为己方核心被摧毁（对方核心被打掉不计）
            if (!_runtime.Battlefield.GetNode(e.TargetNodeId).HasSelfCore(_runtime.EnemyId)) return;

            _destroyed++;
            if (_destroyed >= Count)
            {
                _fired = true;
                _runtime.NotifyTriggerHit(_owner, _isGlobal);
            }
        }
    }

    /// <summary>每经过指定数量的敌方回合触发一次（计数在每次绑定后重置）。</summary>
    [Serializable]
    [AddTypeMenu("Data/Enemy/TurnCount")]
    public sealed class TurnCountTrigger : TriggerSession
    {
        [Tooltip("每经过该数量的敌方回合触发一次")]
        public int Every = 3;

        private EventBinding<EnemyTurnPhaseEvent> _onTurnPhase;
        private EnemyAIRuntime _runtime;
        private TriggerBranch _owner;
        private bool _isGlobal;
        private int _turnCount;

        public override void Bind(EnemyAIRuntime runtime, TriggerBranch owner, bool isGlobal)
        {
            _runtime = runtime;
            _owner = owner;
            _isGlobal = isGlobal;
            _turnCount = 0;
            _onTurnPhase = new EventBinding<EnemyTurnPhaseEvent>(OnTurnPhase);
            EventBus<EnemyTurnPhaseEvent>.Subscribe(_onTurnPhase);
        }

        public override void Unbind()
        {
            EventBus<EnemyTurnPhaseEvent>.Unsubscribe(_onTurnPhase);
            _runtime = null;
        }

        public override void Validate()
        {
            if (Every <= 0)
                Debug.LogWarning("[TurnCountTrigger] Every must be greater than 0");
        }

        private void OnTurnPhase(EnemyTurnPhaseEvent e)
        {
            if (_runtime == null || Every <= 0) return;
            if (++_turnCount % Every == 0)
                _runtime.NotifyTriggerHit(_owner, _isGlobal);
        }
    }
}
