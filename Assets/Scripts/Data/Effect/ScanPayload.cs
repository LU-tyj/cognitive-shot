using System;
using System.Collections.Generic;
using Gameplay.Battle.ActionQueue;
using Gameplay.Battle.ActionQueue.Actions;
using Gameplay.Data;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>扫描节点集：叠层 + 核心总数。</summary>
    [Serializable]
    [AddTypeMenu("Data/Effect/Scan")]
    public sealed class ScanPayload : NodeAreaPayload
    {
        [SerializeField] private OverlayType _overlayType;
        public OverlayType OverlayType => _overlayType;

        public override IGameAction Build(IReadOnlyList<int> selectedIds, EffectSourceContext sourceContext)
            => new ScanNodeAction(ToArray(selectedIds), _overlayType);
    }
}
