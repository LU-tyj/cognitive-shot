using System;
using System.Collections.Generic;
using UnityEngine.ResourceManagement.AsyncOperations;
using Data.Card;
using Data.Effect;
using Gameplay.Battle.ActionQueue;
using Gameplay.Card;
using Gameplay.Card.Zones;
using UnityEngine;
using Utils.EventBus;

namespace Managers
{
    /// <summary>
    /// Run 级卡牌区域管理。预放置于 Run 持久场景（Run 期间不卸载），跨场景经 Instance 访问。
    /// 事件均为事后通知（终态事实）；区域不变量（手牌上限、溢出）在本类同步强制执行。
    /// </summary>
    public class CardManager : SceneSingleton<CardManager>
    {
        [SerializeField] private CardManagerConfig _config;

        private EventBinding<CoresDeployedEvent> _onCoresDeployed;
        private EventBinding<PlayerTurnStartedEvent> _onPlayerTurnStarted;

        private readonly List<CardModel> _hand = new();
        private readonly List<CardModel> _discard = new();
        private readonly List<CardModel> _played = new();
        private readonly HashSet<int> _transientCardIds = new();

        private DeckManager _deck;
        private int _nextCardId = 100;
        private int _drawFailedCount;
        private AsyncOperationHandle<IList<CardDataSo>> _databaseLoad;
        public bool IsReady { get; private set; }
        public bool IsInitializationComplete { get; private set; }

        #region 查询

        public IReadOnlyList<CardModel> HandModels => _hand;
        public IReadOnlyList<CardModel> DiscardModels => _discard;
        public IReadOnlyList<CardModel> PlayedModels => _played;

        public int DeckCount => _deck?.Count ?? 0;
        public int HandCount => _hand.Count;
        public int DiscardCount => _discard.Count;
        public int PlayedCount => _played.Count;
        public int MaxHandSize => _config != null ? _config.MaxHandSize : 0;

        /// <summary>玩家 Run 拥有的全部非瞬态卡牌：牌库（堆底→堆顶）+ 手牌 + 弃牌区 + 已打出区。</summary>
        public List<CardModel> GetAllOwnedCards()
        {
            var result = new List<CardModel>();
            if (_deck == null) return result;

            AppendNonTransient(result, _deck.Cards);
            AppendNonTransient(result, _hand);
            AppendNonTransient(result, _discard);
            AppendNonTransient(result, _played);
            return result;
        }

        #endregion

        #region Unity 生命周期

        protected override void Awake()
        {
            base.Awake();

            _onCoresDeployed = new EventBinding<CoresDeployedEvent>(OnCoresDeployed);
            _onPlayerTurnStarted = new EventBinding<PlayerTurnStartedEvent>(OnPlayerTurnStarted);

            if (_config == null)
            {
                IsInitializationComplete = true;
                Debug.LogError("[CardManager] CardManagerConfig not configured; all card operations will be rejected", this);
                return;
            }

            _deck = new DeckManager();

            if (RandomManager.Instance == null)
            {
                Debug.LogError("[CardManager] RandomManager not found in scene; shuffle and other random operations unavailable", this);
            }
            else if (_config.RngSeed != 0 && !RandomManager.Instance.HasSeed)
            {
                // 调试种子：Config 非 0 且 Run 尚未设种子时注入；0 = 不设种子，RandomManager 降级纯随机
                RandomManager.Instance.SetSeed(_config.RngSeed.ToString());
            }

            _databaseLoad = CardDataBase.LoadAsync();
            if (_databaseLoad.IsDone) OnDatabaseLoaded(_databaseLoad);
            else _databaseLoad.Completed += OnDatabaseLoaded;
        }

