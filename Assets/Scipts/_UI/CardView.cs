using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using DG.Tweening;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;

public class CardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField] private SpriteRenderer imageSR;
    [SerializeField] private TMP_Text mana;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text description;
    [SerializeField] private GameObject wrapper;
    [SerializeField] private SortingGroup sortingGroup;

    [Header("Hover")]
    [SerializeField] private float hoverOffsetY = 0.5f;
    [SerializeField] private float hoverScale = 1.15f;
    [SerializeField] private float hoverDuration = 0.2f;

    [Header("Select")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color selectedColor = Color.yellow;
    [SerializeField] private GameObject arrowPrefab;
    [SerializeField] private Camera gameCamera;

    private Vector3 _originalPosition;
    private Vector3 _originalScale;
    private bool _isHovered;
    private bool _isSelected;
    private int _preOrderInLayer;
    private GameObject _arrowInstance;

    // ✅ 缓存 InputAction，避免每帧查找
    private Mouse _mouse;

    public int OrderInLayer => sortingGroup.sortingOrder;

    void Start()
    {
        _originalScale = transform.localScale;
        if (gameCamera == null) gameCamera = Camera.main;
        _mouse = Mouse.current;
    }

    void Update()
    {
        if (!_isSelected) return;
        if (_mouse == null) return;

        // ✅ 新版 InputSystem 读取鼠标位置
        Vector2 screenPos = _mouse.position.ReadValue();
        Vector3 mouseWorld = gameCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -gameCamera.transform.position.z));
        mouseWorld.z = -9f;

        _arrowInstance.transform.position = mouseWorld;

        Vector2 dir = mouseWorld - transform.position;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        _arrowInstance.transform.rotation = Quaternion.Euler(0, 0, angle - 90f);

        // ✅ 新版 InputSystem 检测点击
        if (_mouse.leftButton.wasPressedThisFrame && !EventSystem.current.IsPointerOverGameObject())
        {
            Deselect();
        }
    }

    #region Hover

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (_isHovered) return;
        _isHovered = true;

        _preOrderInLayer = OrderInLayer;
        SetOrderInLayer(99);

        transform.DOKill();
        Vector3 hoverTarget = _originalPosition + new Vector3(0, hoverOffsetY, 0);
        transform.DOMove(hoverTarget, hoverDuration).SetEase(Ease.OutBack);
        transform.DOScale(_originalScale * hoverScale, hoverDuration).SetEase(Ease.OutBack);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!_isHovered) return;
        _isHovered = false;

        transform.DOKill();
        SetOrderInLayer(_preOrderInLayer);
        transform.DOMove(_originalPosition, hoverDuration).SetEase(Ease.OutQuad);
        transform.DOScale(_originalScale, hoverDuration).SetEase(Ease.OutQuad);
    }

    #endregion

    #region Select

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_isSelected) return;
        Select();
    }

    private void Select()
    {
        _isSelected = true;
        imageSR.color = selectedColor;

        _arrowInstance = Instantiate(arrowPrefab);
        _arrowInstance.transform.position = transform.position;
    }

    private void Deselect()
    {
        _isSelected = false;
        imageSR.color = normalColor;

        if (_arrowInstance != null)
        {
            Destroy(_arrowInstance);
            _arrowInstance = null;
        }
    }

    #endregion

    public void SetOriginalPosition(Vector3 worldPos)
    {
        _originalPosition = worldPos;
    }

    public void SetOrderInLayer(int number)
    {
        sortingGroup.sortingOrder = number;
    }
}