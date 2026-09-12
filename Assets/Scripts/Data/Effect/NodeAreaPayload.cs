using Gameplay.Target;
using UnityEngine;

namespace Data.Effect
{
    /// <summary>节点域负载共享基类：锚点形状是节点域效果的公共参数（None = 不展开）。</summary>
    public abstract class NodeAreaPayload : EffectPayloadSo
    {
        [SerializeField] private AreaShape _areaShape;
        public AreaShape AreaShape => _areaShape;
    }
}