        private void OnDatabaseLoaded(AsyncOperationHandle<IList<CardDataSo>> operation)
        {
            try
            {
                if (!CardDataBase.IsReady)
                    throw new InvalidOperationException("CardDataBase failed to initialize.", CardDataBase.Error);
                // Resolve all templates before mutating the deck, so a bad config never creates a partial deck.
                var templates = new List<(CardDataSo Card, int Count)>();
                foreach (var entry in _config.InitialDeck)
                {
                    if (entry.Card == null || entry.Count <= 0) continue;
                    templates.Add((CardDataBase.Get(entry.Card.CardId), entry.Count));
                }
                foreach (var entry in templates)
                    for (int i = 0; i < entry.Count; i++)
                    {
                        var card = CreateCard(entry.Card);
                        card.CurrentZone = CardZone.Deck;
                        _deck.AddToBottom(card);
                    }
                IsReady = true;
                EventBus<CoresDeployedEvent>.Subscribe(_onCoresDeployed);
                EventBus<PlayerTurnStartedEvent>.Subscribe(_onPlayerTurnStarted);
                Debug.Log($"[CardManager] Initial deck loaded: {_deck.Count} cards");
            }
            catch (Exception exception) { Debug.LogError($"[CardManager] {exception.Message}", this); }
            finally { IsInitializationComplete = true; }
        }

        protected override void OnDestroy()
        {
            if (_databaseLoad.IsValid()) _databaseLoad.Completed -= OnDatabaseLoaded;
            EventBus<CoresDeployedEvent>.Unsubscribe(_onCoresDeployed);
            EventBus<PlayerTurnStartedEvent>.Unsubscribe(_onPlayerTurnStarted);
            base.OnDestroy();
        }

        #endregion

        #region 事件响应

        private void OnCoresDeployed(CoresDeployedEvent _)
        {
            InitBattle();
        }

        private void OnPlayerTurnStarted(PlayerTurnStartedEvent _)
        {
            DrawCard();
            GainBullet();
        }

        #endregion

        #region 公开操作

        /// <summary>
        /// 战斗开始清场：Hand/Discard/Played 非瞬态卡回洗进牌库（牌库内已有的保留——牌库内容跨战斗持久），
        /// 瞬态卡直接移除；洗牌后抽初始手牌。
        /// </summary>
        public void InitBattle()
        {
            if (!EnsureReady()) return;

            var returning = new List<CardModel>();
            var removed = new List<CardModel>();
            CollectCards(_hand, returning, removed);
            CollectCards(_discard, returning, removed);
            CollectCards(_played, returning, removed);

            _hand.Clear();
            _discard.Clear();
            _played.Clear();
            _transientCardIds.Clear();
            _drawFailedCount = 0;

            // 瞬态卡（子弹）移除：发 → None 事件驱动视图清理；不发 CardDiscardedEvent，不计余烬
            foreach (var card in removed)
            {
                CardZone from = card.CurrentZone;
                card.CurrentZone = CardZone.None;
                PublishZoneChanged(card.CardId, from, CardZone.None);
            }

            foreach (var card in returning)
            {
                CardZone from = card.CurrentZone;
                card.CurrentZone = CardZone.Deck;
                _deck.AddToBottom(card);
                PublishZoneChanged(card.CardId, from, CardZone.Deck);
            }

            // Initial deck is created before the battlefield's local player id is known.
            foreach (var card in _deck.Cards)
                card.OwnerPlayerId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : card.OwnerPlayerId;
            _deck.Shuffle(max => RandomManager.Instance.GetNextInt(RngSystem.CardShuffle, 0, max));

            for (int i = 0; i < _config.InitialHandSize; i++)
                DrawCard();
        }

        /// <summary>
        /// 抽牌：牌库空则发布 DrawFailedEvent（不转移）；手牌满溢出进弃牌堆。
        /// </summary>
        public bool DrawCard()
        {
            if (!EnsureReady()) return false;

            var card = _deck.DrawTop();
            if (card == null)
            {
                _drawFailedCount++;
                EventBus<DrawFailedEvent>.Publish(new DrawFailedEvent { FailedCount = _drawFailedCount });
                Debug.Log($"[CardManager] Deck empty, draw failed (attempt {_drawFailedCount})");
                return false;
            }

            AddToHand(card, CardZone.Deck);
            return true;
        }

        /// <summary>
        /// 获得卡牌：模板 → 实例 ×count → 入手牌（手牌满溢出走 AddToHand 统一路由）。
        /// </summary>
        public void GainCard(CardDataSo template, int count)
        {
            if (!EnsureReady()) return;
            if (template == null)
            {
                Debug.LogError("[CardManager] GainCard received a null template", this);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                var card = CreateCard(template);
                AddToHand(card, CardZone.None);
            }
        }

