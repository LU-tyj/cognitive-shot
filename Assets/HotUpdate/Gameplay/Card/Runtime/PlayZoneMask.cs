using Managers;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Card.Runtime
{
    /// <summary>
    /// 打出合法区域：覆盖屏幕上 3/4 的透明 Image（底部 25% 留白 = 手牌区）。
    /// 纯几何查询组件：无射线、无事件，raycastTarget 恒为 false（Awake 一次性置关）。
    /// 提交/取消判定由 ChoosingState.OnPointerClick 承担（右键取消 OnUpdate 轮询），拖拽松手判定由各卡 OnEndDrag 调
    /// ContainsScreenPoint（RectTransformUtility 判定，与射线无关）。
    /// 场景级单体 + 静态访问器（与 TargetSelector 同模式）：ChoosingState 为纯 C# 状态类、
    /// 各卡 OnEndDrag 亦需判定，静态访问避免每卡 prefab 序列化绑定。
    /// </summary>
    public class PlayZoneMask : SceneSingleton<PlayZoneMask>
    {
        [SerializeField] private Image _image;

        private Canvas _canvas;
        private RectTransform _rect;

        protected override void Awake()
        {
            base.Awake();
            _rect = GetComponent<RectTransform>();
            _canvas = GetComponentInParent<Canvas>();
            if (_image == null)
                _image = GetComponent<Image>();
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
    }
}
