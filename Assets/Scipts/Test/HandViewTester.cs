using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂在场景里任意 GameObject 上，Inspector 里连好引用后
/// 点击 Draw Button 即可抽牌测试。
/// </summary>
public class HandViewTester : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HandView handView;
    [SerializeField] private CardView cardViewPrefab;


    public void OnDrawButtonPressed()
    {
        if (handView == null)
        {
            Debug.LogError("[HandViewTester] handView is not assigned.");
            return;
        }

        if (cardViewPrefab == null)
        {
            Debug.LogError("[HandViewTester] cardViewPrefab is not assigned.");
            return;
        }

        CardView newCard = Instantiate(cardViewPrefab);
        StartCoroutine(handView.AddCard(newCard));
    }
}