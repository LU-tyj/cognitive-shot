using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Card.CardUIShowPanel
{
    /// <summary>
    /// 卡牌展示面板数据。零数据源依赖：由入口传入列表，持有防御性拷贝快照并广播变更。
    /// </summary>
    public class CardUIShowPanelModel
    {
        /// <summary>当前展示列表（SetCards 时防御性拷贝的快照）。</summary>
        public IReadOnlyList<CardModel> Cards { get; private set; } = Array.Empty<CardModel>();

        /// <summary>展示列表变更（打开 / 未来筛选重算）。</summary>
        public event Action CardsChanged;

        public void SetCards(IReadOnlyList<CardModel> cards)
        {
            if (cards == null)
            {
                Debug.LogError("[CardUIShowPanelModel] SetCards received null");
                return;
            }

            Cards = new List<CardModel>(cards);
            CardsChanged?.Invoke();
        }
    }
}
