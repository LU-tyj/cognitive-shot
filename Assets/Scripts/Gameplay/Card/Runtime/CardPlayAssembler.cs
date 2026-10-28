using System;
using System.Collections.Generic;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Card.ActionSteps;
using Gameplay.Card.Cost;
using System.Linq;
using Gameplay.Data;
using Gameplay.Data.Node;
using Gameplay.Target;
using Managers;
using UnityEngine;

namespace Gameplay.Card.Runtime
{
    /// <summary>出牌流程装配：步骤链 + 目标解析 + GA 构建（纯 C#，不入队）。</summary>
    public sealed class CardPlayAssembler
    {
        public IReadOnlyList<IActionStep<TargetResult>> BuildSteps(ActionContext ctx, Transform arrowOrigin, CostSystem costs)
        {
            var card = ctx.PlayedCard;
            var steps = new List<IActionStep<TargetResult>>();
            bool hasCost = ctx.ResolvedCost.DiscardCount > 0;
            if (hasCost)
                steps.Add(new SelectCostStep(costs));

            var effects = card.Effects;
            if (effects.Count == 0) return steps;

            foreach (var effect in effects)
            {
                var step = ResolveEffectTargetStep(card, effect, arrowOrigin, hasCost);
                if (step != null)
                    steps.Add(step);
            }
            return steps;
        }

        public IReadOnlyList<IGameAction> AssembleEffects(CardModel card, ActionContext ctx)
        {
            var result = new List<IGameAction>();
            var effects = card.Effects;
            int targetStepIndex = 0;
            for (int i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                if (effect == null)
                {
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} effect #{i} is null, skipped");
                    continue;
                }

                bool isTargeted = NeedsTargetStep(effect);
                var ids = ResolveEffectTargets(card, effect, ctx, isTargeted ? targetStepIndex : -1);
                if (isTargeted)
                    targetStepIndex++;
                IGameAction ga = effect.Build(ids, new EffectSourceContext(0, card.OwnerPlayerId, card.OwnerPlayerId, i));
                if (ga == null)
                {
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} effect assembly failed (insufficient targets), skipped");
                    continue;
                }

