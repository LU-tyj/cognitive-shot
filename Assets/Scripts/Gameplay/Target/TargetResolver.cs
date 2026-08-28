using System.Collections.Generic;
using Gameplay.BattleField;
using Gameplay.BattleField.Node;
using Gameplay.Card;
using Managers;

namespace Gameplay.Target
{
    /// <summary>合法性解析与区域展开（同步纯 C#，内部读领域状态）。</summary>
    public static class TargetResolver
    {
        public static HashSet<int> Resolve(ITargetSource source, IReadOnlyCollection<int> selectedIds)
        {
            var selected = new HashSet<int>(selectedIds);
            var valid = new HashSet<int>();
            foreach (var id in EnumerateUniverse(source))
            {
                // 已选项恒保留（支持再点取消）；filter 链只在未选候选上跑
                if (selected.Contains(id))
                {
                    valid.Add(id);
                    continue;
                }
                if (!PassesFilters(source, id, selectedIds)) continue;
                valid.Add(id);
            }
            return valid;
        }

        /// <summary>区域展开：None → 锚点自身；Grid2x2 → 2×2 收缩区域。任一节点不在 validIds 中返回 null。</summary>
        public static List<int> ExpandSelection(ITargetSource source, int anchorId, HashSet<int> validIds)
        {
            var expanded = BoardGeometry.GetArea(anchorId, source.AreaShape);
            var result = new List<int>(expanded.Length);
            foreach (var id in expanded)
            {
                if (!validIds.Contains(id)) return null;
                result.Add(id);
            }
            return result;
        }

        public static List<ITarget> ResolveTargets(ITargetSource source, IReadOnlyList<int> ids)
        {
            var targets = new List<ITarget>(ids.Count);
            foreach (var id in ids)
            {
                var target = FindTarget(source.TargetType, id);
                if (target != null)
                    targets.Add(target);
            }
            return targets;
        }

        private static IEnumerable<int> EnumerateUniverse(ITargetSource source)
        {
            switch (source.TargetType)
            {
                case TargetType.AnyNode:
                    foreach (var node in BattleFieldNodes())
                        if (!node.IsDestroyed)
                            yield return node.NodeId;
                    yield break;
                case TargetType.SelfCore:
                    foreach (var (node, core) in Cores())
                        if (core.IsReal && core.OwnerPlayerId == BattleManager.Instance.LocalPlayerId && !node.IsDestroyed)
                            yield return core.CoreId;
                    yield break;
                case TargetType.AnyCore:
                    foreach (var (node, core) in Cores())
                        if (!node.IsDestroyed)
                            yield return core.CoreId;
                    yield break;
                case TargetType.CardInHand:
                    if (CardManager.Instance != null)
                        foreach (var card in CardManager.Instance.HandModels)
                            yield return card.CardId;
                    yield break;
            }
        }

        private static bool PassesFilters(ITargetSource source, int candidateId, IReadOnlyCollection<int> selectedIds)
        {
            foreach (var filter in source.Filters)
                if (!filter.IsValid(candidateId, selectedIds))
                    return false;
            return true;
        }

        private static ITarget FindTarget(TargetType type, int id)
        {
            switch (type)
            {
                case TargetType.AnyNode:
                    return BattleManager.Instance?.BattlefieldModel?.GetNode(id);
                case TargetType.SelfCore:
                case TargetType.AnyCore:
                    foreach (var (_, core) in Cores())
                        if (core.CoreId == id)
                            return core;
                    return null;
                case TargetType.CardInHand:
                    if (CardManager.Instance == null) return null;
                    foreach (var card in CardManager.Instance.HandModels)
                        if (card.CardId == id)
                            return card;
                    return null;
                default:
                    return null;
            }
        }

        private static IEnumerable<NodeModel> BattleFieldNodes()
        {
            var model = BattleManager.Instance?.BattlefieldModel;
            if (model == null) yield break;
            foreach (var node in model.NodeModels)
                yield return node;
        }

        private static IEnumerable<(NodeModel node, CoreInfo core)> Cores()
        {
            foreach (var node in BattleFieldNodes())
                foreach (var core in node.Cores)
                    yield return (node, core);
        }
    }
}
