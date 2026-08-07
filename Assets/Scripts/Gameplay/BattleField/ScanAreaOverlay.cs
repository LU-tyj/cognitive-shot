using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.BattleField
{
    public class ScanAreaOverlay : MonoBehaviour
    {
        [SerializeField] private Image _image;
        [SerializeField] private CanvasGroup _canvasGroup;

        public CanvasGroup CanvasGroup => _canvasGroup;

        public void Setup(Sprite sprite, Color color, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            _image.sprite = sprite;
            _image.color = color;
            var rt = transform as RectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
        }
    }
}
