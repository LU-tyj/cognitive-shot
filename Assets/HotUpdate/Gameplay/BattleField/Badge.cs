using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using System;
using DG.Tweening;

namespace Gameplay.Data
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
            if (coreCount <= 0)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            _countText.text = $"x{coreCount}";
            transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
        }

        private static Color GetBadgeColor(OverlayType type) => type switch
        {
            OverlayType.Ephemeral => new Color(1f, 0.9f, 0.3f),
            OverlayType.Persistent => new Color(0.3f, 0.9f, 0.3f),
            _ => Color.gray
        };

        public void OnPointerEnter(PointerEventData e) => OnHovered?.Invoke(ScanGroupId);
        public void OnPointerExit(PointerEventData e) => OnExited?.Invoke();
    }
}
