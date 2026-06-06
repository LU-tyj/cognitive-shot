using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

using Gameplay.Card.FSM;
using UnityEngine.Serialization;

namespace Gameplay.Card
{
    public class CardView : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        [SerializeField] private int _baseSortingOrder = 0;
        [SerializeField] private BoxCollider _col;
        [SerializeField] private CardViewHandler _handler;
        
        private Camera _camera;
        private CardViewFSM _fsm;
        private readonly CardModel _model;
        
        public bool IsDisabled { get; set; }
        public bool IsDragging { get; set; }
        public bool IsPointerOver { get; set; }
        public bool IsSelected { get; set; }
        
        public Vector3 OriginalPosition { get; set; }
        public Vector3 OriginalRotation { get; set; }  // 欧拉角

        #region Unity 声明周期
        private void Awake()
        {
            _col = GetComponent<BoxCollider>();
            _handler = GetComponent<CardViewHandler>();
            
            _fsm = new CardViewFSM(this);
            _camera = Camera.main;
        }

        private void Start()
        {
            _fsm.Start();
        }

        private void Update()
        {
            _col.enabled = _handler.IsThisOperating || !CardViewHandler.IsOperating;
            
            _fsm.Update();
        }

        private void FixedUpdate()
        {
            _fsm.FixedUpdate();
        }
        #endregion
        
        #region HandView 调用方法
        public void SetOrderInLayer(int i)
        {
            _baseSortingOrder = i;
            _handler.SetSortingOrder(i);
        }

        public void MoveToHandPosition(Vector3 pos, Quaternion rot, float duration)
        {
            OriginalPosition = pos;
            OriginalRotation = rot.eulerAngles;
            _handler.MoveTo(pos, duration);
            _handler.RotateTo(rot.eulerAngles, duration);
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
            _handler.ScaleTo(Vector3.one, 0.2f);
            _handler.MoveTo(OriginalPosition, 0.2f);
            _handler.RotateTo(OriginalRotation, 0.2f);
            _handler.SetSortingOrder(_baseSortingOrder);
        }

        public void SetHover()
        {
            _handler.ScaleTo(Vector3.one * 1.25f, 0.15f);
            _handler.MoveTo(OriginalPosition + Vector3.up * 0.4f, 0.15f);
            _handler.SetSortingOrder(99);
            _handler.SetOperating(true);
        }

        public void ClearHover()
        {
            _handler.SetOperating(false);
        }

        public void SetDrag()
        {
            _handler.ScaleTo(Vector3.one * 1.1f, 0.1f);
            _handler.RotateTo(Vector3.zero, 0.1f);
            _handler.SetSortingOrder(99);
            _handler.SetOperating(true);
        }

        public void ClearDrag()
        {
            _handler.KillAll();
            _handler.SetOperating(false);
        }

        public void FollowMouse()
        {
            Vector3 mouseWorld = _camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            mouseWorld.z = transform.position.z;
            transform.position = mouseWorld;
        }

        public void SetDisabled()
        {
            _handler.ScaleTo(Vector3.one, 0.2f);
            _handler.MoveTo(OriginalPosition, 0.2f);
            _handler.RotateTo(OriginalRotation, 0.2f);
            _handler.SetSortingOrder(_baseSortingOrder);
            _handler.SetColor(Color.gray);
        }

        public void ClearDisabled()
        {
            _handler.SetColor(Color.white);
        }
        
        public void KillAll() => _handler.KillAll();
        #endregion
    }
}