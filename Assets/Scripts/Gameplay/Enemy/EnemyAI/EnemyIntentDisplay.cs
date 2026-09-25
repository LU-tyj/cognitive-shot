using System.Text;
using Data.Enemy;
using TMPro;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 敌方意图显示（挂敌人身上）：订阅 EnemyIntentShowEvent 渲染「操作类型 + 目标节点」，
    /// 下次揭示自然替换。美术资源缺失处以文本占位，显示 WHAT（行动输出）、不显示 WHY（推理依据）。
    /// </summary>
    public class EnemyIntentDisplay : MonoBehaviour
    {
        [Tooltip("意图展示文本（占位）：每行一条意图，如「攻击 [12]」「侦察 [3,7,11,13,15]」")]
        [SerializeField] private TMP_Text _intentText;

        [Header("类型颜色（占位）")]
        [SerializeField] private Color _scanColor = new(0.35f, 0.7f, 1f);
        [SerializeField] private Color _damageColor = new(1f, 0.4f, 0.4f);
        [SerializeField] private Color _moveColor = new(0.9f, 0.9f, 0.4f);
        [SerializeField] private Color _specialColor = new(0.8f, 0.5f, 1f);

        private EventBinding<EnemyIntentShowEvent> _onIntentShow;

        private void Awake()
        {
            _onIntentShow = new EventBinding<EnemyIntentShowEvent>(OnIntentShow);
            EventBus<EnemyIntentShowEvent>.Subscribe(_onIntentShow);
        }

        private void OnDestroy()
        {
            EventBus<EnemyIntentShowEvent>.Unsubscribe(_onIntentShow);
        }

        private void OnIntentShow(EnemyIntentShowEvent e)
        {
            if (_intentText == null) return;
            _intentText.text = BuildText(e);
            _intentText.color = e.Intents.Length > 0 ? ColorFor(e.Intents[0].Type) : Color.white;
        }

        private string BuildText(EnemyIntentShowEvent e)
        {
            var builder = new StringBuilder();
            foreach (var intent in e.Intents)
            {
                if (builder.Length > 0) builder.Append('\n');
                string nodes = intent.NodeIds is { Length: > 0 }
                    ? "[" + string.Join(",", intent.NodeIds) + "]"
                    : "—";
                builder.Append(LabelFor(intent.Type)).Append(' ').Append(nodes);
            }
            return builder.Length > 0 ? builder.ToString() : "—";
        }

        private static string LabelFor(IntentType type) => type switch
        {
            IntentType.Scan => "侦察",
            IntentType.Damage => "攻击",
            IntentType.Move => "移动",
            _ => "特殊",
        };

        private Color ColorFor(IntentType type) => type switch
        {
            IntentType.Scan => _scanColor,
            IntentType.Damage => _damageColor,
            IntentType.Move => _moveColor,
            _ => _specialColor,
        };
    }
}
