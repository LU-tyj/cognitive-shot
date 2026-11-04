using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Data.Card
{
    /// <summary>Application-lifetime card definitions. The index becomes visible only after a complete, valid load.</summary>
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "Data.Card", "Assembly-CSharp", "CardDataBase")]
    public static class CardDataBase
    {
        public const string Label = "Card";
        private static readonly Dictionary<string, CardDataSo> Cards = new(StringComparer.Ordinal);
        private static AsyncOperationHandle<IList<CardDataSo>> _loadHandle;

        public static bool IsReady { get; private set; }
        public static bool IsDone { get; private set; }
        public static Exception Error { get; private set; }
        public static int Count => Cards.Count;

        public static void Reset()
        {
            if (_loadHandle.IsValid())
            {
                _loadHandle.Completed -= OnComplete;
                Addressables.Release(_loadHandle);
            }
            _loadHandle = default;
            Cards.Clear();
            IsReady = false;
            IsDone = false;
            Error = null;
        }

        public static void Bootstrap() => LoadAsync();

        // Process shutdown may follow Addressables disposal: do not release engine handles here.
        public static void ForgetAtShutdown()
        {
            _loadHandle = default;
            Cards.Clear();
            IsReady = false;
            IsDone = false;
            Error = null;
        }

        /// <summary>Idempotent: callers share one load and must not release its handle.</summary>
        public static AsyncOperationHandle<IList<CardDataSo>> LoadAsync()
        {
            if (_loadHandle.IsValid()) return _loadHandle;
            _loadHandle = Addressables.LoadAssetsAsync<CardDataSo>(Label, null, true);
            if (_loadHandle.IsDone) OnComplete(_loadHandle);
            else _loadHandle.Completed += OnComplete;
            return _loadHandle;
        }

        public static CardDataSo Get(string cardId)
        {
            if (!IsReady)
                throw new InvalidOperationException("CardDataBase is not ready. Wait for LoadAsync to complete and check IsReady.", Error);
            if (string.IsNullOrWhiteSpace(cardId)) throw new ArgumentException("A card Id is required.", nameof(cardId));
            return Cards.TryGetValue(cardId, out var card) ? card
                : throw new KeyNotFoundException($"No card has CardId '{cardId}'.");
        }

        private static void OnComplete(AsyncOperationHandle<IList<CardDataSo>> operation)
        {
            if (IsDone) return;
            try
            {
                if (operation.Status != AsyncOperationStatus.Succeeded)
                    throw operation.OperationException ?? new InvalidOperationException("Failed to load Card label.");
                var index = new Dictionary<string, CardDataSo>(StringComparer.Ordinal);
                foreach (var card in operation.Result)
                {
                    if (card == null || string.IsNullOrWhiteSpace(card.CardId))
                        throw new InvalidOperationException("Card label contains a null card or an empty CardId.");
                    if (index.ContainsKey(card.CardId))
                        throw new InvalidOperationException($"Duplicate CardId '{card.CardId}'.");
                    index.Add(card.CardId, card);
                }
                foreach (var entry in index) Cards.Add(entry.Key, entry.Value);
                IsReady = true;
            }
            catch (Exception exception)
            {
                Cards.Clear();
                Error = exception;
                Debug.LogError($"[CardDataBase] {exception.Message}");
            }
            finally { IsDone = true; }
        }
    }
}
