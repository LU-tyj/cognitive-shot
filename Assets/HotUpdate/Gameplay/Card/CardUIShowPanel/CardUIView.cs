using System;
using System.Collections.Generic;
using Data.Card;
using TMPro;
using UnityEngine;
using Gameplay.Card.Modifiers;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DG.Tweening;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// 卡牌格视觉绑定。可选点击回调由展示面板绑定，不包含取回或出牌规则；
    /// 绑定逻辑与 CardView.ApplyCardData 一致，入口为 CardModel。
    /// </summary>
    public class CardUIView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private Image _frame;
        [SerializeField] private Image _artImage;
        [SerializeField] private Image _backImage;
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private RectTransform _costPanel;
        [SerializeField] private List<Image> _costGems;
        [SerializeField] private TMP_Text _descText;
        [SerializeField] private TMP_Text _tagText;
        [SerializeField] private List<Image> _suitGems;

        [SerializeField] private Vector3 _scaleVector3 = new(1.5f, 1.5f, 1.5f);
        
        private static readonly Color RarityCommonColor = new(0.4157f, 0.2902f, 0.1647f);   // #6a4a2a 铜
        private static readonly Color RarityUncommonColor = new(0.4784f, 0.4784f, 0.5333f); // #7a7a88 银
        private static readonly Color RarityRareColor = new(0.6902f, 0.5647f, 0.2510f);     // #b09040 金
        private static readonly Color SuitSilverColor = new(0.910f, 0.910f, 0.925f);        // 银
        private static readonly Color SuitBlueColor = new(0.314f, 0.533f, 0.878f);          // #5088E0
        private static readonly Color SuitRedColor = new(0.941f, 0.314f, 0.314f);           // #F05050
        private static readonly Color SuitGreenColor = new(0.314f, 0.722f, 0.314f);         // #50B850
        private static readonly Color AnyCostColor = new(0.816f, 0.816f, 0.847f);           // 无色槽
        
        private readonly CardSpriteLoader _iconLoader = new();
        private readonly CardSpriteLoader _backLoader = new();
        private CardDataSo _data;
        private Tween _tween;
        private TMP_Text _costSummary;
        private Action<int> _onSelected;

        public int CardId { get; private set; }
        
        #region Unity 生命周期
        private void OnEnable() => BindArtwork();
        private void OnDisable() { ResetInteraction(); ReleaseArtwork(); }
        private void OnDestroy() { _tween?.Kill(); ReleaseArtwork(); }

        private void BindArtwork()
        {
            _iconLoader.Bind(_artImage, _data?.CardIcon);
            _backLoader.Bind(_backImage, _data?.CardBack);
        }

        public void ClearCardData()
        {
            ReleaseArtwork();
            _data = null;
        }

        public void ReleaseArtwork()
        {
            _iconLoader.Release();
            _backLoader.Release();
        }
        #endregion
        
        #region 公开方法 —— 初始化卡牌数据
        public void ApplyCardData(CardModel model)
        {
            if (model == null)
                return;

            CardId = model.CardId;
            if (_nameText != null) _nameText.text = model.CardName;
            if (_descText != null) _descText.text = model.CardDescription;
            if (_tagText != null) _tagText.text = TypeLabel(model.Type);
            _data = model.Data;
            BindArtwork();

            ApplyCostGems(model);
            RenderCostSummary(model);
            ApplySuitGems(model.Suits);
            ApplyRarity(model.Rarity);
        }

        public void SetSelectionHandler(Action<int> onSelected) => _onSelected = onSelected;

        public void ResetInteraction()
        {
            _onSelected = null;
            _tween?.Kill();
            _tween = null;
            transform.localScale = Vector3.one;
        }
        #endregion

        #region 卡牌数据辅助方法
        private void ApplyCostGems(CardModel model)
        {
            if (_costPanel != null)
                _costPanel.gameObject.SetActive(true);

            int discard = model.GetBaseStat(CardStatType.DiscardCount);
            int visibleSlots = discard == 0 ? 0 : Math.Max(discard, model.RequiredSuits.Count);
            for (int i = 0; i < _costGems.Count; i++)
            {
                bool visible = i < visibleSlots;
                _costGems[i].gameObject.SetActive(visible);
                if (visible) _costGems[i].color = i < model.RequiredSuits.Count
                    ? SuitColor(model.RequiredSuits[i]) : AnyCostColor;
            }
        }

        private void RenderCostSummary(CardModel model)
        {
            if (_costSummary == null && _costPanel != null)
            {
                var label = new GameObject("CostSummary", typeof(RectTransform), typeof(TextMeshProUGUI));
                label.transform.SetParent(_costPanel, false);
                _costSummary = label.GetComponent<TextMeshProUGUI>();
                _costSummary.font = _nameText != null ? _nameText.font : TMP_Settings.defaultFontAsset;
                _costSummary.fontSize = 16;
                _costSummary.color = Color.white;
                _costSummary.raycastTarget = false;
                var rect = label.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0, 0);
                rect.anchorMax = new Vector2(1, 0);
                rect.pivot = new Vector2(0.5f, 1);
                rect.anchoredPosition = new Vector2(0, -4);
                rect.sizeDelta = new Vector2(180, 70);
            }
            if (_costSummary != null) _costSummary.text = CardView.FormatCostSummary(
                model.GetBaseStat(CardStatType.DiscardCount), model.GetBaseStat(CardStatType.HpCost), model.RequiredSuits, _costGems.Count);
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
                    break;
                case CardRarity.Uncommon:
                    _frame.color = RarityUncommonColor;
                    break;
                case CardRarity.Rare:
                    _frame.color = RarityRareColor;
                    break;
            }
        }

        private static string TypeLabel(CardType type) => type switch
        {
            CardType.Attack => "Attack",
            CardType.Skill => "Skill",
            CardType.Power => "Power",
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

        #region 鼠标指针响应方法
        public void OnPointerEnter(PointerEventData eventData)
        {
            if  (_tween != null)
                _tween.Kill();
            _tween = DOTween.To(
                () => transform.localScale,
                x => transform.localScale = x,
                _scaleVector3,
                duration: 0.1f
            );
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_tween != null)
                _tween.Kill();
            _tween = DOTween.To(
                () => transform.localScale,
                x => transform.localScale = x,
                new Vector3(1f, 1f, 1f),
                duration: 0.1f
            );
        }
        
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                _onSelected?.Invoke(CardId);
        }
        #endregion
    }
}
