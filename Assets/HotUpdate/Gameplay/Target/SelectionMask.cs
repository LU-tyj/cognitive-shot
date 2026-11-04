using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.Target
{
    /// <summary>全屏背景暗层：合法 View 在其上，射线先命中 View；非法 View 吞点击，
    /// 仅空白区域射线到达本组件 → 点击取消会话。</summary>
    public class SelectionMask : Image, IPointerClickHandler
    {
        public void Show() => gameObject.SetActive(true);
        public void Hide() => gameObject.SetActive(false);

        public void OnPointerClick(PointerEventData eventData)
        {
            Debug.Log("SelectionMask clicked, cancelling target selection.");
            TargetSelector.Instance?.Cancel();
        }
    }
}
