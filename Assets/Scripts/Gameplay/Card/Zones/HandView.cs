using System.Collections.Generic;
using Gameplay.Card.Cost;
using Gameplay.Target;
using Managers;
using UnityEngine;
using UnityEngine.Splines;
using Utils.EventBus;

namespace Gameplay.Card.Zones
{
    /// <summary>
    /// 手牌视图：订阅 CardZoneChangedEvent（From/To 含 Hand）→ 拉 CardManager 手牌快照 →
    /// 按 CardId 全量 diff → 池化增删 → Spline 重排。模型列表顺序 = 手牌显示顺序。
    /// 可打出轴叠加回合门控：PlayerTurnStarted/Ended 翻转 _isPlayerTurn，非玩家回合全手牌不可打（仅 Hover）。
    /// </summary>
    public class HandView : MonoBehaviour
    {
        [SerializeField] private SplineContainer splineContainer;
        [SerializeField] private Canvas canvas;
        [SerializeField] private CardViewController cardPrefab;
        [SerializeField] private Transform cardParent;
        [SerializeField] private int initialCapacity = 10;
        [SerializeField] private float cardSpacing     = 0.1f;
        [SerializeField] private float cardMoveDuration = 0.2f;  // 改名：duration 不是 speed
        [SerializeField] private float designUnitsPerScreenHeight = 10f; // 设计空间屏高（旧正交相机 orthoSize=5 时屏高=10 单位）
        [SerializeField] private Vector2 handAnchor = Vector2.zero;      // 手牌锚点偏移（Canvas 单位，相对屏幕中心）

        private readonly List<CardViewController> cards = new();
        private EventBinding<CardZoneChangedEvent> onZoneChanged;
        private EventBinding<PlayerTurnStartedEvent> onTurnStarted;
        private EventBinding<PlayerTurnEndedEvent> onTurnEnded;
        private bool _isPlayerTurn;

        private CardViewPool pool;

        public int CardCount => cards.Count;

        #region Unity Lifecycle
        private void Awake()
        {
            onZoneChanged = new EventBinding<CardZoneChangedEvent>(OnZoneChanged);
            onTurnStarted = new EventBinding<PlayerTurnStartedEvent>(OnTurnStarted);
            onTurnEnded = new EventBinding<PlayerTurnEndedEvent>(OnTurnEnded);

            // 兜底查找：优先父级 Canvas，其次场景中任意 Canvas
            if (canvas == null)
                canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
                canvas = FindFirstObjectByType<Canvas>();

            if (cardPrefab == null)
            {
                Debug.LogError("[HandView] Card Prefab 未配置：事件化同步无法创建卡牌视图", this);
                return;
            }

            Transform parent = cardParent != null ? cardParent : transform;
            pool = new CardViewPool(cardPrefab, initialCapacity, parent);
        }

        private void Start()
        {
            // 兜底：战斗场景重载时手牌可能已有牌（事件已错过），主动拉取一次快照
            SyncHand();
        }

