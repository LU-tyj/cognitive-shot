using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

using Gameplay.Card.FSM;
using Gameplay.Target;
using UnityEngine.Serialization;

namespace Gameplay.Card
{
    public class CardViewController : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        [SerializeField] private int _baseSortingOrder = 0;
        [SerializeField] private BoxCollider _col;
        [SerializeField] private CardView _view;

        private Camera _camera;
        private CardViewFSM _fsm;
        private CardModel _model;

        // ═══ ①组（Unity Pointer 事件写入）═══
        public bool IsPointerOver { get; set; }
        public bool IsDragging { get; set; }
        public bool IsSelected { get; set; }
        public bool IsDisabled { get; set; }

        // ═══ ②组（外部 / Initialize 写入）═══
        public string CardId { get; private set; }
        public SelectionMode SelectionMode { get; set; }

        public Vector3 OriginalPosition { get; set; }
        public Vector3 OriginalRotation { get; set; }

        #region Unity 生命周期
        private void Awake()
        {
            _col = GetComponent<BoxCollider>();
            _view = GetComponent<CardView>();

            _fsm = new CardViewFSM(this);
            _camera = Camera.main;
        }

        private void Start()
        {
            _fsm.Start();
        }

        private void OnEnable()
        {
            if (TargetSelector.Instance != null)
            {
                TargetSelector.Instance.OnConfirmed += OnTargetConfirmed;
                TargetSelector.Instance.OnCancelled += OnTargetCancelled;
            }
        }

        private void OnDisable()
        {
            if (TargetSelector.Instance != null)
            {
                TargetSelector.Instance.OnConfirmed -= OnTargetConfirmed;
                TargetSelector.Instance.OnCancelled -= OnTargetCancelled;
            }
        }

        private void Update()
        {
            _col.enabled = _view.IsThisOperating || !CardView.IsOperating;
            _fsm.Update();
        }

        private void FixedUpdate()
        {
            _fsm.FixedUpdate();
        }
        #endregion

        #region 池生命周期
        public void Initialize(CardModel model)
        {
            _model = model;
            CardId = model.CardId;
            SelectionMode = model.SelectionMode;

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;

            _fsm.ForceSetState(_fsm.IdleState);
        }

        public void Reset()
        {
            _view.KillAll();
            _view.SetColor(Color.white);
            if (_view.IsThisOperating)
                _view.SetOperating(false);

            IsDisabled = false;
            IsDragging = false;
            IsPointerOver = false;
            IsSelected = false;

            _model = null;
        }
        #endregion

        #region HandView 调用方法
        public void SetOrderInLayer(int i)
        {
            _baseSortingOrder = i;
            _view.SetSortingOrder(i);
        }

        public void MoveToHandPosition(Vector3 pos, Quaternion rot, float duration)
        {
            OriginalPosition = pos;
            OriginalRotation = rot.eulerAngles;
            _view.MoveTo(pos, duration);
            _view.RotateTo(rot.eulerAngles, duration);
        }
        #endregion

        #region 输入事件接口实现
        public void OnPointerEnter(PointerEventData eventData)
        {
            IsPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            IsPointerOver = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            IsDragging = true;
        }

        public void OnDrag(PointerEventData eventData)
        {

        }

        public void OnEndDrag(PointerEventData eventData)
        {
            IsDragging = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                IsSelected = !IsSelected;
            else if (eventData.button == PointerEventData.InputButton.Right)
                IsSelected = false;
        }
        #endregion

        #region 状态调用方法
        public void SetIdle()
        {
            _view.ScaleTo(Vector3.one, 0.2f);
            _view.MoveTo(OriginalPosition, 0.2f);
            _view.RotateTo(OriginalRotation, 0.2f);
            _view.SetSortingOrder(_baseSortingOrder);
        }

        public void SetHover()
        {
            _view.ScaleTo(Vector3.one * 1.25f, 0.15f);
            _view.MoveTo(OriginalPosition + Vector3.up * 0.4f, 0.15f);
            _view.SetSortingOrder(99);
            _view.SetOperating(true);
        }

        public void ClearHover()
        {
            _view.SetOperating(false);
        }

        public void SetDrag()
        {
            _view.ScaleTo(Vector3.one * 1.1f, 0.1f);
            _view.RotateTo(Vector3.zero, 0.1f);
            _view.SetSortingOrder(99);
            _view.SetOperating(true);
        }

        public void ClearDrag()
        {
            _view.KillAll();
            _view.SetOperating(false);
        }

        public void FollowMouse()
        {
            Vector3 mouseWorld = _camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            mouseWorld.z = transform.position.z;
            transform.position = mouseWorld;
        }

        public void SetChoosing()
        {
            _view.ScaleTo(Vector3.one * 1.3f, 0.15f);
            _view.SetSortingOrder(99);
            _view.SetOperating(true);
        }

        public void ClearChoosing()
        {
            _view.SetOperating(false);
        }

        public void SetDisabled()
        {
            _view.ScaleTo(Vector3.one, 0.2f);
            _view.MoveTo(OriginalPosition, 0.2f);
            _view.RotateTo(OriginalRotation, 0.2f);
            _view.SetSortingOrder(_baseSortingOrder);
            _view.SetColor(Color.gray);
        }

        public void ClearDisabled()
        {
            _view.SetColor(Color.white);
        }

        public void KillAll() => _view.KillAll();
        #endregion

        #region TargetSelector 事件回调（方法引用，确保 += / -= 匹配）
        private void OnTargetConfirmed(TargetResult _) => NotifyUsed();
        private void OnTargetCancelled() => NotifyCancelled();

        private void NotifyUsed()
        {
            _fsm.ForceSetState(_fsm.IdleState);
            PlayUseAnimation();
        }

        private void NotifyCancelled()
        {
            _fsm.ForceSetState(_fsm.IdleState);
        }

        private void PlayUseAnimation()
        {
            Debug.Log($"[CardView] Use animation: {name} disappears at current position");
            // 后续：DOTween 缩放+淡出，动画结束回调 → EventBus.Publish(CardUseAnimationFinished)
        }
        #endregion

        #region 静态辅助
        public static bool IsPointerInPlayZone()
        {
            var ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            return Physics.Raycast(ray, out _, float.MaxValue, LayerMask.GetMask("PlayZone"));
        }
        #endregion
    }
}