        /// <summary>
        /// 获得子弹（回合开始入口）：复用 GainCard。Config 未配置 BulletCard 时报错拒绝。
        /// </summary>
        public void GainBullet()
        {
            if (!EnsureReady()) return;

            if (_config.BulletCard == null)
            {
                Debug.LogError("[CardManager] Config has no BulletCard, cannot gain bullet", this);
                return;
            }

            GainCard(_config.BulletCard, 1);
        }

        /// <summary>Config 的子弹模板（连锁奖励 / 测试面板查询用）。</summary>
        public CardDataSo BulletCard => _config != null ? _config.BulletCard : null;

        /// <summary>
        /// 打出：卡在 Deck/Hand/Discard 之一 → Played；已在 Played 或不存在则拒绝。
        /// </summary>
        public bool PlayCard(int cardId)
        {
            if (!EnsureReady()) return false;

            CardModel card = null;
            CardZone from = CardZone.None;

            if (TryRemoveFrom(_hand, cardId, out card)) from = CardZone.Hand;
            else if (TryRemoveFrom(_discard, cardId, out card)) from = CardZone.Discard;
            else if (_deck != null)
            {
                card = _deck.Remove(cardId);
                if (card != null) from = CardZone.Deck;
            }

            if (card == null) return false;

            _played.Add(card);
            card.CurrentZone = CardZone.Played;
            PublishZoneChanged(card.CardId, from, CardZone.Played);
            return true;
        }

        /// <summary>
        /// 消耗：原子校验（全部在手牌、无重复 id），任一不合法整体拒绝，不部分执行。
        /// </summary>
        public bool ConsumeCards(IReadOnlyList<int> cardIds)
        {
            if (!EnsureReady()) return false;
            if (cardIds == null || cardIds.Count == 0) return false;

            var toConsume = new List<CardModel>(cardIds.Count);
            var seen = new HashSet<int>();
            foreach (var id in cardIds)
            {
                if (!seen.Add(id)) return false;
                var card = FindInHand(id);
                if (card == null) return false;
                toConsume.Add(card);
            }

            // Complete all zone mutations before any discard reaction can execute.
            ApplyConsumedCards(toConsume);
            var queue = BattleManager.Instance?.ActionQueue;
            queue?.BeginSubmission();
            try { PublishConsumedCards(toConsume); }
            finally { queue?.EndSubmission(); }

            return true;
        }

        internal bool CanApplyPlayedCard(CardModel card) => _config != null && card != null &&
            card.CurrentZone == CardZone.Hand && _hand.Contains(card);

        internal void ApplyConsumedCards(IReadOnlyList<CardModel> cards)
        {
            foreach (var card in cards)
            { _hand.Remove(card); _discard.Add(card); card.CurrentZone = CardZone.Discard; }
        }
        internal void ApplyPlayedCard(CardModel card)
        { _hand.Remove(card); _played.Add(card); card.CurrentZone = CardZone.Played; }
        internal void PublishConsumedCards(IReadOnlyList<CardModel> cards)
        {
            foreach (var card in cards)
            {
                PublishZoneChanged(card.CardId, CardZone.Hand, CardZone.Discard);
                PublishDiscarded(card, DiscardReason.Consumed);
            }
        }
        internal void PublishPlayedCard(CardModel card) => PublishZoneChanged(card.CardId, CardZone.Hand, CardZone.Played);

        /// <summary>
        /// 取回：卡在弃牌堆 + 手牌未满 → Discard→Hand；否则拒绝（手牌满不溢出）。
        /// </summary>
        public bool RetrieveCard(int cardId)
        {
            if (!EnsureReady()) return false;

            var card = FindInDiscard(cardId);
            if (card == null) return false;
            if (_hand.Count >= _config.MaxHandSize) return false;

            _discard.Remove(card);
            _hand.Add(card);
            card.CurrentZone = CardZone.Hand;
            PublishZoneChanged(card.CardId, CardZone.Discard, CardZone.Hand);
            return true;
        }

