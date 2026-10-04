using Gameplay.Battle.Buff;
using UnityEngine;

namespace Data.Buff
{
    /// <summary>Buff 内容实体：名称/描述/图标供载体标记展示，资产引用即 buff 身份（叠加/合并的身份键）。
    /// 同一资产可被多张卡引用——单一事实来源保证展示一致；授予上下文（加给谁）由卡侧 AddBuffPayload 配置。</summary>
    [CreateAssetMenu(menuName = "Data/Buff/Buff", fileName = "BuffData")]
    public class BuffDataSo : ScriptableObject
    {
        public string BuffName;
        public string BuffDescription;
        public Sprite BuffIcon;

        [SerializeReference, SubclassSelector]
        public BuffPayload Payload;   // TriggerBuffPayload（触发）/ StatBuffPayload（触发 + 被动）多态

        public BuffRuntime CreateRuntime(int playerId, int ownerPlayerId)
        {
            var runtime = Payload.CreateRuntime(playerId, ownerPlayerId);
            runtime.Data = this;   // payload 不持有资产引用，数据引用在此回填
            return runtime;
        }
    }
}
