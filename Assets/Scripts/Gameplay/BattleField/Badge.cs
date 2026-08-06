using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using System;

namespace Gameplay.BattleField
{
    public class Badge : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image _background;
        [SerializeField] private TextMeshProUGUI _countText;

        public int ScanGroupId { get; private set; }
        public event Action<int> OnHovered;
        public event Action OnExited;

        public void Initialize(int scanGroupId, OverlayType type, int coreCount)
        {
            ScanGroupId = scanGroupId;
            _background.color = GetBadgeColor(type);
            _countText.text = coreCount > 0 ? $"x{coreCount}" : "";
            gameObject.SetActive(coreCount > 0);
        }

        public void UpdateCount(int coreCount)
        {
            _countText.text = $"x{coreCount}";
            gameObject.SetActive(coreCount > 0);
        }

        private static Color GetBadgeColor(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => new Color(1f, 0.9f, 0.3f),
            OverlayType.Persistent => new Color(0.3f, 0.9f, 0.3f),
            OverlayType.Destroyed => new Color(0.9f, 0.2f, 0.2f),
            _ => Color.gray
        };

        public void OnPointerEnter(PointerEventData e) => OnHovered?.Invoke(ScanGroupId);
        public void OnPointerExit(PointerEventData e) => OnExited?.Invoke();
    }
}