        /// <summary>
        /// Run 奖励入口（战后 3 选 1 等）：模板 → 实例 → 牌库堆底。
        /// </summary>
        public void AddCardToDeck(CardDataSo data)
        {
            if (!EnsureReady()) return;
            if (data == null)
            {
                Debug.LogError("[CardManager] AddCardToDeck received a null template", this);
                return;
            }

            var card = CreateCard(data);
            card.CurrentZone = CardZone.Deck;
            _deck.AddToBottom(card);
            PublishZoneChanged(card.CardId, CardZone.None, CardZone.Deck);
        }

        #endregion

        #region 私有辅助方法

        private bool EnsureReady()
        {
            if (!IsReady)
            {
                Debug.LogError("[CardManager] Card database/deck is not ready, operation rejected", this);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 所有入牌路径的单一入口：手牌未满进 Hand；满则进 Discard 并附加发布溢出弃置事件。
        /// </summary>
        private void AddToHand(CardModel card, CardZone fromZone)
        {
            if (_hand.Count < _config.MaxHandSize)
            {
                _hand.Add(card);
                card.CurrentZone = CardZone.Hand;
                PublishZoneChanged(card.CardId, fromZone, CardZone.Hand);
            }
            else
            {
                _discard.Add(card);
                card.CurrentZone = CardZone.Discard;
                PublishZoneChanged(card.CardId, fromZone, CardZone.Discard);
                PublishDiscarded(card, DiscardReason.Overflow);
                Debug.Log($"[CardManager] Hand full, {card.CardName} overflowed into discard");
            }
        }

        private static void PublishDiscarded(CardModel card, DiscardReason reason)
        {
            EventBus<CardDiscardedEvent>.Publish(new CardDiscardedEvent { CardId = card.CardId, Reason = reason });
            // The workbook says "when discarded", covering payment and hand overflow.
            // Battle cleanup uses ZoneChanged only and never invokes this path.
            var queue = BattleManager.Instance?.ActionQueue;
            if (queue == null || card.DiscardEffects.Count == 0) return;
            var actions = new List<IGameAction>();
            for (int i = 0; i < card.DiscardEffects.Count; i++)
            {
                var effect = card.DiscardEffects[i];
                var action = effect?.Build(System.Array.Empty<int>(),
                    new EffectSourceContext(0, card.OwnerPlayerId, card.OwnerPlayerId, i));
                if (action != null) actions.Add(action);
            }
            queue.InsertFrontBatch(actions);
        }

        private static void PublishZoneChanged(int cardId, CardZone from, CardZone to)
        {
            EventBus<CardZoneChangedEvent>.Publish(
                new CardZoneChangedEvent { CardId = cardId, FromZone = from, ToZone = to });
        }

        private CardModel CreateCard(CardDataSo data)
        {
            var card = data.ToModel();
            card.CardId = _nextCardId++;
            card.OwnerPlayerId = BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
            if (data.IsTransient)
                _transientCardIds.Add(card.CardId);
            return card;
        }

        private void CollectCards(List<CardModel> zone, List<CardModel> returning, List<CardModel> removed)
        {
            foreach (var card in zone)
            {
                if (_transientCardIds.Contains(card.CardId))
                    removed.Add(card);
                else
                    returning.Add(card);
            }
        }

        private void AppendNonTransient(List<CardModel> result, IReadOnlyList<CardModel> zone)
        {
            foreach (var card in zone)
            {
                if (!_transientCardIds.Contains(card.CardId))
                    result.Add(card);
            }
        }

        private CardModel FindInHand(int cardId)
        {
            foreach (var card in _hand)
                if (card.CardId == cardId) return card;
            return null;
        }

        private CardModel FindInDiscard(int cardId)
        {
            foreach (var card in _discard)
                if (card.CardId == cardId) return card;
            return null;
        }

        private static bool TryRemoveFrom(List<CardModel> zone, int cardId, out CardModel card)
        {
            for (int i = 0; i < zone.Count; i++)
            {
                if (zone[i].CardId != cardId) continue;
                card = zone[i];
                zone.RemoveAt(i);
                return true;
            }

            card = null;
            return false;
        }

        #endregion
    }
}