        private void OnEnable()
        {
            EventBus<CardZoneChangedEvent>.Subscribe(onZoneChanged);
            EventBus<PlayerTurnStartedEvent>.Subscribe(onTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Subscribe(onTurnEnded);
        }

        private void OnDisable()
        {
            EventBus<CardZoneChangedEvent>.Unsubscribe(onZoneChanged);
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(onTurnStarted);
            EventBus<PlayerTurnEndedEvent>.Unsubscribe(onTurnEnded);
        }
        #endregion

        private void OnZoneChanged(CardZoneChangedEvent e)
        {
            if (e.FromZone != CardZone.Hand && e.ToZone != CardZone.Hand) return;
            SyncHand();
        }

        private void OnTurnStarted(PlayerTurnStartedEvent _)
        {
            _isPlayerTurn = true;
            RefreshPlayable();
        }

        private void OnTurnEnded(PlayerTurnEndedEvent _)
        {
            _isPlayerTurn = false;
            RefreshPlayable();
        }

        private void SyncHand()
        {
            var manager = CardManager.Instance;
            if (manager == null || pool == null) return;

            // 1. 移除视图中已不在手牌快照的卡
            var modelIds = new HashSet<int>();
            foreach (var model in manager.HandModels)
                modelIds.Add(model.CardId);

            for (int i = cards.Count - 1; i >= 0; i--)
            {
                if (modelIds.Contains(cards[i].CardId)) continue;
                pool.Release(cards[i]);
                cards.RemoveAt(i);
            }

            // 2. 按快照顺序重建显示顺序，缺失的从池中取
            var existing = new Dictionary<int, CardViewController>();
            foreach (var card in cards)
                existing[card.CardId] = card;

            cards.Clear();
            foreach (var model in manager.HandModels)
            {
                CardViewController view;
                if (existing.TryGetValue(model.CardId, out view))
                {
                    cards.Add(view);
                }
                else
                {
                    view = pool.Get(model);
                    if (view != null)
                        cards.Add(view);
                }
            }

            UpdateCardPositions();
            RefreshPlayable();
        }

        // ── 可打出预显示 ─────────────────────────────────────────

        /// <summary>按当前手牌快照重算全手牌可打性（自动时机 + Tester 手动触发共用入口）。
        /// 回合门控：非玩家回合一律不可打（IsPlayable=false，仅可 Hover）；费用判定只在玩家回合内生效。</summary>
        public void RefreshPlayable()
        {
            var manager = CardManager.Instance;
            if (manager == null) return;
            foreach (var card in cards)
                card.SetPlayable(_isPlayerTurn &&
                    CostSystem.CanPlay(card.Model.Cost, manager.HandModels, 0, card.CardId));
        }

        // ── 选择会话分发（唯一经 HandTargetingAdapter 调用） ─────────────────────

        /// <summary>会话开始：全手牌关 Playable 轴；Cost 会话按 ValidIds 分发，Effect 会话非发起卡全暗化。发起卡（IsPlayed）豁免。</summary>
        public void EnterTargetMode(TargetingSessionContext context)
        {
            foreach (var card in cards)
                card.SetPlayable(false);

            foreach (var card in cards)
            {
                if (card.IsPlayed) continue;
                bool valid = context.Reason == TargetingReason.Cost && context.ValidIds.Contains(card.CardId);
                card.SetTargetingContext(context);
                card.SetInteractState(valid ? InteractState.Highlighted : InteractState.Dimmed);
            }
        }

        public void ExitTargetMode()
        {
            foreach (var card in cards)
            {
                card.SetInteractState(InteractState.Normal);
                card.SetTargetingContext(null);
            }
            RefreshPlayable();
        }

        /// <summary>重解析后对交互态变化的卡重设（Cost 会话动态候选集）。</summary>
        public void OnValidSetChanged(TargetingSessionContext context)
        {
            foreach (var card in cards)
            {
                if (card.IsPlayed) continue;
                var state = context.ValidIds.Contains(card.CardId)
                    ? InteractState.Highlighted : InteractState.Dimmed;
                if (card.InteractState != state)
                    card.SetInteractState(state);
            }
        }

        public bool TryGetCardView(int cardId, out CardViewController view)
        {
            foreach (var card in cards)
                if (card.CardId == cardId)
                {
                    view = card;
                    return true;
                }
            view = null;
            return false;
        }

        // ── 内部重排 ─────────────────────────────────────────

        private void UpdateCardPositions()
        {
            if (cards.Count == 0) return;
            if (splineContainer == null || canvas == null) return;

            float firstCardPos = 0.5f - ((cards.Count - 1) * cardSpacing) / 2f;
            Spline spline = splineContainer.Spline;
            RectTransform canvasRect = canvas.GetComponent<RectTransform>();

            // 坐标变换：Spline 设计空间 → Canvas 空间。
            // 样条结点存于设计空间（旧世界单位，屏高 = designUnitsPerScreenHeight 单位），
            // 直接当 Canvas 坐标用会落到屏幕角落（Overlay 下世界坐标≈屏幕像素）。
            // 变换规则：
            //   1. 设计原点 → 画布中心 + handAnchor
            //   2. 设计单位 × (画布高 / designUnitsPerScreenHeight) → Canvas 单位
            // CanvasScaler 缩放屏幕时参考单位不变，因此与分辨率解耦；
            // 样条容器在场景中的位置不参与映射，手牌位置由 handAnchor 调整。
            float canvasScale = canvasRect.rect.height / designUnitsPerScreenHeight;
            Vector2 canvasCenter = canvasRect.rect.center;

            for (int i = 0; i < cards.Count; i++)
            {
                float t = firstCardPos + i * cardSpacing;

                Vector3 designPos = spline.EvaluatePosition(t);

                Vector3 forward  = spline.EvaluateTangent(t);
                Vector3 up       = spline.EvaluateUpVector(t);
                Quaternion rotation = Quaternion.LookRotation(
                    -up, Vector3.Cross(-up, forward).normalized
                );

                Vector2 localPos = canvasCenter + handAnchor + (Vector2)designPos * canvasScale;

                cards[i].SetOrderInLayer(i);
                cards[i].MoveToHandPosition(localPos, rotation.eulerAngles.z, cardMoveDuration);
            }
        }
    }
}
