// Rendering boundary: production model/controller are linked; Unity layout and pooled graphics are not.
using System;
using System.Collections.Generic;
using Gameplay.Card;

namespace Gameplay.Card.CardUIShowPanel
{
    public class CardUIShowPanelView
    {
        public IReadOnlyList<CardModel> Cards;
        public Action<int> Selection;
        public void ShowCards(IReadOnlyList<CardModel> cards, Action<int> selection = null)
        { Cards = cards; Selection = selection; }
        public void Clear() { Cards = null; Selection = null; }
    }
}
