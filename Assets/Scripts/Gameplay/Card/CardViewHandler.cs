using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace Gameplay.Card
{
    /// <summary>
    /// 可复用的显示原语组件。挂载在卡牌 Prefab 上。
    /// 职责：动画执行 + 颜色控制 + 鼠标坐标 + 全局操作锁。
    /// 不包含任何卡牌特有逻辑，也可服务于战场节点等其他可显示对象。
    /// </summary>
    public class CardViewHandler : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _sr;
        [SerializeField] private SortingGroup _sortingGroup;
        
        private Tween  _moveTween;
        private Tween  _rotateTween;
        private Tween  _scaleTween;

        public static bool IsOperating { get; private set; }
        public bool IsThisOperating { get; private set; }
        
        private void Awake()
        {
            if (_sr == null)
                _sr = GetComponent<SpriteRenderer>();
            if (_sortingGroup  == null)
                _sortingGroup = GetComponent<SortingGroup>();
            IsOperating = false;
        }
        
        #region DOTween 动画
        public void MoveTo(Vector3 target, float duration, Ease ease = Ease.OutQuart)
        {
            _moveTween?.Kill();
            _moveTween = transform.DOMove(target, duration).SetEase(ease);
        }

        public void RotateTo(Vector3 eulerAngles, float duration, Ease ease = Ease.OutQuart)
        {
            _rotateTween?.Kill();
            _rotateTween = transform.DORotate(eulerAngles, duration).SetEase(ease);
        }

        public void ScaleTo(Vector3 targetScale, float duration, Ease ease = Ease.OutBack)
        {
            _scaleTween?.Kill();
            _scaleTween = transform.DOScale(targetScale, duration).SetEase(ease);
        }
        #endregion

        #region 卡牌视觉效果调控接口
        public void SetColor(Color color)
        {
            if (_sr != null)
                _sr.color = color;
        }

        public void SetAlpha(float alpha)
        {
            if (_sr != null)
            {
                Color c = _sr.color;
                c.a = alpha;
                _sr.color = c;
            }
        }
        #endregion

        #region 调控方法

        public void SetSortingOrder(int idx)
        {
            _sortingGroup.sortingOrder = idx;
        }
        
        public void SetOperating(bool value)
        {
            IsOperating = value;
            IsThisOperating = value;
        }
        
        public void KillAll()
        {
            _moveTween?.Kill();
            _rotateTween?.Kill();
            _scaleTween?.Kill();
        }
        #endregion
    }
}
