using Managers;
using TMPro;
using UnityEngine;
using Utils.EventBus;

namespace Gameplay.Card.Zones
{
    /// <summary>
    /// 牌库只读视图：订阅区域变化 → 拉 CardManager 牌库计数 → TMP 文本。
    /// </summary>
    public class DeckView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _countText;

        private EventBinding<CardZoneChangedEvent> onZoneChanged;

        private void Awake()
        {
            onZoneChanged = new EventBinding<CardZoneChangedEvent>(OnZoneChanged);

            if (_countText == null)
                _countText = GetComponent<TMP_Text>();
        }

        private System.Collections.IEnumerator Start()
        {
            while (CardManager.Instance != null && !CardManager.Instance.IsInitializationComplete)
                yield return null;
            Refresh();
        }

        private void OnEnable()
        {
            EventBus<CardZoneChangedEvent>.Subscribe(onZoneChanged);
            Refresh();
        }

        private void OnDisable()
        {
            EventBus<CardZoneChangedEvent>.Unsubscribe(onZoneChanged);
        }

        private void OnZoneChanged(CardZoneChangedEvent _)
        {
            Refresh();
        }

        private void Refresh()
        {
            if (_countText == null) return;
            var manager = CardManager.Instance;
            if (manager == null) return;
            _countText.text = manager.DeckCount.ToString();
        }
    }
}
