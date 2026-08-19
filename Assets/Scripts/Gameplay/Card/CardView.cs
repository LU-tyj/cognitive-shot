using System;
using System.Collections.Generic;
using DG.Tweening;
using Data.Card;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Card
{
    /// <summary>
    /// 卡牌视觉层（UGUI 版）。挂载在 Card 根上。
    /// 职责：元素引用 + 数据绑定 + 动画原语 + 特效播放 + 全局操作锁。
    /// 不处理输入，不读 FSM 状态，不做游戏逻辑。
    /// </summary>
    public class CardView : MonoBehaviour
    {
        [Header("元素引用")]
        [SerializeField] private Image _frame;
        [SerializeField] private RectMask2D _artMask;
        [SerializeField] private Image _artImage;
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private RectTransform _costPanel;
        [SerializeField] private List<Image> _costGems;
        [SerializeField] private TMP_Text _descText;
        [SerializeField] private TMP_Text _tagText;
        [SerializeField] private List<Image> _suitGems;
        [SerializeField] private CanvasGroup _canvasGroup;

        [Header("特效")]
        [SerializeField] private float _glowPulseDuration = 1.5f;
        [SerializeField] private float _highlightOutlineWidth = 10f;

        private RectTransform _rect;
        private Material _fxMaterial;

        private Tween _moveTween;
        private Tween _rotateTween;
        private Tween _scaleTween;
        private Tween _fadeTween;
        private Tween _glowTween;

        private static readonly int GlowIntensityId = Shader.PropertyToID("_GlowIntensity");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        public static bool IsOperating { get; private set; }
        public bool IsThisOperating { get; private set; }

        private static readonly Color RarityCommonColor = new(0.4157f, 0.2902f, 0.1647f);   // #6a4a2a 铜
        private static readonly Color RarityUncommonColor = new(0.4784f, 0.4784f, 0.5333f); // #7a7a88 银
        private static readonly Color RarityRareColor = new(0.6902f, 0.5647f, 0.2510f);     // #b09040 金
        private static readonly Color SuitSilverColor = new(0.910f, 0.910f, 0.925f);        // 银
        private static readonly Color SuitBlueColor = new(0.314f, 0.533f, 0.878f);          // #5088E0
        private static readonly Color SuitRedColor = new(0.941f, 0.314f, 0.314f);           // #F05050
        private static readonly Color SuitGreenColor = new(0.314f, 0.722f, 0.314f);         // #50B850
        private static readonly Color AnyCostColor = new(0.816f, 0.816f, 0.847f);           // 无色槽

        #region Unity 生命周期
        private void Awake()
        {
            _rect = GetComponent<RectTransform>();

            ValidateReference(_frame, nameof(_frame));
            ValidateReference(_artImage, nameof(_artImage));
            ValidateReference(_nameText, nameof(_nameText));
            ValidateReference(_canvasGroup, nameof(_canvasGroup));

            if (_frame != null && _frame.material != null &&
                _frame.material.HasProperty(GlowIntensityId))
            {
                _fxMaterial = new Material(_frame.material);
                _frame.material = _fxMaterial;
            }

            IsOperating = false;
        }

        private void OnDestroy()
        {
            KillAll();
            if (_fxMaterial != null)
                Destroy(_fxMaterial);
        }

        private static void ValidateReference(UnityEngine.Object reference, string fieldName)
        {
            if (reference == null)
                Debug.LogError($"[CardView] 元素引用缺失: {fieldName}，请在 Inspector 中绑定", null);
        }
        #endregion

        #region 数据绑定

        public void ApplyCardData(CardDataSo data)
        {
            if (data == null)
                return;

            if (_nameText != null) _nameText.text = data.CardName;
            if (_descText != null) _descText.text = data.CardDescription;
            if (_tagText != null) _tagText.text = TypeLabel(data.Type);
            if (_artImage != null) _artImage.sprite = data.CardIcon;

            ApplyCostGems(data);
            ApplySuitGems(data.Suits);
            ApplyRarity(data.Rarity);
        }

        private void ApplyCostGems(CardDataSo data)
        {
            if (_costPanel != null)
                _costPanel.gameObject.SetActive(data.Cost.DiscardCount > 0 || data.Cost.HpCost > 0);

            var order = data.Cost.GetGemOrder();
            for (int i = 0; i < _costGems.Count; i++)
            {
                if (i >= order.Count)
                {
                    _costGems[i].gameObject.SetActive(false);
                    continue;
                }

                _costGems[i].gameObject.SetActive(true);
                _costGems[i].color = order[i].HasValue ? SuitColor(order[i].Value) : AnyCostColor;
            }
        }

        private void ApplySuitGems(CardSuit suits)
        {
            var suitList = new List<CardSuit>();
            foreach (CardSuit suit in Enum.GetValues(typeof(CardSuit)))
            {
                if (suits.HasFlag(suit))
                    suitList.Add(suit);
            }

            for (int i = 0; i < _suitGems.Count; i++)
            {
                if (i >= suitList.Count)
                {
                    _suitGems[i].gameObject.SetActive(false);
                    continue;
                }

                _suitGems[i].gameObject.SetActive(true);
                _suitGems[i].color = SuitColor(suitList[i]);
            }
        }

        private void ApplyRarity(CardRarity rarity)
        {
            if (_frame == null)
                return;

            switch (rarity)
            {
                case CardRarity.Common:
                    _frame.color = RarityCommonColor;
                    PlayRarityGlow(false);
                    break;
                case CardRarity.Uncommon:
                    _frame.color = RarityUncommonColor;
                    PlayRarityGlow(false);
                    break;
                case CardRarity.Rare:
                    _frame.color = RarityRareColor;
                    PlayRarityGlow(true);
                    break;
            }
        }

        private static string TypeLabel(CardType type) => type switch
        {
            CardType.Attack => "攻 击",
            CardType.Skill => "技 能",
            CardType.Power => "能 力",
            _ => string.Empty,
        };

        private static Color SuitColor(CardSuit suit) => suit switch
        {
            CardSuit.Silver => SuitSilverColor,
            CardSuit.Blue => SuitBlueColor,
            CardSuit.Red => SuitRedColor,
            CardSuit.Green => SuitGreenColor,
            _ => AnyCostColor,
        };

        #endregion

        #region 动画原语

        public void MoveTo(Vector2 anchoredPos, float duration, Ease ease = Ease.OutQuart)
        {
            _moveTween?.Kill();
            _moveTween = _rect.DOAnchorPos(anchoredPos, duration).SetEase(ease);
        }

        public void ScaleTo(Vector3 targetScale, float duration, Ease ease = Ease.OutBack)
        {
            _scaleTween?.Kill();
            _scaleTween = _rect.DOScale(targetScale, duration).SetEase(ease);
        }

        public void RotateTo(float zAngle, float duration, Ease ease = Ease.OutQuart)
        {
            _rotateTween?.Kill();
            _rotateTween = _rect.DORotate(new Vector3(0f, 0f, zAngle), duration).SetEase(ease);
        }

        public void KillAll()
        {
            _moveTween?.Kill();
            _rotateTween?.Kill();
            _scaleTween?.Kill();
            _fadeTween?.Kill();
        }

        #endregion

        #region 视觉调控

        public void SetGray(bool gray)
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = gray ? 0.5f : 1f;
        }

        public void SetOperating(bool value)
        {
            IsOperating = value;
            IsThisOperating = value;
        }

        #endregion

        #region 特效

        /// <summary>
        /// Rare 金色呼吸光晕：DOTween 循环驱动材质 _GlowIntensity。无 CardFX 材质时静默跳过。
        /// </summary>
        public void PlayRarityGlow(bool on)
        {
            if (_fxMaterial == null)
                return;

            if (on)
            {
                if (_glowTween != null && _glowTween.IsActive())
                    return;

                _glowTween = _fxMaterial
                    .DOFloat(1f, GlowIntensityId, _glowPulseDuration)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine);
            }
            else
            {
                _glowTween?.Kill();
                _glowTween = null;
                _fxMaterial.SetFloat(GlowIntensityId, 0f);
            }
        }

        /// <summary>
        /// 可打出高亮：描边参数切换。无 CardFX 材质时静默跳过。
        /// </summary>
        public void SetPlayableHighlight(bool on)
        {
            if (_fxMaterial == null)
                return;

            _fxMaterial.SetFloat(OutlineWidthId, on ? _highlightOutlineWidth : 0f);
        }

        /// <summary>
        /// 出牌动画：放大后缩小淡出，完成后回调。
        /// </summary>
        public void PlayUseAnimation(Action onComplete)
        {
            KillAll();
            PlayRarityGlow(false);

            _scaleTween = _rect.DOScale(1.15f, 0.1f).OnComplete(() =>
            {
                _scaleTween = _rect.DOScale(0.6f, 0.25f).SetEase(Ease.InBack);
                if (_canvasGroup != null)
                {
                    _fadeTween = _canvasGroup.DOFade(0f, 0.25f)
                        .OnComplete(() => onComplete?.Invoke());
                }
                else
                {
                    onComplete?.Invoke();
                }
            });
        }

        #endregion
    }
}
