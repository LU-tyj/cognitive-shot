using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.Card
{
    /// <summary>
    /// 打出合法区域：覆盖屏幕上 3/4 的透明 Image（底部 25% 留白 = 手牌区）。
    /// raycastTarget 仅在 Choosing 期间开启（ChoosingState OnEnter/OnExit 驱动）：
    /// 左键提交当前 Choosing 卡打出、右键取消。Drag 松手判定经 ContainsScreenPoint
    /// （RectTransformUtility 判定，与 raycastTarget 开关无关）。
    /// 场景级单体 + 静态访问器（与 TargetSelector 同模式）：ChoosingState 为纯 C# 状态类，
    /// 各卡 OnEndDrag 亦需判定，静态访问避免每卡 prefab 序列化绑定。
    /// </summary>
    public class PlayZoneMask : MonoBehaviour, IPointerClickHandler
    {
        public static PlayZoneMask Instance { get; private set; }

        [SerializeField] private Image _image;

        private Canvas _canvas;
        private RectTransform _rect;

        private void Awake()
        {
            Instance = this;
            _rect = GetComponent<RectTransform>();
            _canvas = GetComponentInParent<Canvas>();
            if (_image == null)
                _image = GetComponent<Image>();
            Deactivate();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Activate()
        {
            if (_image != null)
                _image.raycastTarget = true;
        }

        public void Deactivate()
        {
            if (_image != null)
                _image.raycastTarget = false;
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (_rect == null)
                return false;
            Camera cam = _canvas != null && _canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : _canvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(_rect, screenPoint, cam);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            var choosing = CardViewController.CurrentChoosingCard;
            if (choosing == null)
                return;

            if (eventData.button == PointerEventData.InputButton.Left)
                choosing.Play();
            else if (eventData.button == PointerEventData.InputButton.Right)
                choosing.CancelChoosing();
        }
    }
}
