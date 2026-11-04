using System;
using System.Collections.Generic;
using Data.Card;
using Gameplay.Card.Zones;
using Managers;
using UnityEngine;

namespace Test
{
    /// <summary>
    /// CardManager IMGUI debug panel: attach to any GameObject, no button wiring needed.
    /// Injects extra cards (on top of DefaultCardManagerConfig's InitialDeck) into the deck
    /// at Start, before the battle begins.
    /// </summary>
    public class CardManagerGuiTester : MonoBehaviour
    {
        [Serializable]
        public struct CardInjectionEntry
        {
            public CardDataSo Card;
            [Min(0)] public int Count;
        }

        [SerializeField] private List<CardInjectionEntry> _extraCards = new();

        private Rect _panelRect = new Rect(630, 10, 260, 300);

        private System.Collections.IEnumerator Start()
        {
            if (CardManager.Instance == null)
            {
                Debug.LogError("[CardManagerGuiTester] CardManager not found in scene, cannot inject extra cards", this);
                yield break;
            }
            while (!CardManager.Instance.IsInitializationComplete) yield return null;
            if (CardManager.Instance.IsReady) InjectCards();
        }

        private void OnGUI()
        {
            _panelRect = GUILayout.Window(20, _panelRect, DrawCardPanel, "Card Management");
        }

        private void DrawCardPanel(int windowId)
        {
            var manager = CardManager.Instance;
            var battleManager = BattleManager.Instance;

            GUILayout.BeginVertical();

            // ── Status ──
            GUILayout.Label("── Status ──");
            if (manager == null)
            {
                GUILayout.Label("CardManager not found (persistent scene not loaded?)");
            }
            else
            {
                GUILayout.Label($"Deck {manager.DeckCount} | Hand {manager.HandCount}/{manager.MaxHandSize}");
                GUILayout.Label($"Discard {manager.DiscardCount} | Played {manager.PlayedCount}");
                if (battleManager == null)
                    GUILayout.Label("Ember - (BattleManager not loaded, ember unavailable)");
                else
                    GUILayout.Label($"Ember {battleManager.Ember} (retrieve costs {battleManager.RetrieveCost})");
            }

            GUILayout.Space(8);

            if (manager != null)
            {
                // ── Deck ──
                GUILayout.Label("── Deck ──");
                var oldBg = GUI.backgroundColor;
                GUI.backgroundColor = Color.cyan;
                if (GUILayout.Button("Inject Extra Cards", GUILayout.Height(24)))
                    InjectCards();
                GUI.backgroundColor = oldBg;
                if (GUILayout.Button("InitBattle (reshuffle + draw 5)", GUILayout.Height(24)))
                    manager.InitBattle();
                if (GUILayout.Button("Draw", GUILayout.Height(24)))
                    manager.DrawCard();
                if (GUILayout.Button("Gain Bullet", GUILayout.Height(24)))
                    manager.GainBullet();

                GUILayout.Space(6);

                // ── Hand / Discard ──
                GUILayout.Label("── Hand / Discard ──");
                GUI.backgroundColor = Color.green;
                if (GUILayout.Button("Consume first hand card", GUILayout.Height(24)))
                    ConsumeFirstCard();
                if (GUILayout.Button("Play first hand card", GUILayout.Height(24)))
                    PlayFirstCard();
                GUI.backgroundColor = oldBg;
                if (GUILayout.Button("Refresh playable", GUILayout.Height(24)))
                    RefreshPlayable();
                GUI.backgroundColor = Color.magenta;
                if (GUILayout.Button("Retrieve first discard", GUILayout.Height(24)))
                    RetrieveFirstDiscardCard();
                GUI.backgroundColor = oldBg;
            }

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        private void InjectCards()
        {
            var manager = CardManager.Instance;
            if (manager == null) return;

            foreach (var entry in _extraCards)
            {
                if (entry.Card == null || entry.Count <= 0) continue;
                for (int i = 0; i < entry.Count; i++)
                    manager.AddCardToDeck(entry.Card);
                Debug.Log($"[CardManagerGuiTester] Injected {entry.Count}x {entry.Card.CardName} into deck (deck {manager.DeckCount} cards)");
            }
        }

        private void ConsumeFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] Hand is empty, cannot consume");
                return;
            }

            manager.ConsumeCards(new[] { manager.HandModels[0].CardId });
        }

        private void RefreshPlayable()
        {
            var handView = FindFirstObjectByType<HandView>();
            if (handView == null)
            {
                Debug.LogWarning("[CardManagerGuiTester] HandView not found in scene, cannot refresh playable state");
                return;
            }

            handView.RefreshPlayable();
            Debug.Log($"[CardManagerGuiTester] Manual playable refresh done (hand {CardManager.Instance?.HandCount ?? 0} cards)");
        }

        private void PlayFirstCard()
        {
            var manager = CardManager.Instance;
            if (manager == null || manager.HandCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] Hand is empty, cannot play");
                return;
            }

            manager.PlayCard(manager.HandModels[0].CardId);
        }

        private void RetrieveFirstDiscardCard()
        {
            var battleManager = BattleManager.Instance;
            var manager = CardManager.Instance;
            if (battleManager == null || manager == null || manager.DiscardCount == 0)
            {
                Debug.LogWarning("[CardManagerGuiTester] Discard pile is empty or BattleManager missing, cannot retrieve");
                return;
            }

            battleManager.TryRetrieveCard(manager.DiscardModels[0].CardId);
        }
    }
}
