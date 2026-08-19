using Data.Card;
using Gameplay.Card;
using UI;
using UnityEngine;

namespace Test
{
    /// <summary>
    /// CardView 测试器。挂到场景 GameObject 上，配置 Card Prefab 和 HandView 引用。
    /// DrawCard() 绑定到 Button onClick 上。
    /// </summary>
    public class CardViewTester : MonoBehaviour
    {
        [SerializeField] private GameObject _cardPrefab;
        [SerializeField] private HandView _handView;
        [SerializeField] private Transform   _cardRoot;    // 实例化父节点，为空则挂在 root
        [SerializeField] private CardDataSo _defaultCardData;  // 可选：抽出卡牌应用的面数据

        public void DrawCard()
        {
            if (_cardPrefab == null)
            {
                Debug.LogError("[CardViewTester] Card Prefab 未配置");
                return;
            }
            if (_handView == null)
            {
                Debug.LogError("[CardViewTester] HandView 未配置");
                return;
            }

            Transform parent = _cardRoot != null ? _cardRoot : transform;
            GameObject go = Instantiate(_cardPrefab, parent);

            CardViewController cardViewController = go.GetComponent<CardViewController>();
            if (cardViewController == null)
            {
                Debug.LogError("[CardViewTester] Prefab 上未找到 CardView 组件");
                Destroy(go);
                return;
            }

            if (_defaultCardData != null)
            {
                var view = go.GetComponent<CardView>();
                view?.ApplyCardData(_defaultCardData);
            }

            _handView.AddCard(cardViewController);
            Debug.Log($"[CardViewTester] 抽了一张卡，当前手牌数: {_handView.CardCount}");
        }
    }
}
