using System;
using System.Collections.Generic;
using System.Text;
using Cysharp.Threading.Tasks;
using Data.Enemy;
using Gameplay.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Utils.EventBus;

namespace Gameplay.Enemy.EnemyAI
{
    /// <summary>
    /// 敌方意图显示（挂敌人身上）：订阅 EnemyIntentShowEvent 渲染「操作类型 + 目标节点」，
    /// 下次揭示自然替换。美术资源缺失处以文本占位，显示 WHAT（行动输出）、不显示 WHY（推理依据）。
    /// 揭示时目标节点短暂变色后消失，鼠标悬浮本组件时重新显示。
    /// </summary>
    public class EnemyIntentDisplay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("意图展示文本（占位）：每行一条意图，如「攻击 [12]」「侦察 [3,7,11,13,15]」")]
        [SerializeField] private TMP_Text _intentText;

        [Tooltip("目标节点变色所作用的战场视图")]
        [SerializeField] private BattleFieldView _battleFieldView;

        [Tooltip("揭示后节点变色持续时长（秒），到点消失；悬浮期间不消失")]
        [SerializeField] private float _showDuration = 1.5f;

        [Header("类型颜色（占位）")]
        [SerializeField] private Color _scanColor = new(0.35f, 0.7f, 1f);
        [SerializeField] private Color _damageColor = new(1f, 0.4f, 0.4f);
        [SerializeField] private Color _moveColor = new(0.9f, 0.9f, 0.4f);
        [SerializeField] private Color _specialColor = new(0.8f, 0.5f, 1f);

        private EventBinding<EnemyIntentShowEvent> _onIntentShow;

        private IntentDisplayData[] _currentIntents = Array.Empty<IntentDisplayData>();
        private readonly HashSet<int> _tintedNodeIds = new();
        private bool _hovered;

        private void Awake()
        {
            _onIntentShow = new EventBinding<EnemyIntentShowEvent>(OnIntentShow);
            EventBus<EnemyIntentShowEvent>.Subscribe(_onIntentShow);
        }

        private void OnDestroy()
        {
            EventBus<EnemyIntentShowEvent>.Unsubscribe(_onIntentShow);
            ClearNodeTints();
        }

        private void OnIntentShow(EnemyIntentShowEvent e)
        {
            _currentIntents = e.Intents;

            if (_intentText != null)
            {
                _intentText.text = BuildText(e);
                _intentText.color = e.Intents.Length > 0 ? ColorFor(e.Intents[0].Type) : Color.white;
            }

            ClearNodeTints();
            ApplyNodeTints();
            HideTintsAfterDelayAsync().Forget();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            ApplyNodeTints();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            ClearNodeTints();
        }

        private async UniTaskVoid HideTintsAfterDelayAsync()
        {
            try
            {
                await UniTask.Delay(
                    Mathf.RoundToInt(_showDuration * 1000f),
                    cancellationToken: this.GetCancellationTokenOnDestroy());
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (_hovered) return;
            ClearNodeTints();
        }

        private void ApplyNodeTints()
        {
            if (_battleFieldView == null) return;

            foreach (var intent in _currentIntents)
            {
                if (intent.NodeIds == null) continue;
                foreach (var nodeId in intent.NodeIds)
                {
                    _battleFieldView.SetIntentTint(nodeId, ColorFor(intent.Type));
                    _tintedNodeIds.Add(nodeId);
                }
            }
        }

        private void ClearNodeTints()
        {
            if (_battleFieldView == null)
            {
                _tintedNodeIds.Clear();
                return;
            }

            foreach (var nodeId in _tintedNodeIds)
                _battleFieldView.SetIntentTint(nodeId, null);
            _tintedNodeIds.Clear();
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
            IntentType.Scan => "Scan",
            IntentType.Damage => "Attack",
            IntentType.Move => "Move",
            _ => "Special",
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
