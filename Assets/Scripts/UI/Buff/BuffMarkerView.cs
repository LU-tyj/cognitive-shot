using System.Text;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utils.EventBus;

namespace UI.Buff
{
    /// <summary>载体 buff 标记（挂 UI，玩家侧 / 敌方侧各一）：订阅 BuffChangedEvent，
    /// 以文本列出本侧容器的 buff 名称/描述、图标显示首个 buff（占位实现，美术资源缺失处以文本占位）。</summary>
    public class BuffMarkerView : MonoBehaviour
    {
        [Tooltip("本标记展示的载体（playerId：己方 = LocalPlayerId，敌方 = 1 − LocalPlayerId）")]
        [SerializeField] private int _playerId;

        [Tooltip("buff 展示文本（占位）：每行「名称：描述」，空时为 —")]
        [SerializeField] private TMP_Text _text;

        [Tooltip("首个 buff 的图标（可选占位）")]
        [SerializeField] private Image _icon;

        private EventBinding<BuffChangedEvent> _onBuffChanged;

        private void Awake()
        {
            _onBuffChanged = new EventBinding<BuffChangedEvent>(OnBuffChanged);
            EventBus<BuffChangedEvent>.Subscribe(_onBuffChanged);
        }

        private void OnDestroy()
        {
            EventBus<BuffChangedEvent>.Unsubscribe(_onBuffChanged);
        }

        private void OnBuffChanged(BuffChangedEvent e)
        {
            if (e.PlayerId != _playerId) return;
            Refresh();
        }

        private void Refresh()
        {
            var buffs = BattleManager.Instance?.BuffManager?.GetBuffs(_playerId);

            if (_text != null)
            {
                if (buffs == null || buffs.Count == 0)
                {
                    _text.text = "—";
                }
                else
                {
                    var builder = new StringBuilder();
                    foreach (var buff in buffs)
                    {
                        if (builder.Length > 0) builder.Append('\n');
                        builder.Append(buff.Data.BuffName).Append(": ").Append(buff.Data.BuffDescription);
                        if (buff.TickResponder != null && buff.TickResponder.Remaining > 0)
                            builder.Append(" ×").Append(buff.TickResponder.Remaining);
                    }
                    _text.text = builder.ToString();
                }
            }

            if (_icon != null)
                _icon.sprite = buffs != null && buffs.Count > 0 ? buffs[0].Data.BuffIcon : null;
        }
    }
}