                result.Add(ga);
            }
            return result;
        }

        private static bool NeedsTargetStep(IEffect effect) => effect.TargetSpec != null &&
            effect.TargetSpec.SelectionMode == SelectionMode.Targeted &&
            effect.TargetSpec.TargetType != TargetType.None && effect.TargetSpec.TargetType != TargetType.SelfPlayer &&
            effect.TargetSpec.TargetType != TargetType.OpponentPlayer && effect.TargetSpec.TargetType != TargetType.SelfCarrier;

        public bool ValidateTargets(ActionContext ctx)
        {
            int index = 0;
            foreach (var effect in ctx.PlayedCard.Effects)
            {
                if (effect is not EffectPayload payload || !payload.ValidateConfiguration() || effect is AddModifierPayload) return false;
                var spec = effect.TargetSpec;
                if (spec == null) return false;
                if (spec.TargetType == TargetType.None || spec.TargetType == TargetType.SelfPlayer ||
                    spec.TargetType == TargetType.OpponentPlayer || spec.TargetType == TargetType.SelfCarrier) continue;
                if (spec.TargetCount <= 0) return false;
                if (spec.SelectionMode == SelectionMode.Random || spec.SelectionMode == SelectionMode.All)
                {
                    var source = new CardTargetSource(ctx.PlayedCard.OwnerPlayerId, spec, null);
                    int count = TargetResolver.Resolve(source, Array.Empty<int>()).Count;
                    if (count == 0 || (spec.SelectionMode == SelectionMode.Random &&
                        (count < spec.TargetCount || RandomManager.Instance == null))) return false;
                    // MoveCore needs a selected core and a second derived destination, not raw node ids.
                    if (effect is MoveCorePayload) return false;
                    continue;
                }
                if (!NeedsTargetStep(effect) || index >= ctx.StepResults.Count) return false;
                var result = ctx.StepResults[index++];
                var ids = result.TargetIds;
                if (ids.Count == 0 || ids.Distinct().Count() != ids.Count) return false;
                var valid = TargetResolver.Resolve(result.Source, Array.Empty<int>());
                if (ids.Any(id => !valid.Contains(id))) return false;
                if (result.Source.Expander == null && ids.Count != result.Source.RequiredCount) return false;
                if (TargetResolver.ResolveTargets(result.Source, ids).Count != ids.Count) return false;
                if (effect is MoveCorePayload move && (RandomManager.Instance == null ||
                    !TryGetMoveDestinations(move, ctx.PlayedCard.OwnerPlayerId, ids, out _, out _))) return false;
            }
            return index == ctx.StepResults.Count;
        }

        private IReadOnlyList<int> ResolveEffectTargets(CardModel card, IEffect effect, ActionContext ctx, int targetStepIndex)
        {
            var spec = effect.TargetSpec;
            if (spec.TargetType == TargetType.None)
                return Array.Empty<int>();

            // 载体恒为 playerId：授予己方按卡牌归属解析，授予敌方按 1 − owner（敌方增益代价消费方）
            if (spec.TargetType == TargetType.SelfCarrier || spec.TargetType == TargetType.SelfPlayer)
                return new[] { card.OwnerPlayerId };
            if (spec.TargetType == TargetType.OpponentPlayer)
                return new[] { 1 - card.OwnerPlayerId };

            switch (spec.SelectionMode)
            {
                case SelectionMode.Targeted:
                {
                    if (targetStepIndex < 0 || targetStepIndex >= ctx.StepResults.Count)
                    {
                        Debug.LogWarning($"[CardPlayAssembler] {card.CardName} missing step result, target resolution failed");
                        return Array.Empty<int>();
                    }
                    var selected = ctx.StepResults[targetStepIndex].TargetIds;
                    return effect is MoveCorePayload move
                        ? ResolveMoveCoreTargets(move, card.OwnerPlayerId, selected)
                        : selected;
                }
                case SelectionMode.Random:
                case SelectionMode.All:
                    return RandomTargetResolver.Resolve(
                        spec, new CardTargetSource(card.OwnerPlayerId, spec, null), RngSystem.CardTarget);
                default:
                    Debug.LogWarning($"[CardPlayAssembler] {card.CardName} selection mode {spec.SelectionMode} unsupported, target resolution empty");
                    return Array.Empty<int>();
            }
        }

        private SelectTargetStep ResolveEffectTargetStep(CardModel card, IEffect effect, Transform arrowOrigin, bool hasCost)
        {
            var spec = effect.TargetSpec;
            if (!NeedsTargetStep(effect)) return null;

            ITargetExpander expander = null;
            if (spec.TargetType == TargetType.AnyNode && effect is NodeAreaPayload area)
                expander = new AreaExpander(area.AreaShape);

            return new SelectTargetStep(
                new CardTargetSource(card.OwnerPlayerId, spec, expander), arrowOrigin, hasCost);
        }

        private static bool TryGetMoveDestinations(MoveCorePayload payload, int ownerPlayerId, IReadOnlyList<int> selectedIds,
            out NodeModel fromNode, out List<int> candidates)
        {
            fromNode = null;
            candidates = new List<int>();
            if (selectedIds == null || selectedIds.Count != 1) return false;
            var model = BattleManager.Instance?.BattlefieldModel;
            if (model == null) return false;
            foreach (var node in model.NodeModels)
            {
                if (node.IsDestroyed || !node.Cores.Any(c => c.CoreId == selectedIds[0] && c.OwnerPlayerId == ownerPlayerId)) continue;
                fromNode = node;
                break;
            }
            if (fromNode == null) return false;
            foreach (int id in BoardGeometry.GetArea(fromNode.NodeId, payload.AreaShape))
            {
                if (id == fromNode.NodeId) continue;
                var neighbor = model.GetNode(id);
                if (neighbor != null && !neighbor.IsDestroyed) candidates.Add(id);
            }
            return candidates.Count > 0;
        }
        private static IReadOnlyList<int> ResolveMoveCoreTargets(MoveCorePayload payload, int ownerPlayerId, IReadOnlyList<int> selectedIds)
        {
            if (!TryGetMoveDestinations(payload, ownerPlayerId, selectedIds, out var fromNode, out var candidates)) return Array.Empty<int>();
            int toNodeId = candidates[RandomManager.Instance.GetNextInt(RngSystem.CoreMove, 0, candidates.Count)];
            return new[] { fromNode.NodeId, toNodeId, selectedIds[0] };
        }
    }
}
