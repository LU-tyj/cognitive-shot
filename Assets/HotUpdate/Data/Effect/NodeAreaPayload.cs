using System;
using Gameplay.Target;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>节点域效果共享基类：锚点形状是节点域效果的公共参数（None = 不展开）。</summary>
    [Serializable]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Effect", "Assembly-CSharp", "NodeAreaPayload")]
    public abstract class NodeAreaPayload : EffectPayload
    {
        [SerializeField] private AreaShape _areaShape;
        public AreaShape AreaShape => _areaShape;
    }
}
