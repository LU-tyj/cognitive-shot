using System;
using Cysharp.Threading.Tasks;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using Gameplay.Card.Zones;
using Gameplay.Target;
using Managers;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Card.Runtime
{
    /// <summary>Coordinates selection and one synchronous domain submission. Animation is presentation only.</summary>
    public class CardPlayer : SceneSingleton<CardPlayer>
    {
        [SerializeField] private HandView _handView;
        private readonly CardPlayAssembler _assembler = new();
        private ActionContext _active;
        private CostSystem _activeCosts;
        private EventBinding<CardModifiersChangedEvent> _onModifiersChanged;
        private EventBinding<BuffChangedEvent> _onBuffChanged;
        private EventBinding<PlayerHpChangedEvent> _onHpChanged;
        private EventBinding<CardZoneChangedEvent> _onZoneChanged;
        private bool _submitting;
        private int _generation;
        public bool IsBusy => _active != null || _submitting;

        private void OnEnable()
        {
            _onModifiersChanged = new EventBinding<CardModifiersChangedEvent>(_ => CancelIfInvalid());
            _onBuffChanged = new EventBinding<BuffChangedEvent>(_ => CancelIfInvalid());
            _onHpChanged = new EventBinding<PlayerHpChangedEvent>(_ => CancelIfInvalid());
            _onZoneChanged = new EventBinding<CardZoneChangedEvent>(_ => CancelIfInvalid());
            EventBus<CardModifiersChangedEvent>.Subscribe(_onModifiersChanged);
            EventBus<BuffChangedEvent>.Subscribe(_onBuffChanged);
            EventBus<PlayerHpChangedEvent>.Subscribe(_onHpChanged);
            EventBus<CardZoneChangedEvent>.Subscribe(_onZoneChanged);
        }
        private void OnDisable()
        {
            EventBus<CardModifiersChangedEvent>.Unsubscribe(_onModifiersChanged);
            EventBus<BuffChangedEvent>.Unsubscribe(_onBuffChanged);
            EventBus<PlayerHpChangedEvent>.Unsubscribe(_onHpChanged);
            EventBus<CardZoneChangedEvent>.Unsubscribe(_onZoneChanged);
            CancelPendingPlay();
        }
        private void CancelIfInvalid()
        {
            if (_active == null || _active.IsCommitted || _activeCosts == null) return;
            if (CardManager.Instance?.CanApplyPlayedCard(_active.PlayedCard) != true ||
                !_activeCosts.IsCostCurrent(_active) || !_activeCosts.CanPlay(_active)) CancelPendingPlay();
        }

        private void Start()
        { if (_handView == null) _handView = FindFirstObjectByType<HandView>(); }
        protected override void OnDestroy()
        { CancelPendingPlay(); base.OnDestroy(); }
        public void CancelPendingPlay()
        {
            _generation++;
            if (_active != null && !_active.IsCommitted) TargetSelector.Instance?.Cancel();
        }
        public void OnPlayRequested(int cardId)
        {
            var cards = CardManager.Instance;
            var run = RunManager.Instance;
            var battle = BattleManager.Instance;
            if (cards == null) return;
            CardModel card = null;
            foreach (var model in cards.HandModels) if (model.CardId == cardId) { card = model; break; }
            if (card == null || _handView == null || !_handView.TryGetCardView(cardId, out var view)) return;
            if (run == null || battle == null || IsBusy || battle.ActionQueue.IsRunning ||
                !battle.CanPlayerAct || run.IsRunOver || card.OwnerPlayerId != battle.LocalPlayerId)
            { view.NotifyCancelled(); return; }
            var costs = new CostSystem(cards, run, run.CardResolver);
            var context = new ActionContext { PlayedCard = card, Player = this };
            try { context.InitializeCost(run.CardResolver); }
            catch (Exception exception) { Debug.LogException(exception); view.NotifyCancelled(); return; }
            if (!costs.CanPlay(context)) { view.NotifyCancelled(); return; }
            _active = context;
            _activeCosts = costs;
            PlayCardAsync(context, view, costs, battle, run, _generation).Forget();
        }
        private async UniTaskVoid PlayCardAsync(ActionContext ctx, CardViewController view, CostSystem costs,
            BattleManager battle, RunManager run, int generation)
        {
            try
            {
                EventBus<CardPlayStateChangedEvent>.Publish(new CardPlayStateChangedEvent());
                var steps = _assembler.BuildSteps(ctx, view.transform, costs);
                foreach (var step in steps)
                {
                    EnsureActive();
                    try
                    {
                        step.OnEnter(ctx);
                        var result = await step.ExecuteAsync();
                        EnsureActive();
                        if (step is SelectCostStep) ctx.Payment.Reserve(result.TargetIds);
                        else ctx.StepResults.Add(result);
                    }
                    finally { step.OnExit(); }
                }
                EnsureActive();
                if (!TryCommitPlay(ctx, view, costs, battle, run)) throw new OperationCanceledException("Play conditions changed, please select again");
            }
            catch (OperationCanceledException)
            { if (!ctx.IsCommitted) { ctx.Payment.Cancel(); if (view != null && view.Model == ctx.PlayedCard) view.NotifyCancelled(); } }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (!ctx.IsCommitted) { ctx.Payment.Cancel(); if (view != null && view.Model == ctx.PlayedCard) view.NotifyCancelled(); }
            }
            finally
            {
                if (_active == ctx) { _active = null; _activeCosts = null; }
                _submitting = false;
                EventBus<CardPlayStateChangedEvent>.Publish(new CardPlayStateChangedEvent());
            }
            void EnsureActive()
            {
                if (generation != _generation || battle == null || run == null || BattleManager.Instance != battle ||
                    RunManager.Instance != run || !battle.CanPlayerAct || run.IsRunOver)
                    throw new OperationCanceledException();
            }
        }
        private bool TryCommitPlay(ActionContext ctx, CardViewController view, CostSystem costs, BattleManager battle, RunManager run)
        {
            var cards = CardManager.Instance;
            if (_submitting || ctx.IsCommitted || !battle.CanPlayerAct || battle.ActionQueue.IsRunning ||
                run.IsRunOver || !cards.CanApplyPlayedCard(ctx.PlayedCard) || !_assembler.ValidateTargets(ctx) ||
                !costs.TryPreparePayment(ctx, out var prepared)) return false;

            _submitting = true;
            var queue = battle.ActionQueue;
            bool retained = false;
            queue.BeginSubmission();
            try
            {
                // Synchronous, no callbacks/await/random draws between these mutations.
                costs.ApplyPayment(prepared);
                cards.ApplyPlayedCard(ctx.PlayedCard);
                ctx.IsCommitted = true;
                var played = new CardPlayedEvent
                {
                    CardId = ctx.PlayedCard.CardId, PlayerId = ctx.PlayedCard.OwnerPlayerId,
                    CardType = ctx.PlayedCard.Type, UsedModifierSourceIds = ctx.UsedModifierSourceIds,
                    ProcessedBy = run.BuffManager
                };
                var publishBuffEffects = run.BuffManager.ConsumeUsedSources(played);
                _handView.RetainForUse(view);
                retained = true;
                // State is complete. Collect reactions in production order; do not start queue yet.
                costs.PublishPayment(prepared);
                cards.PublishPlayedCard(ctx.PlayedCard);
                publishBuffEffects();
                EventBus<CardPlayedEvent>.Publish(played);
                foreach (var action in _assembler.AssembleEffects(ctx.PlayedCard, ctx)) queue.Enqueue(action);
                view.PlayUseAnimation(() => { if (_handView != null) _handView.ReleaseAfterUse(view); });
                retained = false; // callback owns recycling now
                return true;
            }
            finally
            {
                try { if (retained && _handView != null) _handView.ReleaseAfterUse(view); }
                finally { _submitting = false; queue.EndSubmission(); }
            }
        }
    }
}
